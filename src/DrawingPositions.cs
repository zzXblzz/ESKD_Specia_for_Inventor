using System;
using System.Collections.Generic;

namespace GroupSpecB
{
    public enum PositionStatus { Unchecked, Found, Missing, Mismatch }

    /// <summary>Привязки видимых выносок к строкам при чтении чертежа. При правке «Поз.»
    /// меняется только результат сравнения, сама привязка остаётся прежней.</summary>
    public sealed class DrawingPositions
    {
        readonly Dictionary<string, SpecRow> byKey = new Dictionary<string, SpecRow>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, SpecRow> byDesignation = new Dictionary<string, SpecRow>();
        readonly Dictionary<string, Execution> executions = new Dictionary<string, Execution>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<SpecRow, List<Mark>> marks = new Dictionary<SpecRow, List<Mark>>();
        readonly HashSet<string> all = new HashSet<string>();
        readonly HashSet<string> unlinked = new HashSet<string>();
        public bool Incomplete;

        class Mark
        {
            public string Number;
            public string Sheet;
        }

        public DrawingPositions(SpecData data)
        {
            foreach (Execution e in data.Executions) executions[e.Key] = e;
            foreach (SpecRow row in data.Rows)
            {
                foreach (string key in row.AllKeys()) byKey[key] = row;
                if (row.Source != RowSource.Bom || row.IsDocument) continue;
                string id = BomPositions.Identity(row.Designation, null);
                if (id != null) byDesignation[id] = byDesignation.ContainsKey(id) ? null : row;
            }
        }

        SpecRow Find(string key)
        {
            SpecRow row;
            return key != null && byKey.TryGetValue(key, out row) ? row : null;
        }

        // У iAssembly строка DrawingBOM может вернуть файл из другого исполнения фабрики.
        // Сначала проверяем состав вида, затем путь от сборки к геометрии под стрелкой.
        SpecRow Resolve(string key, string view, string item, Func<List<string>> path, string designation)
        {
            Execution exec;
            executions.TryGetValue(view ?? "", out exec);
            SpecRow row = Find(key);
            if (row != null && (exec == null || row.GetQty(exec.Key) != "")) return row;
            // У поднятой через фантом строки могут отсутствовать и файл, и геометрия
            // выноски. Обозначение DrawingBOM остаётся доступным даже при OverrideValue.
            if (string.IsNullOrEmpty(key) && !string.IsNullOrWhiteSpace(designation))
            {
                string id = BomPositions.Identity(designation, null);
                SpecRow component;
                if (id != null && byDesignation.TryGetValue(id, out component) && component != null &&
                    (exec == null || component.GetQty(exec.Key) != "")) return component;
            }
            if (path != null)
            {
                foreach (string file in path())
                {
                    SpecRow actual = Find(file);
                    if (actual != null && (exec == null || actual.GetQty(exec.Key) != "")) return actual;
                }
            }
            // Если фабрика вернула чужое исполнение, а геометрия недоступна, ищем
            // однозначное соответствие исходному номеру выноски до OverrideValue.
            if (row == null || exec == null || string.IsNullOrWhiteSpace(item)) return null;
            SpecRow match = null;
            foreach (SpecRow candidate in byKey.Values)
            {
                if (candidate == match || candidate.Hidden || candidate.IsDocument ||
                    candidate.Pos != item || candidate.GetQty(exec.Key) == "") continue;
                if (match != null) return null;
                match = candidate;
            }
            return match;
        }

        public void Add(string key, string number, string sheet = "", string view = null,
                        string item = null, Func<List<string>> path = null, string designation = null)
        {
            if (string.IsNullOrWhiteSpace(number)) return;
            number = number.Trim();
            all.Add(number);
            SpecRow row = Resolve(key, view, item, path, designation);
            if (row == null)
            {
                if (string.IsNullOrEmpty(key)) unlinked.Add(number);
                return;
            }
            List<Mark> list;
            if (!marks.TryGetValue(row, out list)) marks[row] = list = new List<Mark>();
            if (!list.Exists(m => m.Number == number && m.Sheet == sheet))
                list.Add(new Mark { Number = number, Sheet = sheet });
        }

        public static PositionStatus Status(DrawingPositions positions, SpecRow row, out string tip)
        {
            tip = "";
            if (row.IsDocument || row.Hidden || string.IsNullOrWhiteSpace(row.Pos)) return PositionStatus.Unchecked;
            if (positions == null)
            {
                tip = "Откройте редактор из чертежа, чтобы проверить выноски.";
                return PositionStatus.Unchecked;
            }
            string pos = row.Pos.Trim();
            List<Mark> list;
            if (positions.marks.TryGetValue(row, out list))
            {
                List<string> differences = new List<string>();
                foreach (Mark m in list)
                    if (m.Number != pos) differences.Add("№ " + m.Number + (m.Sheet == "" ? "" : " (" + m.Sheet + ")"));
                if (differences.Count > 0)
                {
                    tip = "На чертеже другой номер — " + string.Join(", ", differences);
                    return PositionStatus.Mismatch;
                }
                tip = "Позиция отмечена на чертеже. " + string.Join(", ", list.ConvertAll(m => m.Sheet));
                return PositionStatus.Found;
            }
            // У ручной строки или выноски без связи с BOM можно проверить только сам номер.
            if ((string.IsNullOrEmpty(row.Key) ? positions.all : positions.unlinked).Contains(pos))
            {
                tip = "Номер найден на чертеже. Связь с моделью недоступна.";
                return PositionStatus.Found;
            }
            tip = positions.Incomplete ? "Не все выноски удалось проверить." : "Выноска позиции не найдена.";
            return positions.Incomplete ? PositionStatus.Unchecked : PositionStatus.Missing;
        }
    }
}
