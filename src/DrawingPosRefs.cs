using System;
using System.Collections.Generic;
using Inventor;

namespace GroupSpecB
{
    /// <summary>Чтение позиционных выносок и обновление текстовых ссылок «поз.» после
    /// перенумерации BOM. Листы спецификации пропускаются.</summary>
    public static class DrawingPosRefs
    {
        /// <summary>Только позиционные выноски Inventor, включая все номера составной выноски.
        /// Ссылки «поз.» в тексте не означают, что позиция проставлена на виде.</summary>
        public static DrawingPositions ReadBalloons(DrawingDocument dwg, SpecData data, bool afterSave = false)
        {
            if (dwg == null) return null;
            DrawingPositions result = new DrawingPositions(data);
            var columns = new Dictionary<DrawingBOM, int>();
            try
            {
                bool checkViews = afterSave && dwg.RequiresUpdate;
                foreach (Sheet sheet in dwg.Sheets)
                {
                    if (SpecSession.IsSpecSheet(sheet)) continue;
                    try
                    {
                        if (sheet.Balloons.Count == 0) continue;
                        // Изменения состава и положения сборки могут оставить в неактивном
                        // листе старые выноски. Изменения шаблона листа пересчёта не требуют.
                        if (checkViews && NeedsBalloonUpdate(sheet, null))
                        {
                            if (dwg.DrawingSettings.DeferUpdates) { result.Incomplete = true; continue; }
                            sheet.Update();
                        }
                        string name = sheet.Name;
                        foreach (Balloon balloon in sheet.Balloons) ReadBalloon(balloon, name, result, columns);
                    }
                    catch (Exception ex) { result.Incomplete = true; Log.Write("Выноски листа", ex); }
                }
            }
            catch (Exception ex) { result.Incomplete = true; Log.Write("Выноски чертежа", ex); }
            return result;
        }

        static bool NeedsBalloonUpdate(Sheet sheet, ICollection<string> changes)
        {
            foreach (Balloon balloon in sheet.Balloons)
                foreach (BalloonValueSet value in balloon.BalloonValueSets)
                {
                    string old = value.Value;
                    if (string.IsNullOrWhiteSpace(old)) continue;
                    old = old.Trim();
                    if (changes != null && !changes.Contains(old)) continue;
                    if (value.Static || !string.IsNullOrEmpty(value.OverrideValue)) continue;
                    // При обновлении одного листа Inventor может сразу обновить все
                    // выноски общей DrawingBOM. В том числе при обмене номеров местами.
                    try
                    {
                        DrawingBOMRow row = value.ReferencedRow;
                        if (row != null && !row.Custom && row.BOMRow.ItemNumber != old) return true;
                    }
                    catch { if (changes != null) return true; }
                }
            return false;
        }

        /// <summary>Обновляем только листы с выносками изменённых позиций. Полное
        /// обновление большого чертежа перестраивает в том числе не связанные с ними виды.</summary>
        public static string UpdateBalloonSheets(DrawingDocument dwg, ICollection<string> changes, Action<string> progress)
        {
            if (dwg == null || changes == null || changes.Count == 0) return null;
            List<string> errors = new List<string>();
            foreach (Sheet sheet in dwg.Sheets)
            {
                if (SpecSession.IsSpecSheet(sheet)) continue;
                try
                {
                    if (!NeedsBalloonUpdate(sheet, changes)) continue;
                    if (dwg.DrawingSettings.DeferUpdates)
                        return "Обновление чертежа отложено в его настройках. Обновите виды для пересчёта выносок.";
                    if (progress != null) progress("Обновление выносок на листе " + sheet.Name);
                    sheet.Update();
                }
                catch (Exception ex) { errors.Add(sheet.Name + " — " + ex.Message); }
            }
            return errors.Count == 0 ? null : "Не удалось обновить выноски на листах: " + string.Join(", ", errors);
        }

        // У фантомной сборки в спецификацию входит вложенная деталь. Идём от сборки
        // к детали и выбираем первый компонент, который действительно есть в СП.
        static List<string> LeaderPath(Balloon balloon)
        {
            List<string> keys = new List<string>();
            try
            {
                foreach (LeaderNode node in balloon.Leader.AllLeafNodes)
                {
                    GeometryIntent intent = node.AttachedEntity;
                    DrawingCurve curve = intent == null ? null : intent.Geometry as DrawingCurve;
                    if (curve == null) continue;
                    object model = curve.ModelGeometry;
                    ComponentOccurrence occurrence = model is EdgeProxy ? ((EdgeProxy)model).ContainingOccurrence
                        : model is FaceProxy ? ((FaceProxy)model).ContainingOccurrence
                        : model is VertexProxy ? ((VertexProxy)model).ContainingOccurrence : null;
                    if (occurrence == null) continue;
                    foreach (ComponentOccurrence part in occurrence.OccurrencePath)
                        keys.Add(((Document)part.Definition.Document).FullDocumentName);
                }
            }
            catch { }   // у некоторых выносок Inventor не предоставляет геометрию
            return keys;
        }

        static int DesignationColumn(DrawingBOM table)
        {
            // Колонки зависят от шаблона и языка Inventor. Находим свойство Part Number по ID.
            int i = 0;
            foreach (DrawingBOMColumn column in table.DrawingBOMColumns)
            {
                i++;
                if (column.PropertyType != PropertyTypeEnum.kFileProperty) continue;
                string set;
                int id;
                column.GetFilePropertyId(out set, out id);
                if (id == (int)PropertiesForDesignTrackingPropertiesEnum.kPartNumberDesignTrackingProperties &&
                    string.Equals(set, "{32853F0F-3444-11D1-9E93-0060B03C1CA6}", StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return 0;
        }

        static void ReadBalloon(Balloon balloon, string sheet, DrawingPositions result, Dictionary<DrawingBOM, int> columns)
        {
            try
            {
                if (!balloon.Layer.Visible) return;
                string view = null;
                try { view = balloon.ParentView.ReferencedDocumentDescriptor.FullDocumentName; } catch { }
                // Только первая позиция составной выноски относится к геометрии под стрелкой.
                Func<List<string>> path = () => LeaderPath(balloon);
                foreach (BalloonValueSet value in balloon.BalloonValueSets)
                {
                    try
                    {
                        string item = null;
                        try { item = value.ItemNumber; } catch { }   // пользовательская выноска без строки BOM
                        string number = value.OverrideValue;
                        if (string.IsNullOrEmpty(number)) number = value.Value;
                        if (string.IsNullOrEmpty(number)) number = item;
                        string key = null, designation = null;
                        try
                        {
                            DrawingBOMRow row = value.ReferencedRow;
                            if (row != null && !row.Custom)
                            {
                                // Название и порядок столбцов общие для всех выносок этой таблицы.
                                try
                                {
                                    DrawingBOM table = row.Parent;
                                    int column;
                                    if (!columns.TryGetValue(table, out column))
                                        columns[table] = column = DesignationColumn(table);
                                    if (column > 0) designation = row[column].Value;
                                }
                                catch { } // свойства могут отсутствовать в шаблоне
                                key = BomCollector.RowKey(row.BOMRow);
                            }
                        }
                        catch { }   // номер остаётся доступен и без ссылки на строку BOM
                        result.Add(key, number, sheet, view, item, path, designation);
                    }
                    catch (Exception ex) { result.Incomplete = true; Log.Write("Номер выноски", ex); }
                    path = null;
                }
            }
            catch (Exception ex) { result.Incomplete = true; Log.Write("Позиционная выноска", ex); }
        }

        /// <summary>Заменяет старые номера позиций новыми. Возвращает отчёт или null, если замен не было.</summary>
        public static string Update(DrawingDocument dwg, IDictionary<string, string> map)
        {
            if (dwg == null || map == null || map.Count == 0) return null;
            List<string> used = new List<string>();
            List<string> errors = new List<string>();
            int texts = 0;
            foreach (Sheet sh in dwg.Sheets)
            {
                if (SpecSession.IsSpecSheet(sh)) continue;
                string where = sh.Name;
                try
                {
                    foreach (GeneralNote n in sh.DrawingNotes.GeneralNotes)
                        texts += Fix(() => n.FormattedText, v => n.FormattedText = v, map, used, errors, where);
                    foreach (LeaderNote n in sh.DrawingNotes.LeaderNotes)
                        texts += Fix(() => n.FormattedText, v => n.FormattedText = v, map, used, errors, where);
                }
                catch (Exception ex) { errors.Add(where + ": примечания — " + ex.Message); }

                try
                {
                    foreach (CustomTable t in sh.CustomTables)
                        for (int r = 1; r <= t.Rows.Count; r++)
                            for (int c = 1; c <= t.Columns.Count; c++)
                            {
                                Cell cell = t.Rows[r][c];
                                texts += Fix(() => cell.Value, v => cell.Value = v, map, used, errors, where + ", таблица «" + t.Title + "»");
                            }
                }
                catch (Exception ex) { errors.Add(where + ": таблицы — " + ex.Message); }

                try
                {
                    foreach (SketchedSymbol s in sh.SketchedSymbols)
                        foreach (Inventor.TextBox tb in s.Definition.Sketch.TextBoxes)
                        {
                            // постоянный текст общий для всех вставок обозначения — меняются только подсказки
                            string f;
                            try { f = tb.FormattedText; } catch { continue; }
                            if (f == null || f.IndexOf("<Prompt", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            texts += Fix(() => s.GetResultText(tb), v => s.SetPromptResultText(tb, v), map, used, errors, where + ", обозначение «" + s.Name + "»");
                        }
                }
                catch (Exception ex) { errors.Add(where + ": эскизные обозначения — " + ex.Message); }

                try
                {
                    foreach (DrawingSketch sk in sh.Sketches) texts += FixSketch(sk, map, used, errors, where);
                    foreach (DrawingView v in sh.DrawingViews)
                        foreach (DrawingSketch sk in v.Sketches) texts += FixSketch(sk, map, used, errors, where + ", вид " + v.Name);
                }
                catch (Exception ex) { errors.Add(where + ": эскизы — " + ex.Message); }
            }
            if (texts == 0 && errors.Count == 0) return null;
            used.Sort((a, b) => { int x, y; return int.TryParse(a, out x) && int.TryParse(b, out y) ? x.CompareTo(y) : string.CompareOrdinal(a, b); });
            List<string> pairs = used.ConvertAll(o => o + "→" + map[o]);
            string rep = "Ссылки «поз.» на листах: изменено текстов — " + texts + (pairs.Count > 0 ? " (" + string.Join(", ", pairs) + ")" : "") + ".";
            if (errors.Count > 0) rep += "\r\nНе изменены:\r\n" + string.Join("\r\n", errors);
            return rep;
        }

        static int FixSketch(DrawingSketch sk, IDictionary<string, string> map, List<string> used, List<string> errors, string where)
        {
            List<Inventor.TextBox> boxes = new List<Inventor.TextBox>();
            List<string> values = new List<string>();
            foreach (Inventor.TextBox tb in sk.TextBoxes)
            {
                string t = tb.FormattedText;
                string r = PosRefText.Replace(t, map, null);
                if (!ReferenceEquals(r, t)) { boxes.Add(tb); values.Add(r); }
            }
            if (boxes.Count == 0) return 0;
            int n = 0;
            bool edit = false;
            try
            {
                // тексты эскиза меняются только в режиме редактирования эскиза
                try { sk.Edit(); edit = true; } catch { }
                for (int i = 0; i < boxes.Count; i++)
                {
                    Inventor.TextBox tb = boxes[i];
                    n += Fix(() => tb.FormattedText, v => tb.FormattedText = v, map, used, errors, where + ", эскиз " + sk.Name);
                }
            }
            finally { if (edit) try { sk.ExitEdit(); } catch { } }
            return n;
        }

        /// <summary>Один текст: 1 — изменён, 0 — нет ссылок для замены или ошибка (в errors).</summary>
        static int Fix(Func<string> get, Action<string> set, IDictionary<string, string> map, List<string> used,
                       List<string> errors, string where)
        {
            string t = null;
            try
            {
                t = get();
                List<string> u = new List<string>();
                string r = PosRefText.Replace(t, map, u);
                if (ReferenceEquals(r, t)) return 0;
                set(r);
                foreach (string s in u) if (!used.Contains(s)) used.Add(s);
                return 1;
            }
            catch (Exception ex)
            {
                errors.Add(where + ": «" + Short(t) + "» — " + ex.Message);
                Log.Write("Ссылки поз.: " + where, ex);
                return 0;
            }
        }

        static string Short(string s)
        {
            if (s == null) return "";
            s = System.Text.RegularExpressions.Regex.Replace(s, "<[^<>]*>", " ").Trim();
            return s.Length > 60 ? s.Substring(0, 60) + "…" : s;
        }
    }
}
