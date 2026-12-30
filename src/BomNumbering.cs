using System;
using System.Collections.Generic;
using Inventor;
using Application = Inventor.Application;

namespace GroupSpecB
{
    /// <summary>Перенумерация позиций в BOM родительских сборок по групповой спецификации:
    /// номер позиции BOM (структурированный вид) = номер позиции в спецификации.
    /// Выноски на чертежах берут номера из BOM и обновляются вслед за ним.</summary>
    public static class BomNumbering
    {
        class Target
        {
            public string Path;                                  // файл сборки, BOM которой меняется
            public List<string> States = new List<string>();     // состояния модели, которые надо обойти
            public List<string> MemberRows = new List<string>(); // члены iAssembly для регенерации после правки фабрики
            public List<string> Executions = new List<string>(); // для отчёта
        }

        /// <summary>Перенумеровывает BOM сборок всех включённых исполнений. Возвращает отчёт.</summary>
        public static string Renumber(Application app, SpecData data, Action<string> progress)
        {
            Dictionary<string, string> posMap;
            return Renumber(app, data, progress, out posMap);
        }

        /// <summary>Для текстовых ссылок «поз.» возвращаются только однозначные замены.</summary>
        public static string Renumber(Application app, SpecData data, Action<string> progress, out Dictionary<string, string> posMap)
        {
            HashSet<string> changedNumbers;
            return Renumber(app, data, progress, out posMap, out changedNumbers);
        }

        public static string Renumber(Application app, SpecData data, Action<string> progress,
                                      out Dictionary<string, string> posMap, out HashSet<string> changedNumbers)
        {
            BomNumberChanges result = new BomNumberChanges();
            posMap = result.TextMap;
            changedNumbers = result.Changed;
            BomPositions positions = new BomPositions(data);
            List<string> notes = new List<string>();
            List<Target> targets = CollectTargets(app, data, notes);
            int changedRows = 0, docs = 0, unchanged = 0;
            foreach (Target t in targets)
            {
                if (progress != null) progress("Перенумерация BOM: " + System.IO.Path.GetFileName(t.Path));
                try
                {
                    bool changed;
                    int n = RenumberTarget(app, t, positions, result, notes, out changed);
                    changedRows += n;
                    if (changed) docs++; else unchanged++;
                }
                catch (Exception ex) { notes.Add(System.IO.Path.GetFileName(t.Path) + ": " + ex.Message); }
            }
            string rep = "Позиции BOM: перенумеровано сборок — " + docs +
                         (unchanged > 0 ? ", уже совпадали — " + unchanged : "") +
                         ", строк BOM с номером из спецификации — " + changedRows + ".";
            if (result.Ambiguous.Count > 0 && data.Settings.UpdatePosRefs)
                notes.Add("Одному старому номеру соответствуют разные позиции. Проверьте текстовые ссылки «поз.» " +
                          "на номера " + string.Join(", ", result.Ambiguous) + " вручную. Эти ссылки сохранены без изменений.");
            if (notes.Count > 0) rep += "\r\n" + string.Join("\r\n", notes);
            return rep;
        }

        /// <summary>Какие сборки править: фабрику iAssembly (для строк таблицы и её членов),
        /// сборку с состояниями модели, отдельную сборку исполнения.</summary>
        static List<Target> CollectTargets(Application app, SpecData data, List<string> notes)
        {
            Dictionary<string, Target> byPath = new Dictionary<string, Target>(StringComparer.OrdinalIgnoreCase);
            List<Target> order = new List<Target>();
            Func<string, Target> get = p =>
            {
                Target t;
                if (!byPath.TryGetValue(p, out t)) { t = new Target { Path = p }; byPath[p] = t; order.Add(t); }
                return t;
            };
            foreach (Execution e in data.EnabledExecutions())
            {
                string label = e.Label + " " + e.Designation;
                if (e.Kind == BomCollector.KindRow)
                {
                    Target t = get(e.Path);
                    t.MemberRows.Add(e.Member);
                    t.Executions.Add(label);
                    continue;
                }
                if (e.Kind == BomCollector.KindState)
                {
                    Target t = get(e.Path);
                    t.States.Add(e.Member);
                    t.Executions.Add(label);
                    continue;
                }
                // отдельная модель: член iAssembly → правится фабрика; состояние модели «файл<состояние>»
                bool opened;
                Document d;
                try { d = (Document)BomCollector.OpenAssembly(app, e.Path, out opened); }
                catch (Exception ex) { notes.Add(label + ": " + ex.Message); continue; }
                try
                {
                    AssemblyComponentDefinition cd = ((AssemblyDocument)d).ComponentDefinition;
                    if (cd.IsiAssemblyMember)
                    {
                        string fp = cd.iAssemblyMember.ReferencedDocumentDescriptor.FullDocumentName;
                        Target t = get(fp);
                        t.MemberRows.Add(cd.iAssemblyMember.Row.MemberName);
                        t.Executions.Add(label);
                    }
                    else
                    {
                        string path = d.FullFileName;
                        Target t = get(path);
                        int lt = e.Path.IndexOf('<');
                        if (lt > 0 && e.Path.EndsWith(">")) t.States.Add(e.Path.Substring(lt + 1, e.Path.Length - lt - 2));
                        t.Executions.Add(label);
                    }
                }
                finally { if (opened) try { d.Close(true); } catch { } }
            }
            return order;
        }

        static int RenumberTarget(Application app, Target t, BomPositions positions, BomNumberChanges result,
                                  List<string> notes, out bool changed)
        {
            changed = false;
            bool opened;
            AssemblyDocument openedDoc = BomCollector.OpenAssembly(app, t.Path, out opened);
            // состояния модели переключаются в фабрике состояний, не в документе основного состояния
            AssemblyDocument asm = t.States.Count > 0 ? BomCollector.StateFactory(openedDoc) : openedDoc;
            int numbered = 0;
            try
            {
                Document doc = (Document)asm;
                if (!doc.IsModifiable) throw new Exception("сборка только для чтения — номера позиций не изменены");
                bool wasDirty = doc.Dirty;
                AssemblyComponentDefinition cd = asm.ComponentDefinition;
                BOM bom = cd.BOM;
                if (!bom.StructuredViewEnabled) { bom.StructuredViewEnabled = true; changed = true; }

                ModelStates ms = null;
                ModelState activeState = null;
                bool scopeSet = false;
                MemberEditScopeEnum oldScope = MemberEditScopeEnum.kEditActiveMember;
                if (t.States.Count > 0)
                {
                    ms = cd.ModelStates;
                    activeState = ms.ActiveModelState;
                    try { oldScope = ms.MemberEditScope; ms.MemberEditScope = MemberEditScopeEnum.kEditAllMembers; scopeSet = true; } catch { }
                }
                List<KeyValuePair<string, string>> changes = new List<KeyValuePair<string, string>>();
                Transaction tr = app.TransactionManager.StartTransaction((_Document)asm, "Позиции по групповой спецификации");
                try
                {
                    if (t.States.Count > 0)
                    {
                        List<string> numberedStates = new List<string>();
                        foreach (string s in t.States)
                        {
                            // состояние без своего BOM — нумеруется BOM состояния, которому он делегирован (один раз)
                            ModelState owner = BomCollector.BomOwner(ms[s]);
                            if (numberedStates.Contains(owner.Name)) continue;
                            numberedStates.Add(owner.Name);
                            BomCollector.ReleaseBomReferences();
                            owner.Activate();
                            asm.Update();
                            bool c;
                            // номера общие для всех состояний: после первого в BOM уже новые, старые — только в первом
                            numbered = Math.Max(numbered, NumberView(bom, positions, s == t.States[0] ? changes : null, out c));
                            changed |= c;
                        }
                    }
                    else if (cd.IsiAssemblyFactory && t.MemberRows.Count > 0)
                    {
                        bool c;
                        numbered = NumberFactory(asm, t.MemberRows, positions, changes, out c);
                        changed |= c;
                    }
                    else
                    {
                        bool c;
                        numbered = NumberView(bom, positions, changes, out c);
                        changed |= c;
                    }
                    tr.End();
                }
                catch { tr.Abort(); throw; }
                finally
                {
                    if (activeState != null) try { BomCollector.ReleaseBomReferences(); activeState.Activate(); } catch { }
                    // область правки состояний модели — как была у пользователя
                    if (scopeSet) try { ms.MemberEditScope = oldScope; } catch { }
                }

                // Ссылки на чертеже меняем только по завершённой транзакции.
                foreach (var pair in changes) result.Add(pair.Key, pair.Value);
                if (!changed)
                {
                    // номера уже совпадают со спецификацией: не сохраняем сборку и не пересоздаём члены iAssembly
                    try { if (!wasDirty) doc.Dirty = false; } catch { }
                    return numbered;
                }
                if (wasDirty)
                {
                    notes.Add(System.IO.Path.GetFileName(t.Path) + ": в сборке были несохранённые изменения — номера записаны, сохраните её сами.");
                    return numbered;
                }
                asm.Save2(false);

                // члены iAssembly — пересоздать, чтобы получили новые номера
                if (cd.IsiAssemblyFactory && t.MemberRows.Count > 0)
                {
                    iAssemblyFactory f = cd.iAssemblyFactory;
                    List<string> failed = new List<string>();
                    foreach (string m in t.MemberRows)
                    {
                        iAssemblyTableRow row = null;
                        for (int i = 1; i <= f.TableRows.Count; i++) if (f.TableRows[i].MemberName == m) row = f.TableRows[i];
                        if (row == null) continue;
                        try { f.CreateMember(row); }
                        catch (Exception ex) { failed.Add(m + " (" + ex.Message + ")"); }
                    }
                    if (failed.Count > 0) notes.Add("Не пересозданы члены iAssembly: " + string.Join(", ", failed));
                }
            }
            finally { if (opened) try { ((Document)openedDoc).Close(true); } catch { } }
            return numbered;
        }

        /// <summary>Номера строк структурированного BOM: строкам из спецификации — их позиция (с блокировкой),
        /// остальным — следующие свободные номера после наибольшего. Сначала номера рассчитываются; если они
        /// уже стоят (и заблокированы), BOM не меняется (changed = false). Иначе запись в два прохода, чтобы
        /// не было конфликтов номеров при перестановке.</summary>
        static int NumberView(BOM bom, BomPositions positions, List<KeyValuePair<string, string>> changes, out bool changed)
        {
            BOMView view = StructuredView(bom);
            List<BOMRow> rows = StructuredRows(view);
            string[] desired = new string[rows.Count];
            Collect(rows, desired, positions, null);
            return ResolveAndApply(view, rows, desired, positions, null, changes, out changed);
        }

        // Если включены все исполнения, однозначная общая таблица даёт номера
        // и для неактивных членов. Не переключаем их даже при исправлении дублей.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static bool TryNumberFactory(BOM bom, BomPositions positions, List<KeyValuePair<string, string>> changes,
                                     out int count, out bool changed)
        {
            count = 0;
            changed = false;
            BOMView view = StructuredView(bom);
            List<BOMRow> rows = StructuredRows(view);
            string[] original = rows.ConvertAll(r => r.ItemNumber).ToArray();
            string[] matched;
            try
            {
                if (!positions.TryFactoryPositions(ExportRows(view), original, out matched)) return false;
            }
            catch (Exception ex) { Log.Write("Сверка BOM фабрики, переход к обходу исполнений", ex); return false; }
            // Ошибка записи должна прервать транзакцию, повторять её другим способом нельзя.
            count = Apply(rows, original, matched, changes, out changed);
            return true;
        }

        /// <summary>Фабрика iAssembly: в её BOM есть строки для компонентов всех членов (замена по таблице,
        /// включение/исключение), но компонент строки и её количество — по активному члену; строки других
        /// членов показывают компонент активного члена с количеством 0. Поэтому номера собираются по очереди
        /// для каждого члена: он делается активным, и номер из спецификации получают строки с ненулевым
        /// количеством. Затем активный член восстанавливается.</summary>
        static int NumberFactory(AssemblyDocument asm, List<string> members, BomPositions positions,
                                 List<KeyValuePair<string, string>> changes, out bool changed)
        {
            AssemblyComponentDefinition cd = asm.ComponentDefinition;
            iAssemblyFactory f = cd.iAssemblyFactory;
            Dictionary<string, iAssemblyTableRow> table = new Dictionary<string, iAssemblyTableRow>();
            foreach (iAssemblyTableRow row in f.TableRows) table[row.MemberName] = row;
            int count;
            if (new HashSet<string>(members).SetEquals(table.Keys) &&
                TryNumberFactory(cd.BOM, positions, changes, out count, out changed)) return count;
            iAssemblyTableRow def = f.DefaultRow;
            iAssemblyTableRow active = def;
            string[] desired = null;
            HashSet<int> included = new HashSet<int>();
            try
            {
                foreach (string m in members)
                {
                    iAssemblyTableRow row;
                    if (!table.TryGetValue(m, out row)) continue;
                    if (row.MemberName != active.MemberName)
                    {
                        // иначе Inventor не пересчитает количества строк BOM (см. ReleaseBomReferences)
                        BomCollector.ReleaseBomReferences();
                        f.DefaultRow = row; active = row; asm.Update();
                    }
                    CollectFrom(cd.BOM, ref desired, positions, included, m);
                }
            }
            finally
            {
                if (active.MemberName != def.MemberName) { BomCollector.ReleaseBomReferences(); f.DefaultRow = def; asm.Update(); }
            }
            BOMView view = StructuredView(cd.BOM);
            List<BOMRow> rows = StructuredRows(view);
            if (desired == null || desired.Length != rows.Count) throw new Exception("не удалось сверить состав BOM фабрики");
            return ResolveAndApply(view, rows, desired, positions, included, changes, out changed);
        }

        /// <summary>Номера для строк BOM текущего члена фабрики. Обёртки строк живут только внутри метода,
        /// чтобы их можно было освободить перед сменой члена.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void CollectFrom(BOM bom, ref string[] desired, BomPositions positions, HashSet<int> included, string where)
        {
            List<BOMRow> rows = StructuredRows(StructuredView(bom));
            if (desired == null) desired = new string[rows.Count];
            else if (desired.Length != rows.Count) throw new Exception("состав BOM фабрики меняется при смене члена (" + where + ")");
            Collect(rows, desired, positions, included);
        }

        static BOMView StructuredView(BOM bom)
        {
            foreach (BOMView v in bom.BOMViews) if (v.ViewType == BOMViewTypeEnum.kStructuredBOMViewType) return v;
            throw new Exception("нет структурированного вида BOM");
        }

        static List<BOMRow> StructuredRows(BOMView view)
        {
            List<BOMRow> rows = new List<BOMRow>();
            foreach (BOMRow r in view.BOMRows) rows.Add(r);
            return rows;
        }

        /// <summary>Собираем запасные привязки по файлу и индексы строк, входящих
        /// хотя бы в одно из выбранных исполнений фабрики.</summary>
        static void Collect(List<BOMRow> rows, string[] desired, BomPositions positions, HashSet<int> included)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (desired[i] != null) continue;
                if (included != null)
                {
                    if (rows[i].ItemQuantity == 0) continue;
                    included.Add(i);
                }
                string key = BomCollector.RowKey(rows[i]);
                positions.TryByFile(key, out desired[i]);
            }
        }

        // В отличие от ComponentDefinitions[1], общая таблица содержит обозначения
        // всех исполнений, включая поднятые из фантомных сборок строки.
        static string[] ExportRows(BOMView view)
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GroupSpecB-" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                view.Export(path, FileFormatEnum.kUnicodeTextFileTabDelimitedFormat);
                return System.IO.File.ReadAllLines(path, System.Text.Encoding.Unicode);
            }
            finally
            {
                try { System.IO.File.Delete(path); } catch (Exception ex) { Log.Write("Временная выгрузка BOM", ex); }
            }
        }

        static int ResolveAndApply(BOMView view, List<BOMRow> rows, string[] desired, BomPositions positions, HashSet<int> included,
                                   List<KeyValuePair<string, string>> changes, out bool changed)
        {
            string[] original = rows.ConvertAll(r => r.ItemNumber).ToArray();
            positions.ResolveExport(ExportRows(view), original, included, desired);
            return Apply(rows, original, desired, changes, out changed);
        }

        static int Apply(List<BOMRow> rows, string[] original, string[] desired,
                         List<KeyValuePair<string, string>> changes, out bool changed)
        {
            changed = false;
            string[] plan = BomPositions.Plan(original, desired);
            int count = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (desired[i] != null) count++;
                if (changes != null) changes.Add(new KeyValuePair<string, string>(original[i], plan[i]));
                if (changed) continue;
                if (original[i] != plan[i]) changed = true;
                else if (desired[i] != null) { try { if (!rows[i].ItemNumberLocked) changed = true; } catch { } }
            }
            if (!changed) return count;

            // проход 1: снять блокировку и развести номера во временный диапазон
            for (int i = 0; i < rows.Count; i++)
            {
                if (original[i] == plan[i]) continue;
                try { if (rows[i].ItemNumberLocked) rows[i].ItemNumberLocked = false; } catch { }
                rows[i].ItemNumber = "~" + (i + 1);
            }
            // проход 2: окончательные номера
            for (int i = 0; i < rows.Count; i++)
            {
                if (original[i] != plan[i]) rows[i].ItemNumber = plan[i];
                if (desired[i] != null && !rows[i].ItemNumberLocked) rows[i].ItemNumberLocked = true;
            }
            // При отказе Inventor откатываем всю транзакцию, включая временные номера.
            for (int i = 0; i < rows.Count; i++)
                if (rows[i].ItemNumber != plan[i] || (desired[i] != null && !rows[i].ItemNumberLocked))
                    throw new InvalidOperationException("не удалось закрепить номер " + plan[i] + " в строке BOM " + (i + 1));
            return count;
        }

    }
}
