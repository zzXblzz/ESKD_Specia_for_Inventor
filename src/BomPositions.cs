using System;
using System.Collections.Generic;
using System.Text;

namespace GroupSpecB
{
    /// <summary>Основная связь со спецификацией — файл. Для строк без доступного
    /// компонента используем свойства строки из структурированного вида Inventor.</summary>
    internal sealed class BomPositions
    {
        readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> properties = new Dictionary<string, string>();
        readonly Dictionary<string, string> factory = new Dictionary<string, string>();
        bool unique = true;

        public BomPositions(SpecData data)
        {
            foreach (SpecRow r in data.Rows)
            {
                bool numbered = !r.Hidden && !r.IsDocument && r.Source != RowSource.Manual && !string.IsNullOrWhiteSpace(r.Pos);
                // Отличаем явно исключённый файл от неизвестной ссылки из фантомной сборки.
                foreach (string key in r.AllKeys())
                    if (numbered || !files.ContainsKey(key)) files[key] = numbered ? r.Pos : null;
                string id = Identity(r.Designation, r.Name);
                if (r.Source == RowSource.Bom)
                {
                    if (id == null || factory.ContainsKey(id) || (numbered && (r.IsEdited("Designation") ||
                        (string.IsNullOrWhiteSpace(r.Designation) && r.IsEdited("Name"))))) unique = false;
                    else factory.Add(id, numbered ? r.Pos : null);
                }
                if (!numbered || id == null) continue;
                string pos;
                // Разные позиции с одним обозначением нельзя различить по выгрузке.
                properties[id] = properties.TryGetValue(id, out pos) && pos != r.Pos ? null : r.Pos;
            }
        }

        public bool TryByFile(string key, out string pos)
        {
            pos = null;
            return key != null && files.TryGetValue(key, out pos);
        }

        internal static string Identity(string designation, string name)
        {
            bool byName = string.IsNullOrWhiteSpace(designation);
            string value = ((byName ? name : designation) ?? "").Trim().ToUpperInvariant();
            if (value.Length == 0 || value == "(NULL)" || value.StartsWith("*")) return null;
            // Сохраняем индекс исполнения и знаки пунктуации. Пробелы и принудительные
            // переносы строк в спецификации могут отличаться от записи в iProperties.
            StringBuilder id = new StringBuilder(byName ? "N:" : "D:");
            foreach (char c in value)
            {
                if (char.IsWhiteSpace(c) || c == '$') continue;
                int i = "АВЕКМНОРСТУХ".IndexOf(c);
                id.Append(i < 0 ? c : "ABEKMHOPCTYX"[i]);
            }
            return id.Length == 2 ? null : id.ToString();
        }

        static int Column(string[] headers, params string[] aliases)
        {
            foreach (string alias in aliases)
                for (int i = 0; i < headers.Length; i++)
                    if (string.Equals(headers[i].Trim(), alias, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        // Исходный номер позиции нужен только для сверки порядка строк.
        // Номера BOM отдельных членов iAssembly могут отличаться от номеров фабрики.
        static string[] ExportIdentities(string[] lines, string[] original)
        {
            if (lines.Length != original.Length + 1)
                throw new InvalidOperationException("число строк в выгрузке BOM отличается от структурированного вида");
            string[] headers = lines[0].Split('\t');
            int item = Column(headers, "Номер", "Item", "Item Number");
            int part = Column(headers, "Обозначение", "Part Number");
            int name = Column(headers, "Описание", "Description", "Наименование", "Title");
            if (item < 0 || part < 0)
                throw new InvalidOperationException("в выгрузке BOM нет столбца номера или обозначения");
            string[] ids = new string[original.Length];
            for (int i = 0; i < original.Length; i++)
            {
                string[] cells = lines[i + 1].Split('\t');
                if (cells.Length != headers.Length || cells[item].Trim() != original[i].Trim())
                    throw new InvalidOperationException("не совпали строки структурированного вида и выгрузки BOM, строка " + (i + 1));
                ids[i] = Identity(cells[part], name < 0 ? "" : cells[name]);
            }
            return ids;
        }

        // Быстрая сверка только при взаимно однозначном соответствии ВСЕХ строк,
        // включая документацию. Неполные данные требуют обхода членов iAssembly.
        public bool FactoryMatches(string[] lines, string[] original, out string[] matched)
        {
            matched = null;
            if (!unique || factory.Count != original.Length || factory.Count == 0) return false;
            string[] ids = ExportIdentities(lines, original);
            HashSet<string> seen = new HashSet<string>();
            string[] desired = new string[ids.Length];
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == null || !seen.Add(ids[i]) || !factory.TryGetValue(ids[i], out desired[i])) return false;
            }
            string[] plan = Plan(original, desired);
            for (int i = 0; i < plan.Length; i++) if (plan[i] != original[i]) return false;
            matched = desired;
            return true;
        }

        public void ResolveExport(string[] lines, string[] original, HashSet<int> missing, string[] desired)
        {
            string[] ids = ExportIdentities(lines, original);
            for (int i = 0; i < ids.Length; i++)
            {
                if (!missing.Contains(i) || desired[i] != null) continue;
                string id = ids[i];
                string pos;
                if (id == null || !properties.TryGetValue(id, out pos)) continue;
                if (pos == null)
                    throw new InvalidOperationException("для строки BOM " + original[i] + " найдено несколько позиций спецификации");
                desired[i] = pos;
            }
        }

        public static string[] Plan(string[] original, string[] desired)
        {
            int max = 0, number;
            foreach (string pos in desired)
                if (int.TryParse(pos, out number)) max = Math.Max(max, number);
            // Сохраняем свободные служебные номера за пределами спецификации,
            // чтобы распознавание одной детали не сдвигало остальные строки.
            string[] plan = (string[])desired.Clone();
            HashSet<int> reserved = new HashSet<int>();
            for (int i = 0; i < plan.Length; i++)
                if (plan[i] == null && int.TryParse(original[i], out number) && number > max && reserved.Add(number))
                    plan[i] = original[i];
            int next = max;
            for (int i = 0; i < plan.Length; i++)
            {
                if (plan[i] != null) continue;
                do { next = checked(next + 1); } while (reserved.Contains(next));
                plan[i] = next.ToString();
            }
            return plan;
        }
    }
}
