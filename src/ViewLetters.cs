using System;
using System.Collections.Generic;

namespace GroupSpecB
{
    /// <summary>Буквенные обозначения видов, разрезов и сечений по ЕСКД: прописные буквы русского алфавита
    /// по порядку без повторений, кроме букв, запрещённых ГОСТ 2.305 и ГОСТ 2.316 (Ё, З, Й, О, Х, Ч, Ъ, Ы, Ь).
    /// Когда букв не хватает — с цифровым индексом: А1, Б1, … А2, …</summary>
    public static class ViewLetters
    {
        public const string Alphabet = "АБВГДЕЖИКЛМНПРСТУФЦШЩЭЮЯ";

        /// <summary>Обозначение с номером index (с 0): 0 → «А», 23 → «Я», 24 → «А1».</summary>
        public static string Letter(int index)
        {
            if (index < 0) throw new ArgumentOutOfRangeException("index");
            int round = index / Alphabet.Length;
            return Alphabet[index % Alphabet.Length] + (round > 0 ? round.ToString() : "");
        }

        /// <summary>Новые имена для видов current (в порядке переименования): буквы по порядку,
        /// пропуская занятые reserved (имена других видов, которые остаются как есть).</summary>
        public static List<string> Plan(IList<string> current, ICollection<string> reserved)
        {
            HashSet<string> busy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (reserved != null) foreach (string r in reserved) if (r != null) busy.Add(r.Trim());
            List<string> res = new List<string>();
            int i = 0;
            for (int k = 0; k < current.Count; k++)
            {
                string l;
                do l = Letter(i++); while (busy.Contains(l));
                res.Add(l);
            }
            return res;
        }

        /// <summary>Метка вида показывает имя вида (идентификатор): в тексте есть поле &lt;DrawingViewName…&gt;.</summary>
        public static bool LabelHasViewName(string formattedText)
        {
            return formattedText != null && formattedText.IndexOf("<DrawingViewName", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
