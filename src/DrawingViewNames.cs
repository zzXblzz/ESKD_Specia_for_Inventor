using System;
using System.Collections.Generic;
using System.Text;
using Inventor;

namespace GroupSpecB
{
    /// <summary>Команда «Переименовать виды на чертеже»: виды, у которых метка показана и в её тексте есть
    /// идентификатор вида (&lt;DrawingViewName&gt;), получают буквы А, Б, В… (см. ViewLetters) по порядку листов,
    /// на листе — в порядке создания видов. Линии разрезов и границы выносных элементов Inventor
    /// обновляет сам — они показывают имя вида. Всё в одной транзакции: отменяется одним Ctrl+Z.</summary>
    public static class DrawingViewNames
    {
        class Target { public DrawingView View; public string Sheet; public string Old; }

        public static string Rename(Application app, DrawingDocument dwg)
        {
            List<Target> targets = new List<Target>();
            List<DrawingView> others = new List<DrawingView>();
            foreach (Sheet sh in dwg.Sheets)
            {
                if (SpecSession.IsSpecSheet(sh)) continue;
                foreach (DrawingView v in sh.DrawingViews)
                {
                    if (IsTarget(v)) targets.Add(new Target { View = v, Sheet = sh.Name, Old = v.Name });
                    else others.Add(v);
                }
            }
            if (targets.Count == 0)
                return "На чертеже нет видов с показанной меткой, в которой есть идентификатор вида.";

            // Имена разрезов, сечений, выносных элементов и дополнительных видов видны на чертеже (линия разреза,
            // граница выносного элемента, стрелка) даже без метки — эти буквы заняты. Имена остальных видов
            // без идентификатора в метке не видны — при совпадении такой вид получает нейтральное имя «ВидN».
            List<string> reserved = new List<string>();
            List<DrawingView> hidden = new List<DrawingView>();
            foreach (DrawingView v in others)
            {
                if (NameVisibleOnParent(v)) reserved.Add(v.Name);
                else hidden.Add(v);
            }
            List<string> names = ViewLetters.Plan(targets.ConvertAll(t => t.Old), reserved);

            HashSet<string> all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Target t in targets) all.Add(t.Old);
            foreach (DrawingView v in others) all.Add(v.Name);
            foreach (string n in names) all.Add(n);
            HashSet<string> wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

            StringBuilder report = new StringBuilder();
            List<string> errors = new List<string>();
            int changed = 0;
            Transaction tr = app.TransactionManager.StartTransaction((_Document)dwg, "Переименовать виды");
            try
            {
                int n = 0;
                foreach (DrawingView v in hidden)
                {
                    if (!wanted.Contains(v.Name)) continue;
                    string old = v.Name, neu;
                    do neu = "Вид" + (++n); while (all.Contains(neu));
                    all.Add(neu);
                    try { v.Name = neu; report.AppendLine("  «" + old + "» → «" + neu + "» (метка без идентификатора)"); }
                    catch (Exception ex) { errors.Add("«" + old + "»: " + ex.Message); }
                }
                // через временные имена: «Б»→«А» и «А»→«Б» не должны столкнуться
                for (int i = 0; i < targets.Count; i++)
                {
                    if (string.Equals(targets[i].Old, names[i], StringComparison.Ordinal)) continue;
                    try { targets[i].View.Name = "~" + Guid.NewGuid().ToString("N").Substring(0, 8); }
                    catch (Exception ex) { errors.Add(targets[i].Sheet + ", «" + targets[i].Old + "»: " + ex.Message); }
                }
                for (int i = 0; i < targets.Count; i++)
                {
                    Target t = targets[i];
                    if (string.Equals(t.Old, names[i], StringComparison.Ordinal)) continue;
                    try
                    {
                        t.View.Name = names[i];
                        changed++;
                        report.AppendLine("  " + t.Sheet + ": «" + t.Old + "» → «" + names[i] + "»");
                    }
                    catch (Exception ex)
                    {
                        errors.Add(t.Sheet + ", «" + t.Old + "» → «" + names[i] + "»: " + ex.Message);
                        try { t.View.Name = t.Old; } catch { }
                    }
                }
                tr.End();
            }
            catch
            {
                tr.Abort();
                throw;
            }

            StringBuilder msg = new StringBuilder();
            msg.AppendLine(changed == 0 && errors.Count == 0
                ? "Виды уже обозначены по порядку (" + targets.Count + "): " + string.Join(", ", names) + "."
                : "Переименовано видов: " + changed + " из " + targets.Count + ".");
            if (report.Length > 0) msg.Append(report);
            if (errors.Count > 0)
            {
                msg.AppendLine("Ошибки:");
                foreach (string e in errors) { msg.AppendLine("  " + e); Log.Write("Переименование видов: " + e); }
            }
            return msg.ToString().TrimEnd();
        }

        static bool IsTarget(DrawingView v)
        {
            try
            {
                if (!v.ShowLabel) return false;
                return ViewLetters.LabelHasViewName(v.Label.FormattedText);
            }
            catch { return false; }
        }

        static bool NameVisibleOnParent(DrawingView v)
        {
            try
            {
                switch (v.ViewType)
                {
                    case DrawingViewTypeEnum.kSectionDrawingViewType:
                    case DrawingViewTypeEnum.kDetailDrawingViewType:
                    case DrawingViewTypeEnum.kAuxiliaryDrawingViewType:
                        return true;
                    default:
                        return false;
                }
            }
            catch { return true; }
        }
    }
}
