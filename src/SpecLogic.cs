using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace GroupSpecB
{
    /// <summary>Правила ГОСТ 2.113-75 (вариант Б) и ГОСТ 2.106: обозначения исполнений,
    /// сведение BOM исполнений в одну таблицу, порядок записи и нумерация позиций.</summary>
    public static class SpecLogic
    {
        // номер исполнения: «-01»; с буквенным индексом — «-К», «-К.01» (буква, точка, номер)
        static readonly Regex ExecRx = new Regex(@"^(.*\S)\s*-\s*(\d{1,3}|\p{Lu}{1,2}(?:\.\d{1,3})?)$");
        static readonly Regex ExecNumRx = new Regex(@"^(?:(\p{Lu}{1,2})(?:\.(\d{1,3}))?|(\d{1,3}))$");
        // ГОСТ Р 2.102, табл. 1. Место схем (ГОСТ 2.701) между УЧ и ЭСК.
        // Собственная спецификация и рабочие чертежи деталей сюда не входят (2.106, п. 4.2.4).
        static readonly string[] DocCodes = {
            "ЭМД", "ЭСБ", "ЭМ", "СБ", "ВО", "ТЧ", "ГЧ", "МЭ", "МЧ", "УЧ",
            @"[ПТ]?[ЭГПХКВЛРЕС][0-7]", "ЭСК", "ВС", "ВД", "ВП", "ВИ", "ДП", "ПТ",
            "ЭП", "ТП", "ПЗ", "ВЭД", "ВДЭ", "ТУ", "ПМ", "ТБ", "РР", "И", "Д", "ЛУ", "УЛ"
        };
        // Отдельный код или суффикс обозначения. Не захватываем окончания слов, ссылки
        // «... по ТУ» и буквенные исполнения «-Д», «-К.01».
        static readonly Regex DocCodeRx = new Regex(
            @"^(?!.*-[А-ЯЁ]{1,2}$)(?:(?<base>[^\s$]*\d(?:-[А-ЯЁ]{1,2})?)[\s.$]*|(?<base>[^\s$]+?)[\s.$]+)?(?<code>" +
            string.Join("|", DocCodes) + @")$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex DocNameRx = new Regex(
            @"^(?:(?:сборочный|габаритный|теоретический|монтажный|электромонтажный|упаковочный) черт[её]ж|" +
            @"черт[её]ж общего вида|технические условия|пояснительная записка|программа и методика испытаний|" +
            @"схема электрическая (?:структурная|функциональная|принципиальная|соединений|подключения|общая|расположения))$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Обозначение без кода документа (например, «СБ»).</summary>
        public static string StripDocCode(string designation)
        {
            string d = (designation ?? "").Trim();
            Match m = DocCodeRx.Match(d);
            return m.Groups["base"].Success ? m.Groups["base"].Value : d;
        }

        /// <summary>Старые версии записывали в spec_section «Детали» даже для моделей документов.
        /// Явный перенос в редакторе имеет приоритет над автоматическим распознаванием.</summary>
        public static string AutoSection(string section, string designation, string name)
        {
            if (section != Sections.Parts && section != Sections.Other && !string.IsNullOrEmpty(section)) return section;
            string d = (designation ?? "").Trim();
            if (DocCodeRx.IsMatch(d)) return Sections.Documentation;
            string n = Norm(name);
            if (DocNameRx.IsMatch(n)) return Sections.Documentation;
            // Например, Part Number = «Деталь1», Description = «ГЧ».
            Match m = DocCodeRx.Match(n);
            if (m.Success && n.Length >= 2 && (d == "" || !m.Groups["base"].Success)) return Sections.Documentation;
            return section;
        }

        /// <summary>Разбирает «АБВГ.123456.789-01» на базовое обозначение и номер исполнения («01»); номер
        /// бывает и с буквенным индексом: «100.32.07.00.00-К.01» → «К.01», «…-К» → «К». Номер исполнения
        /// бывает только у обозначения вида ЕСКД — без пробелов и с точкой в базовой части; в «ГОСТ 7798-70»
        /// или «DIN 6921-8» число после дефиса — не номер исполнения.</summary>
        public static bool SplitExecution(string designation, out string baseDes, out string number)
        {
            string d = StripDocCode(designation);
            Match m = ExecRx.Match(d);
            if (m.Success && IsEskdBase(m.Groups[1].Value)) { baseDes = m.Groups[1].Value; number = m.Groups[2].Value; return true; }
            baseDes = d; number = "";
            return false;
        }

        /// <summary>Обозначение без номера исполнения: «АБВГ.123456.789-01» → «АБВГ.123456.789»;
        /// обозначение без номера исполнения ЕСКД возвращается как есть.</summary>
        public static string WithoutExecution(string designation)
        {
            string b, n;
            return SplitExecution(designation, out b, out n) ? b : (designation ?? "").Trim();
        }

        static bool IsEskdBase(string b)
        {
            return b.IndexOf('.') > 0 && !Regex.IsMatch(b, @"\s");
        }

        public static string GuessBaseDesignation(List<Execution> execs)
        {
            Dictionary<string, int> cnt = new Dictionary<string, int>();
            string best = ""; int bestN = 0;
            foreach (Execution e in execs)
            {
                string b, n;
                SplitExecution(e.Designation, out b, out n);
                if (b == "") continue;
                int c; cnt.TryGetValue(b, out c); c++; cnt[b] = c;
                if (c > bestN) { bestN = c; best = b; }
            }
            return best;
        }

        public static string LabelFor(string designation, string baseDes)
        {
            string b, n;
            if (SplitExecution(designation, out b, out n) && b == baseDes)
            {
                if (!char.IsDigit(n[0])) return n;   // «К», «К.01»
                return n.TrimStart('0') == "" ? "–" : n.PadLeft(2, '0');
            }
            return "–";
        }

        public static string BaseDesignation(SpecData data)
        {
            if (!string.IsNullOrEmpty(data.BaseDesignation)) return data.BaseDesignation.Trim();
            return GuessBaseDesignation(data.Executions);
        }

        /// <summary>Обозначение специфицируемого изделия: для ГОСТ 2.106 — полное обозначение основного
        /// исполнения («…-01» тоже), для групповой — базовое обозначение исполнений.</summary>
        public static string SpecifiedDesignation(SpecData data)
        {
            if (data.Is2106)
            {
                List<Execution> q = data.QtyExecutions();
                if (q.Count > 0 && !string.IsNullOrEmpty(q[0].Designation)) return StripDocCode(q[0].Designation);
            }
            return BaseDesignation(data);
        }

        // Приоритет у актуальной строки основного исполнения, затем у данных спецификации.
        public static string MainDesignation(Execution main, List<Execution> rows, string fallback)
        {
            if (rows != null)
            {
                Execution best = null;
                foreach (Execution row in rows)
                {
                    if (string.IsNullOrWhiteSpace(row.Designation)) continue;
                    if (main != null && !string.IsNullOrEmpty(main.Member) && row.Member == main.Member)
                        return row.Designation.Trim();
                    if (best == null || CompareExecutions(row, best) < 0) best = row;
                }
                if (main == null && best != null) return best.Designation.Trim();
            }
            return main != null && !string.IsNullOrWhiteSpace(main.Designation) ? main.Designation.Trim() : fallback;
        }

        public const string AsmDrawingKey = "auto:assembly-drawing";

        /// <summary>Порядок исполнений по обозначению: основное (без номера), «-01», «-02» …, затем исполнения
        /// с буквенным индексом по алфавиту индекса: «-К», «-К.01», «-К.02» … Обозначение без номера
        /// исполнения считается основным.</summary>
        public static int CompareExecutions(Execution a, Execution b)
        {
            string la, lb; int na, nb;
            ExecutionOrder(a, out la, out na);
            ExecutionOrder(b, out lb, out nb);
            int c = string.CompareOrdinal(la, lb);
            return c != 0 ? c : na.CompareTo(nb);
        }

        static void ExecutionOrder(Execution e, out string letters, out int number)
        {
            letters = ""; number = 0;
            string b, n;
            if (!SplitExecution(e.Designation, out b, out n)) return;
            Match m = ExecNumRx.Match(n);
            if (!m.Success) return;
            if (m.Groups[3].Success) { number = int.Parse(m.Groups[3].Value); return; }
            letters = m.Groups[1].Value;
            number = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : -1;   // «-К» раньше «-К.00»
        }

        /// <summary>Порядок граф исполнений: по обозначению (CompareExecutions), а если порядок задан в
        /// редакторе (SpecData.ManualExecOrder) — как в прежнем списке; новые исполнения — после известных,
        /// по обозначению.</summary>
        public static void OrderExecutions(List<ExecutionBom> boms, List<Execution> previous, bool manual)
        {
            Dictionary<string, int> idx = new Dictionary<string, int>();
            if (manual) for (int i = 0; i < previous.Count; i++) if (!idx.ContainsKey(previous[i].Key)) idx[previous[i].Key] = i;
            StableSort(boms, (a, b) =>
            {
                int ia, ib;
                bool ka = idx.TryGetValue(a.Execution.Key, out ia), kb = idx.TryGetValue(b.Execution.Key, out ib);
                if (ka && kb) return ia.CompareTo(ib);
                if (ka != kb) return ka ? -1 : 1;
                return CompareExecutions(a.Execution, b.Execution);
            });
        }

        /// <summary>Перемещение исполнения в списке граф (кнопки ▲/▼ на вкладке «Исполнения»). Порядок
        /// сохраняется в чертеже и при повторном чтении BOM не меняется. Первое исполнение — основное:
        /// для строк BOM заново определяется, применяются ли они в нём.</summary>
        public static bool MoveExecution(SpecData data, Execution e, int dir)
        {
            int i = data.Executions.IndexOf(e), j = i + dir;
            if (i < 0 || j < 0 || j >= data.Executions.Count) return false;
            data.Executions[i] = data.Executions[j];
            data.Executions[j] = e;
            data.ManualExecOrder = true;
            UpdateInMain(data);
            return true;
        }

        /// <summary>Порядок исполнений по обозначению (отменяет порядок, заданный вручную).</summary>
        public static void SortExecutions(SpecData data)
        {
            List<Execution> ex = new List<Execution>(data.Executions);
            StableSort(ex, CompareExecutions);
            data.Executions = ex;
            data.ManualExecOrder = false;
            UpdateInMain(data);
        }

        static void UpdateInMain(SpecData data)
        {
            if (data.Executions.Count == 0) return;
            string main = data.Executions[0].Key;
            foreach (SpecRow r in data.Rows)
                if (r.Source == RowSource.Bom) r.InMain = r.GetQty(main) != "";
        }

        /// <summary>Сводит BOM исполнений в данные спецификации, сохраняя ручные правки. Порядок записи и
        /// номера позиций назначаются только новой спецификации (в данных ещё нет строк BOM, в т. ч. после
        /// «Загрузить из BOM»).</summary>
        public static void Merge(SpecData data, List<ExecutionBom> boms)
        {
            bool fresh = !data.Rows.Exists(r => r.Source == RowSource.Bom);
            // Графы исполнений — по возрастанию номера исполнения («–» — основное — первым, исполнения с
            // буквенным индексом «-К.01» — после цифровых) или в порядке, заданном в редакторе.
            OrderExecutions(boms, data.Executions, data.ManualExecOrder);
            // Исполнения: сохраняем включение и подписи уже известных исполнений.
            Dictionary<string, Execution> oldEx = new Dictionary<string, Execution>();
            foreach (Execution e in data.Executions) oldEx[e.Key] = e;
            data.Executions = new List<Execution>();
            foreach (ExecutionBom eb in boms)
            {
                Execution e = eb.Execution;
                Execution old;
                if (oldEx.TryGetValue(e.Key, out old))
                {
                    e.Enabled = old.Enabled;
                    e.Label = old.Label;
                }
                data.Executions.Add(e);
            }
            string baseDes = BaseDesignation(data);
            foreach (Execution e in data.Executions)
                if (string.IsNullOrEmpty(e.Label)) e.Label = LabelFor(e.Designation, baseDes);

            // Строки из BOM. Элементы с одинаковым обозначением (без обозначения — с одинаковым
            // наименованием) сливаются в одну строку, количества суммируются — в т. ч. разные файлы
            // одной детали.
            Dictionary<string, SpecRow> existing = new Dictionary<string, SpecRow>(StringComparer.OrdinalIgnoreCase);
            foreach (SpecRow r in data.Rows)
            {
                if (r.Source != RowSource.Bom) continue;
                foreach (string k in r.AllKeys()) if (!existing.ContainsKey(k)) existing[k] = r;
            }
            Dictionary<string, SpecRow> byMerge = new Dictionary<string, SpecRow>();
            HashSet<SpecRow> used = new HashSet<SpecRow>();
            List<SpecRow> added = new List<SpecRow>();
            string mainKey = boms.Count > 0 ? boms[0].Execution.Key : "";
            foreach (ExecutionBom eb in boms)
            {
                Dictionary<SpecRow, double> sums = new Dictionary<SpecRow, double>();
                Dictionary<SpecRow, string> texts = new Dictionary<SpecRow, string>();
                foreach (BomItem it in eb.Items)
                {
                    string mk = MergeKey(it);
                    SpecRow row;
                    if (!byMerge.TryGetValue(mk, out row))
                    {
                        if (!existing.TryGetValue(it.Key, out row) || used.Contains(row))
                        {
                            row = new SpecRow();
                            row.Source = RowSource.Bom;
                            added.Add(row);
                        }
                        used.Add(row);
                        byMerge[mk] = row;
                        row.Key = it.Key;
                        row.MergedKeys.Clear();
                        row.InMain = false;
                        row.BomItem = it.ItemNumber;
                        if (!row.IsEdited("Designation")) row.Designation = it.Designation;
                        if (!row.IsEdited("Name")) row.Name = it.Name;
                        row.SetSection(row.IsEdited("Section") ? row.Section : AutoSection(it.Section, row.Designation, row.Name));
                        if (!row.IsEdited("Format")) row.Format = Sections.HasFormat(row.Section) ? it.Format : "";
                        if (!row.IsEdited("Note")) row.Note = it.Unit != "" && it.Note == "" ? it.Unit : it.Note;
                        row.Unit = it.Unit;
                        row.Material = it.Material ?? "";
                        // количества пересчитываются целиком, кроме исправленных вручную
                        List<QtyEntry> keep = new List<QtyEntry>();
                        foreach (QtyEntry q in row.Qty) if (row.IsEdited("Qty:" + q.Exec)) keep.Add(q);
                        row.Qty = keep;
                    }
                    if (!string.Equals(it.Key, row.Key, StringComparison.OrdinalIgnoreCase) &&
                        !row.MergedKeys.Exists(k => string.Equals(k, it.Key, StringComparison.OrdinalIgnoreCase)))
                        row.MergedKeys.Add(it.Key);
                    if (eb.Execution.Key == mainKey)
                    {
                        row.InMain = true;
                        if (string.IsNullOrEmpty(row.BomItem)) row.BomItem = it.ItemNumber;
                    }
                    double qty;
                    if (TryParseQty(it.Qty, out qty))
                    {
                        double s; sums.TryGetValue(row, out s); sums[row] = s + qty;
                    }
                    else texts[row] = it.Qty;
                }
                foreach (KeyValuePair<SpecRow, double> kv in sums)
                    if (!kv.Key.IsEdited("Qty:" + eb.Execution.Key)) kv.Key.SetQty(eb.Execution.Key, FormatQty(kv.Value));
                foreach (KeyValuePair<SpecRow, string> kv in texts)
                    if (!sums.ContainsKey(kv.Key) && !kv.Key.IsEdited("Qty:" + eb.Execution.Key)) kv.Key.SetQty(eb.Execution.Key, kv.Value);
            }

            List<SpecRow> rows = new List<SpecRow>();
            foreach (SpecRow r in data.Rows)
            {
                if (r.Source == RowSource.Bom && !used.Contains(r)) continue; // больше нет в BOM
                rows.Add(r);
            }
            rows.AddRange(added);
            data.Rows = rows;
            EnsureAssemblyDrawingRow(data);
            if (!fresh)
            {
                // спецификация уже была: порядок строк и номера позиций не меняются (новые строки — в конце
                // своего раздела, без позиции) — перенумерация только по кнопке «Перенумеровать»
                GroupBySection(data);
            }
            else if (data.ManualOrder)
            {
                GroupBySection(data);
                Renumber(data);
            }
            else SortAndNumber(data);
        }

        /// <summary>«Загрузить из BOM»: отменяет ручные правки — строки BOM удаляются и при следующем чтении BOM
        /// создаются заново из 3D-моделей (графы, количества, флажок «В СП», порядок, позиции). У строки
        /// «Сборочный чертеж» снимаются правки; строки, добавленные вручную (документы, материалы), остаются.</summary>
        public static void DiscardEdits(SpecData data)
        {
            data.Rows.RemoveAll(r => r.Source == RowSource.Bom);
            foreach (SpecRow r in data.Rows)
            {
                if (r.Key != AsmDrawingKey) continue;
                r.Edited.Clear();
                r.Hidden = false;
            }
            data.ManualOrder = false;
        }

        static string Norm(string s)
        {
            return System.Text.RegularExpressions.Regex.Replace((s ?? "").Replace('$', ' '), @"\s+", " ").Trim().ToUpperInvariant();
        }

        /// <summary>Ключ слияния: обозначение, а если его нет — наименование; плюс единица измерения, чтобы
        /// не складывать количества в разных единицах (один материал в мм и в кг — две строки).</summary>
        static string MergeKey(BomItem it)
        {
            string u = "|U:" + Norm(it.Unit);
            string d = Norm(it.Designation);
            if (d != "") return "D:" + d + u;
            string n = Norm(it.Name);
            if (n != "") return "N:" + n + u;
            return "K:" + it.Key;
        }

        static readonly System.Globalization.CultureInfo Ru = new System.Globalization.CultureInfo("ru-RU");

        public static bool TryParseQty(string s, out double v)
        {
            return double.TryParse((s ?? "").Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
                                   System.Globalization.CultureInfo.InvariantCulture, out v);
        }

        /// <summary>Количество: дробное — с округлением до 3 знаков после запятой, без нулей в конце.</summary>
        public static string FormatQty(double v)
        {
            return Math.Round(v, 3, MidpointRounding.AwayFromZero).ToString("0.###", Ru);
        }

        /// <summary>Собирает строки по разделам, не меняя порядка внутри раздела.</summary>
        public static void GroupBySection(SpecData data)
        {
            List<SpecRow> rows = new List<SpecRow>(data.Rows);
            StableSort(rows, (a, b) => Sections.IndexOf(a.Section).CompareTo(Sections.IndexOf(b.Section)));
            data.Rows = rows;
        }

        public static void EnsureAssemblyDrawingRow(SpecData data)
        {
            SpecRow asmRow = data.Rows.Find(r => r.Key == AsmDrawingKey);
            string spec = !string.IsNullOrEmpty(data.Settings.SpecDesignation)
                ? StripDocCode(data.Settings.SpecDesignation) : SpecifiedDesignation(data);
            // Если сам сборочный чертёж уже есть в BOM, его применяемость задают исполнения.
            bool fromBom = (asmRow == null || !asmRow.IsEdited("Designation")) && data.Rows.Exists(r =>
            {
                if (r.Source != RowSource.Bom || !r.IsDocument) return false;
                Match m = DocCodeRx.Match((r.Designation ?? "").Trim());
                return string.Equals(m.Groups["code"].Value, "СБ", StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(m.Groups["base"].Value, spec, StringComparison.OrdinalIgnoreCase);
            });
            if (!data.Settings.AddAssemblyDrawing || fromBom)
            {
                if (asmRow != null) data.Rows.Remove(asmRow);
                return;
            }
            if (asmRow == null)
            {
                asmRow = new SpecRow();
                asmRow.Source = RowSource.Manual;
                asmRow.Key = AsmDrawingKey;
                asmRow.Section = Sections.Documentation;
                data.Rows.Insert(0, asmRow);
            }
            if (!asmRow.IsEdited("Designation")) asmRow.Designation = spec + "СБ";
            if (!asmRow.IsEdited("Name")) asmRow.Name = "Сборочный чертеж";
            if (!asmRow.IsEdited("Format"))
                asmRow.Format = !string.IsNullOrEmpty(data.DrawingFormat) ? data.DrawingFormat : data.Settings.AssemblyDrawingFormat ?? "";
            foreach (Execution e in data.Executions)
                if (!asmRow.IsEdited("Qty:" + e.Key)) asmRow.SetQty(e.Key, "X");
        }

        /// <summary>Естественное сравнение строк: «Деталь 2» &lt; «Деталь 10».</summary>
        public static int NaturalCompare(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                    if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                    int c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }

        static string SortKey(SpecRow r)
        {
            return Sections.SortByName(r.Section) ? r.Name + " " + r.Designation : r.Designation + " " + r.Name;
        }

        /// <summary>Ключ группы для порядка записи: исполнения одной составной части (одно базовое
        /// обозначение: «…519-02», «…519-03») записываются подряд, но каждое получает свой номер позиции.
        /// Номера позиций BOM для группировки не используются: надстройка сама их перенумеровывает.</summary>
        static string GroupKey(SpecRow r)
        {
            if (!Sections.HasExecutions(r.Section)) return "R:" + r.Id;
            string b, n;
            SplitExecution(r.Designation, out b, out n);
            if (!string.IsNullOrEmpty(b)) return "D:" + b.ToUpperInvariant();
            return "R:" + r.Id;
        }

        class Group
        {
            public string Key;
            public List<SpecRow> Rows = new List<SpecRow>();
            public bool InMain;
            public int FirstIndex;
        }

        /// <summary>Порядок записи по ГОСТ 2.106 и 2.113 п. 5.5.2 д): по разделам; в разделе — составные
        /// части основного исполнения, затем не применявшиеся в нём; варианты одной позиции подряд,
        /// по возрастанию обозначения (без номера исполнения, затем -01, -02 …).
        /// Затем — сквозная нумерация позиций.</summary>
        public static void SortAndNumber(SpecData data)
        {
            List<SpecRow> result = new List<SpecRow>();
            foreach (string section in Sections.Order)
            {
                List<SpecRow> secRows = data.Rows.FindAll(r => r.Section == section);
                result.AddRange(OrderSection(section, secRows, data));
            }
            // строки с неизвестным разделом — в конец
            foreach (SpecRow r in data.Rows)
                if (Array.IndexOf(Sections.Order, r.Section) < 0) result.Add(r);
            data.Rows = result;
            Renumber(data);
        }

        static List<SpecRow> OrderSection(string section, List<SpecRow> rows, SpecData data)
        {
            if (section == Sections.Documentation)
            {
                List<SpecRow> docs = new List<SpecRow>(rows);
                StableSort(docs, CompareDocuments);
                SpecRow asm = docs.Find(r => r.Key == AsmDrawingKey);
                if (asm != null) { docs.Remove(asm); docs.Insert(0, asm); }
                return docs;
            }
            List<Group> groups = new List<Group>();
            Dictionary<string, Group> byKey = new Dictionary<string, Group>();
            for (int i = 0; i < rows.Count; i++)
            {
                SpecRow r = rows[i];
                string k = GroupKey(r);
                Group g;
                if (!byKey.TryGetValue(k, out g))
                {
                    g = new Group { Key = k, FirstIndex = i };
                    byKey[k] = g; groups.Add(g);
                }
                g.Rows.Add(r);
                if (r.InMain || r.Source != RowSource.Bom && HasQty(r, data.Executions.Count > 0 ? data.Executions[0].Key : ""))
                    g.InMain = true;
            }
            // варианты одной составной части («…02.01», «…02.01-01») — по возрастанию обозначения, какой бы
            // из них ни входил в основное исполнение: основное исполнение влияет только на место группы
            foreach (Group g in groups)
                StableSort(g.Rows, (a, b) => NaturalCompare(SortKey(a), SortKey(b)));
            StableSort(groups, (a, b) =>
            {
                if (a.InMain != b.InMain) return a.InMain ? -1 : 1;
                return NaturalCompare(SortKey(a.Rows[0]), SortKey(b.Rows[0]));
            });
            List<SpecRow> res = new List<SpecRow>();
            foreach (Group g in groups) res.AddRange(g.Rows);
            return res;
        }

        static int CompareDocuments(SpecRow a, SpecRow b)
        {
            Match ma = DocCodeRx.Match((a.Designation ?? "").Trim());
            Match mb = DocCodeRx.Match((b.Designation ?? "").Trim());
            int c = NaturalCompare(ma.Success ? ma.Groups["base"].Value : a.Designation,
                                   mb.Success ? mb.Groups["base"].Value : b.Designation);
            if (c != 0) return c;
            c = DocumentOrder(ma).CompareTo(DocumentOrder(mb));
            return c != 0 ? c : NaturalCompare(a.Designation, b.Designation);
        }

        static int DocumentOrder(Match m)
        {
            if (!m.Success) return DocCodes.Length;
            int i = Array.IndexOf(DocCodes, m.Groups["code"].Value.ToUpperInvariant());
            return i < 0 ? Array.IndexOf(DocCodes, "УЧ") + 1 : i;
        }

        static bool HasQty(SpecRow r, string exec)
        {
            return exec != "" && r.GetQty(exec) != "";
        }

        /// <summary>Сквозная нумерация: у каждой составной части — свой номер позиции, который пишется
        /// в её строке. Номера, введённые вручную, сохраняются; остальные строки получают следующие
        /// свободные номера.</summary>
        public static void Renumber(SpecData data)
        {
            HashSet<int> manual = new HashSet<int>();
            foreach (SpecRow r in data.Rows)
            {
                int p;
                if (r.Section != Sections.Documentation && !r.Hidden && data.InSpec2106(r) && r.IsEdited("Pos") && int.TryParse(r.Pos, out p)) manual.Add(p);
            }
            int next = 0;
            string lastSection = null;
            int reserve = Math.Max(0, data.Settings.PosReserve);
            foreach (SpecRow r in data.Rows)
            {
                if (r.Section == Sections.Documentation) { r.Pos = ""; continue; }
                if (r.Hidden) { r.Pos = ""; continue; }
                if (!data.InSpec2106(r)) { if (!r.IsEdited("Pos")) r.Pos = ""; continue; }   // только в других исполнениях
                // новый раздел начинается с пропуском номеров — резерв в конце предыдущего раздела
                if (lastSection != null && r.Section != lastSection) next += reserve;
                lastSection = r.Section;
                int p;
                if (r.IsEdited("Pos") && int.TryParse(r.Pos, out p)) { next = Math.Max(next, p); continue; }
                do { next++; } while (manual.Contains(next));
                r.Pos = next.ToString();
            }
        }

        /// <summary>Повторяющиеся номера позиций (возможны только при ручном вводе).</summary>
        public static List<string> DuplicatePositions(SpecData data)
        {
            Dictionary<string, int> cnt = new Dictionary<string, int>();
            foreach (SpecRow r in data.Rows)
            {
                if (r.Hidden || string.IsNullOrEmpty(r.Pos)) continue;
                int c; cnt.TryGetValue(r.Pos, out c); cnt[r.Pos] = c + 1;
            }
            List<string> res = new List<string>();
            foreach (KeyValuePair<string, int> kv in cnt) if (kv.Value > 1) res.Add(kv.Key);
            return res;
        }
        /// <summary>Сортировка, сохраняющая исходный порядок равных элементов.</summary>
        public static void StableSort<T>(List<T> list, Comparison<T> cmp)
        {
            List<KeyValuePair<int, T>> tmp = new List<KeyValuePair<int, T>>();
            for (int i = 0; i < list.Count; i++) tmp.Add(new KeyValuePair<int, T>(i, list[i]));
            tmp.Sort((a, b) =>
            {
                int c = cmp(a.Value, b.Value);
                return c != 0 ? c : a.Key.CompareTo(b.Key);
            });
            for (int i = 0; i < list.Count; i++) list[i] = tmp[i].Value;
        }
    }
}
