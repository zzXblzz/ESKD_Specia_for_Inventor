using System;
using System.Collections.Generic;
using System.Text;
using GroupSpecB;

// Проверки логики спецификации без Inventor: сведение BOM, разделы, позиции, исполнения, вёрстка.
// Собираются из Model.cs, SpecLogic.cs, Layout.cs, Log.cs (без Inventor API) — build.ps1 -Test.
// Код возврата: 0 — все проверки прошли, 1 — есть ошибки.
static class UnitTests
{
    static int failed, passed;

    static void Check(bool ok, string what)
    {
        if (ok) passed++;
        else { failed++; Console.WriteLine("ОШИБКА: " + what); }
    }

    static void Eq(object expected, object actual, string what)
    {
        Check(Equals(expected, actual), what + ": ожидалось «" + expected + "», получено «" + actual + "»");
    }

    static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Run("Разбор номера исполнения", SplitExecution);
        Run("Количество", FormatQty);
        Run("Слияние строк и единицы измерения", MergeUnits);
        Run("Подписи граф исполнений", ExecutionLabels);
        Run("Исполнения с буквенным индексом «-К.01» и порядок граф", LetterExecutions);
        Run("Позиции и резерв между разделами", Positions);
        Run("Варианты одной детали по возрастанию обозначения", VariantOrder);
        Run("Сокращение «-02» только для обозначений ЕСКД", Abbreviation);
        Run("Запись длиннее листа", LongRecord);
        Run("Больше 10 исполнений", Decades);
        Run("Перенос по замеру текста", WrapMeasured);
        Run("Свойства материала в чертеже", Material);
        Run("Материал дробью в наименовании", MaterialInName);
        Run("Масса и масштаб в чертеже", MassScale);
        Run("Тип спецификации по числу 3D-моделей", SpecTypeAuto);
        Run("Спецификация по ГОСТ 2.106", Gost2106);
        Run("Групповая по форме 5 ГОСТ 2.113", Form5);
        Run("Свободные строки между разделами", Gaps);
        Run("Повторное чтение BOM, сохранение и загрузка из BOM", Reload);
        Run("Ссылки «поз.» в текстах чертежа", PosRefs);
        Run("Буквенные обозначения видов", ViewLetterNames);
        Console.WriteLine("Пройдено: " + passed + ", ошибок: " + failed);
        return failed == 0 ? 0 : 1;
    }

    static void Run(string name, Action test)
    {
        try { test(); }
        catch (Exception ex) { failed++; Console.WriteLine("ОШИБКА: " + name + ": " + ex); }
    }

    // ------------------------------------------------------------------ помощники

    static Execution Exec(string designation)
    {
        return new Execution { Key = designation, Designation = designation, Kind = "File", Path = designation };
    }

    static BomItem Item(string key, string designation, string name, string section, string qty, string unit = "")
    {
        return new BomItem { Key = key, Designation = designation, Name = name, Section = section, Qty = qty, Unit = unit,
                             Format = "", Note = "", ItemNumber = "" };
    }

    static SpecData Merge(params ExecutionBom[] boms)
    {
        SpecData data = new SpecData();
        data.Settings.AddAssemblyDrawing = false;
        SpecLogic.Merge(data, new List<ExecutionBom>(boms));
        return data;
    }

    static ExecutionBom Bom(Execution e, params BomItem[] items)
    {
        return new ExecutionBom { Execution = e, Items = new List<BomItem>(items) };
    }

    static List<SpecLine> DataLines(List<SpecPage> pages)
    {
        List<SpecLine> r = new List<SpecLine>();
        foreach (SpecPage p in pages) foreach (SpecLine l in p.Lines) if (l.Kind == LineKind.Data) r.Add(l);
        return r;
    }

    // ------------------------------------------------------------------ проверки

    static void SplitExecution()
    {
        string b, n;
        Check(SpecLogic.SplitExecution("АБВГ.123456.789-02", out b, out n), "АБВГ.123456.789-02 — исполнение");
        Eq("АБВГ.123456.789", b, "базовое обозначение");
        Eq("02", n, "номер исполнения");
        Check(!SpecLogic.SplitExecution("АБВГ.123456.789", out b, out n), "без номера — основное исполнение");
        Eq("АБВГ.123456.789", SpecLogic.StripDocCode("АБВГ.123456.789СБ"), "код документа СБ отбрасывается");
        Check(!SpecLogic.SplitExecution("ГОСТ 7798-70", out b, out n), "«ГОСТ 7798-70» — не исполнение");
        Check(!SpecLogic.SplitExecution("Болт М8х20 ГОСТ 7798-70", out b, out n), "наименование с ГОСТ — не исполнение");
        Check(!SpecLogic.SplitExecution("DIN 6921-8", out b, out n), "«DIN 6921-8» — не исполнение");
        Eq("АБВГ.123456.789", SpecLogic.WithoutExecution("АБВГ.123456.789-01"), "обозначение фабрики без «-01»");
        Eq("АБВГ.123456.789", SpecLogic.WithoutExecution("АБВГ.123456.789"), "основное исполнение не меняется");
        Eq("DIN 6921-8", SpecLogic.WithoutExecution("DIN 6921-8"), "«DIN 6921-8» не меняется");
        Check(SpecLogic.SplitExecution("100.32.07.00.00-К.01", out b, out n), "100.32.07.00.00-К.01 — исполнение");
        Eq("100.32.07.00.00", b, "базовое обозначение -К.01");
        Eq("К.01", n, "номер исполнения К.01");
        Check(SpecLogic.SplitExecution("100.32.07.00.00-К", out b, out n), "100.32.07.00.00-К — исполнение");
        Eq("К", n, "номер исполнения К");
        Eq("100.32.07.00.00", SpecLogic.WithoutExecution("100.32.07.00.00-К.02СБ"), "обозначение без «-К.02» и кода СБ");
        Check(!SpecLogic.SplitExecution("Шайба 8 ГОСТ 11371-А", out b, out n), "наименование с пробелами — не исполнение");
    }

    static void LetterExecutions()
    {
        string bs = "100.32.07.00.00";
        string[] des = { bs + "-К.02", bs + "-02", bs + "-К", bs, bs + "-К.01", bs + "-01" };
        List<ExecutionBom> boms = new List<ExecutionBom>();
        foreach (string d in des) boms.Add(Bom(Exec(d), Item("x", "100.32.07.00.01", "Деталь", Sections.Parts, "1"),
                                                         Item(d == bs ? "m" : "k", d == bs ? "100.32.07.00.02" : "100.32.07.00.02-К", "Планка", Sections.Parts, "1")));
        SpecData data = Merge(boms.ToArray());
        List<string> labels = new List<string>();
        foreach (Execution e in data.Executions) labels.Add(e.Label);
        Eq("–,01,02,К,К.01,К.02", string.Join(",", labels), "графы: цифровые, затем с буквенным индексом");
        Eq(bs, SpecLogic.BaseDesignation(data), "базовое обозначение");
        Eq(bs, SpecLogic.SpecifiedDesignation(data), "обозначение групповой спецификации");
        // варианты одной детали «…00.02» и «…00.02-К» — подряд
        List<SpecRow> parts = data.Rows.FindAll(r => r.Section == Sections.Parts);
        Eq("100.32.07.00.02-К", parts[parts.Count - 1].Designation, "вариант «-К» после основного");

        // порядок граф задан вручную и сохраняется при повторном чтении BOM и в XML
        Execution k = data.Executions.Find(e => e.Label == "К");
        Check(SpecLogic.MoveExecution(data, k, -1), "перемещение выше");
        Check(SpecLogic.MoveExecution(data, k, -1), "перемещение выше ещё раз");
        Check(!SpecLogic.MoveExecution(data, data.Executions[0], -1), "первое выше не перемещается");
        data = SpecData.FromXml(data.ToXml());
        Check(data.ManualExecOrder, "признак порядка сохранён в XML");
        List<ExecutionBom> again = new List<ExecutionBom>();
        foreach (string d in des) again.Add(Bom(Exec(d), Item("x", "100.32.07.00.01", "Деталь", Sections.Parts, "1")));
        again.Add(Bom(Exec(bs + "-03"), Item("x", "100.32.07.00.01", "Деталь", Sections.Parts, "1")));
        SpecLogic.Merge(data, again);
        labels.Clear();
        foreach (Execution e in data.Executions) labels.Add(e.Label);
        Eq("–,К,01,02,К.01,К.02,03", string.Join(",", labels), "порядок пользователя, новое исполнение — в конце");
        SpecLogic.SortExecutions(data);
        labels.Clear();
        foreach (Execution e in data.Executions) labels.Add(e.Label);
        Eq("–,01,02,03,К,К.01,К.02", string.Join(",", labels), "«По обозначению»");
        Check(!data.ManualExecOrder, "порядок снова по обозначению");

        // основное исполнение — первая графа: строки, которых в нём нет, идут после
        Execution k1 = data.Executions.Find(e => e.Label == "К.01");
        while (data.Executions[0] != k1) SpecLogic.MoveExecution(data, k1, -1);
        Eq("К.01", data.Executions[0].Label, "«К.01» — первая графа");
    }

    static void PosRefs()
    {
        Dictionary<string, string> map = new Dictionary<string, string> { { "12", "14" }, { "14", "16" }, { "3", "5" }, { "5", "7" }, { "2", "9" } };
        Func<string, string> R = s => PosRefText.Replace(s, map, null);
        Eq("Болты поз.14 затянуть", R("Болты поз.12 затянуть"), "одна позиция");
        Eq("поз.14,16", R("поз.12,14"), "без цепочки 12→14→16");
        Eq("Поз. 14, 16 и 5", R("Поз. 12, 14 и 3"), "пробелы, «и», заглавная");
        Eq("поз.5-7", R("поз.3-5"), "диапазон");
        Eq("позиции 14", R("позиции 12"), "«позиции»");
        Eq("поз.14, 2 шт.", R("поз.12, 2 шт."), "количество после позиции не меняется");
        Eq("поз.12а, M12, 12 мм", R("поз.12а, M12, 12 мм"), "«12а» и числа без «поз.» не меняются");
        Eq("спозиция 12", R("спозиция 12"), "«поз» внутри слова");
        Eq("поз.7 (поз.33)", R("поз.5 (поз.33)"), "номер без замены остаётся");
        Eq("<StyleOverride Bold='True'>поз.</StyleOverride>14,<Br/>16", R("<StyleOverride Bold='True'>поз.</StyleOverride>12,<Br/>14"),
           "теги форматирования между «поз.» и номерами");
        Eq("поз.&#160;14", R("поз.&#160;12"), "неразрывный пробел");
        string same = "Размеры для справок";
        Check(ReferenceEquals(same, R(same)), "без ссылок — тот же текст");
        List<string> used = new List<string>();
        PosRefText.Replace("поз.12, 33 и 3", map, used);
        Eq("12,3", string.Join(",", used), "заменённые номера");
    }

    static void ViewLetterNames()
    {
        Eq(24, ViewLetters.Alphabet.Length, "24 буквы");
        foreach (char c in "ЁЗЙОХЧЪЫЬ") Check(ViewLetters.Alphabet.IndexOf(c) < 0, "нет буквы " + c);
        Eq("А", ViewLetters.Letter(0), "первая");
        Eq("И", ViewLetters.Letter(7), "после Ж — И (без З)");
        Eq("П", ViewLetters.Letter(12), "после Н — П (без О)");
        Eq("Я", ViewLetters.Letter(23), "последняя");
        Eq("А1", ViewLetters.Letter(24), "с индексом");
        Eq("Б2", ViewLetters.Letter(49), "второй индекс");
        Eq("А,Б,В", string.Join(",", ViewLetters.Plan(new[] { "В", "Д", "Вид7" }, null)), "по порядку без пропусков");
        Eq("А,В,Г", string.Join(",", ViewLetters.Plan(new[] { "Б", "А", "В" }, new[] { "б" })), "занятая буква пропускается");
        Check(ViewLetters.LabelHasViewName("<DrawingViewName/> (<DrawingViewScale/>)"), "идентификатор в метке");
        Check(ViewLetters.LabelHasViewName("Вид <drawingviewname />"), "регистр тега");
        Check(!ViewLetters.LabelHasViewName("Вид сверху"), "без идентификатора");
        Check(!ViewLetters.LabelHasViewName(null), "пустая метка");
    }

    static void Reload()
    {
        Execution e = Exec("АБВГ.100000.001");
        SpecData data = Merge(Bom(e,
            Item("a.ipt", "АБВГ.200000.001", "Деталь А", Sections.Parts, "1"),
            Item("b.ipt", "АБВГ.200000.002", "Деталь Б", Sections.Parts, "2"),
            Item("c.ipt", "АБВГ.200000.003", "Деталь В", Sections.Parts, "1")));
        SpecRow a = data.Rows.Find(r => r.Key == "a.ipt"), b = data.Rows.Find(r => r.Key == "b.ipt"), c = data.Rows.Find(r => r.Key == "c.ipt");
        Eq("1", a.Pos, "новая спецификация нумеруется");
        Eq("3", c.Pos, "новая спецификация нумеруется: В");

        // при открытии редактора (повторное чтение BOM) позиции не перенумеровываются
        a.Pos = "7";
        SpecLogic.Merge(data, new List<ExecutionBom> { Bom(e,
            Item("new.ipt", "АБВГ.200000.000", "Деталь Н", Sections.Parts, "1"),
            Item("a.ipt", "АБВГ.200000.001", "Деталь А", Sections.Parts, "1"),
            Item("b.ipt", "АБВГ.200000.002", "Деталь Б", Sections.Parts, "2"),
            Item("c.ipt", "АБВГ.200000.003", "Деталь В", Sections.Parts, "1")) });
        Eq("7", a.Pos, "позиция при повторном чтении сохраняется");
        SpecRow n = data.Rows.Find(r => r.Key == "new.ipt");
        Eq("", n.Pos, "новая строка — без позиции до «Перенумеровать»");
        Eq(data.Rows.Count - 1, data.Rows.IndexOf(n), "новая строка — в конце раздела");

        // «Сохранить изменения»: обозначение Б записано в модель как у А — строки сливаются, количество суммируется
        SpecLogic.Merge(data, new List<ExecutionBom> { Bom(e,
            Item("new.ipt", "АБВГ.200000.000", "Деталь Н", Sections.Parts, "1"),
            Item("a.ipt", "АБВГ.200000.001", "Деталь А", Sections.Parts, "1"),
            Item("b.ipt", "АБВГ.200000.001", "Деталь А", Sections.Parts, "2"),
            Item("c.ipt", "АБВГ.200000.003", "Деталь В", Sections.Parts, "1")) });
        Check(!data.Rows.Contains(b), "строка Б слита со строкой А");
        Eq("3", a.GetQty(e.Key), "количество слитой строки пересчитано");
        Eq(1, a.MergedKeys.Count, "файл Б — в MergedKeys строки А");

        // «Загрузить из BOM»: правки отменяются, порядок и позиции — заново
        c.Name = "Исправлено"; c.MarkEdited("Name"); c.Hidden = true;
        data.Rows.Add(new SpecRow { Source = RowSource.Manual, Section = Sections.Documentation, Designation = "АБВГ.100000.001 ПЗ" });
        SpecLogic.DiscardEdits(data);
        SpecLogic.Merge(data, new List<ExecutionBom> { Bom(e,
            Item("new.ipt", "АБВГ.200000.000", "Деталь Н", Sections.Parts, "1"),
            Item("a.ipt", "АБВГ.200000.001", "Деталь А", Sections.Parts, "1"),
            Item("c.ipt", "АБВГ.200000.003", "Деталь В", Sections.Parts, "1")) });
        SpecRow c2 = data.Rows.Find(r => r.Key == "c.ipt");
        Eq("Деталь В", c2.Name, "ручная правка отменена");
        Check(!c2.Hidden, "флажок «В СП» возвращён");
        Eq("1", data.Rows.Find(r => r.Key == "new.ipt").Pos, "позиции заново по ГОСТ");
        Check(data.Rows.Exists(r => r.Designation == "АБВГ.100000.001 ПЗ"), "строка, добавленная вручную, осталась");
    }

    static void FormatQty()
    {
        Eq("666,667", SpecLogic.FormatQty(666.6666), "округление до 3 знаков");
        Eq("0,5", SpecLogic.FormatQty(0.5), "нули в конце не пишутся");
        Eq("2", SpecLogic.FormatQty(2), "целое");
    }

    static void MergeUnits()
    {
        Execution e = Exec("АБВГ.100000.001");
        SpecData data = Merge(Bom(e,
            Item("a.ipt", "АБВГ.200000.001", "Панель", Sections.Parts, "1"),
            Item("a_copy.ipt", "АБВГ.200000.001", "Панель", Sections.Parts, "2"),
            Item("m1", "", "Лист Б-ПН-2 ГОСТ 19903-2015", Sections.Materials, "0,25", "кг"),
            Item("m2", "", "Лист Б-ПН-2 ГОСТ 19903-2015", Sections.Materials, "120", "мм")));
        SpecRow panel = data.Rows.Find(r => r.Designation == "АБВГ.200000.001");
        Eq("3", panel.GetQty(e.Key), "копии одной детали сливаются, количества складываются");
        Eq(1, panel.MergedKeys.Count, "второй файл записан в MergedKeys");
        Eq(2, data.Rows.FindAll(r => r.Section == Sections.Materials).Count, "материал в кг и в мм — две строки");
    }

    static void ExecutionLabels()
    {
        Execution main = Exec("АБВГ.100000.001"), e2 = Exec("АБВГ.100000.001-02"), e1 = Exec("АБВГ.100000.001-01");
        SpecData data = Merge(Bom(e2, Item("x", "АБВГ.1.1", "Деталь", Sections.Parts, "1")),
                              Bom(main, Item("x", "АБВГ.1.1", "Деталь", Sections.Parts, "1")),
                              Bom(e1, Item("x", "АБВГ.1.1", "Деталь", Sections.Parts, "1")));
        Eq("АБВГ.100000.001", data.Executions[0].Designation, "основное исполнение — первая графа");
        Eq("–", data.Executions[0].Label, "подпись основного исполнения");
        Eq("01", data.Executions[1].Label, "подпись -01");
        Eq("02", data.Executions[2].Label, "подпись -02");
        Eq("АБВГ.100000.001", SpecLogic.BaseDesignation(data), "базовое обозначение");
    }

    static void Positions()
    {
        Execution e = Exec("АБВГ.100000.001");
        SpecData data = Merge(Bom(e,
            Item("p1", "АБВГ.200000.001", "Деталь А", Sections.Parts, "1"),
            Item("p2", "АБВГ.200000.002", "Деталь Б", Sections.Parts, "1"),
            Item("s1", "", "Болт М8х20 ГОСТ 7798-70", Sections.Standard, "4")));
        Eq("1", data.Rows.Find(r => r.Key == "p1").Pos, "первая деталь");
        Eq("2", data.Rows.Find(r => r.Key == "p2").Pos, "вторая деталь");
        Eq("5", data.Rows.Find(r => r.Key == "s1").Pos, "следующий раздел — после резерва в 2 номера");
        Eq(0, SpecLogic.DuplicatePositions(data).Count, "повторов позиций нет");
    }

    static void VariantOrder()
    {
        // в основном исполнении — «…02.01-01», в -01 — «…02.01»: варианты всё равно по возрастанию обозначения
        Execution main = Exec("АБВГ.100000.001"), e1 = Exec("АБВГ.100000.001-01");
        SpecData data = Merge(
            Bom(main, Item("k1", "АБВГ.300000.001-01", "Крышка", Sections.Parts, "1"),
                      Item("z", "АБВГ.300000.002", "Заглушка", Sections.Parts, "2")),
            Bom(e1, Item("k0", "АБВГ.300000.001", "Крышка", Sections.Parts, "1"),
                    Item("z", "АБВГ.300000.002", "Заглушка", Sections.Parts, "2"),
                    Item("o", "АБВГ.300000.000", "Только в -01", Sections.Parts, "1")));
        Eq("1", data.Rows.Find(r => r.Key == "k0").Pos, "«…001» перед «…001-01»");
        Eq("2", data.Rows.Find(r => r.Key == "k1").Pos, "«…001-01» после «…001»");
        Eq("3", data.Rows.Find(r => r.Key == "z").Pos, "следующая деталь основного исполнения");
        Eq("4", data.Rows.Find(r => r.Key == "o").Pos, "деталь не из основного исполнения — в конце");
        Eq("1", data.Rows.Find(r => r.Key == "k1").GetQty(main.Key), "количество -01 — в основном исполнении");
        Eq("", data.Rows.Find(r => r.Key == "k0").GetQty(main.Key), "у «…001» основного исполнения нет");
    }

    static void Abbreviation()
    {
        Execution e = Exec("АБВГ.100000.001");
        SpecData data = Merge(Bom(e,
            Item("d1", "АБВГ.300000.001", "Скоба", Sections.Parts, "1"),
            Item("d2", "АБВГ.300000.001-01", "Скоба", Sections.Parts, "1"),
            Item("d3", "ГОСТ 1050-88", "Пруток", Sections.Parts, "1"),
            Item("d4", "ГОСТ 1050-89", "Пруток", Sections.Parts, "1")));
        data.SpecType = SpecTypes.Gost2113;   // одна модель — по умолчанию ГОСТ 2.106, где «-01» не сокращается
        List<SpecLine> lines = DataLines(Layout.Build(data));
        SpecLine l2 = lines.Find(l => l.FirstOfRow && l.Row.Key == "d2");
        Eq("-01", l2.Designation, "исполнение той же детали подряд — «-01»");
        Eq("АБВГ.300000.001", l2.AbbrevPrefix, "смещение — на ширину базового обозначения");
        SpecLine l4 = lines.Find(l => l.FirstOfRow && l.Row.Key == "d4");
        Eq("ГОСТ 1050-89", l4.Designation, "обозначение со стандартом не сокращается");
    }

    static void LongRecord()
    {
        Execution e = Exec("АБВГ.100000.001");
        StringBuilder name = new StringBuilder();
        for (int i = 1; i <= 25; i++) name.Append(i == 1 ? "" : "$").Append("строка " + i);
        SpecData data = Merge(Bom(e, Item("long", "АБВГ.400000.001", name.ToString(), Sections.Parts, "1")));
        data.SpecType = SpecTypes.Gost2113;   // 16 строк на первом листе формы 1б
        List<string> warnings = new List<string>();
        List<SpecPage> pages = Layout.Build(data, warnings);
        Check(pages.Count >= 2, "запись длиннее листа продолжается на следующем листе");
        Eq(25, DataLines(pages).Count, "ни одна строка записи не потеряна");
        foreach (SpecPage p in pages) Check(p.Lines.Count <= Layout.Capacity(p, data.Settings), "лист " + p.Number + " не переполнен");
        Eq(1, warnings.Count, "предупреждение о разрыве записи");
    }

    static void Decades()
    {
        List<ExecutionBom> boms = new List<ExecutionBom>();
        for (int i = 0; i <= 11; i++)
        {
            Execution e = Exec("АБВГ.100000.001" + (i == 0 ? "" : "-" + i.ToString("00")));
            boms.Add(Bom(e, Item("p", "АБВГ.200000.001", "Деталь", Sections.Parts, "1")));
        }
        SpecData data = Merge(boms.ToArray());
        data.Rows.Add(new SpecRow { Source = RowSource.Manual, Section = Sections.Other, Name = "Запись без количества" });
        List<SpecPage> pages = Layout.Build(data);
        Check(pages.Exists(p => p.Decade == 1), "второй десяток исполнений — на отдельных листах");
        Check(DataLines(pages).Exists(l => l.Row != null && l.Row.Name == "Запись без количества"),
              "строка без количества не пропадает при больше чем 10 исполнениях");
    }

    static void WrapMeasured()
    {
        SpecSettings s = new SpecSettings();
        Func<string, double> measure = t => t.Length;   // 1 мм на символ
        List<string> lines = Layout.Wrap("aaaa bbbb cccc", 12, s, measure);   // доступно 10 мм
        Eq(2, lines.Count, "две строки");
        Eq("aaaa bbbb", lines[0], "первая строка");
        Eq("cccc", lines[1], "вторая строка");
        lines = Layout.Wrap("abcdefghijklmn", 7, s, measure);   // доступно 5 мм — слово режется
        Eq("abcde", lines[0], "длинное слово режется по ширине");
    }

    static void Material()
    {
        Dictionary<string, string> v = MaterialLogic.Values("Круг 20-h11\\Сталь 45-2-Т\\ГОСТ 1050-2013");
        Eq("Круг 20-h11", v[MaterialLogic.Rolling], "сортамент");
        Eq("Сталь 45-2-Т", v[MaterialLogic.UpLine], "над чертой");
        Eq("ГОСТ 1050-2013", v[MaterialLogic.DownLine], "под чертой");
        Eq(new string('_', 15), v[MaterialLogic.Line], "черта — длина большей строки + 1");
        Eq("", v[MaterialLogic.Single], "составной материал — SingleMaterial пуст");

        v = MaterialLogic.Values("Лист 2|Ст3|ГОСТ 16523-97");
        Eq("Ст3", v[MaterialLogic.UpLine], "разделитель «|»");
        Eq(new string('_', 14), v[MaterialLogic.Line], "черта по нижней строке");

        v = MaterialLogic.Values("Сталь 12Х18Н10Т");
        Eq("Сталь 12Х18Н10Т", v[MaterialLogic.Single], "простой материал — в SingleMaterial");
        Eq("", v[MaterialLogic.Rolling] + v[MaterialLogic.UpLine] + v[MaterialLogic.DownLine] + v[MaterialLogic.Line], "дробь пуста");
        Eq("A\\B", MaterialLogic.Values("A\\B")[MaterialLogic.Single], "две части — не дробь");

        v = MaterialLogic.Values(null);
        Eq(5, v.Count, "без детали — все пять свойств");
        Check(new List<string>(v.Values).TrueForAll(s => s == ""), "без детали — все пусты");

        Check(MaterialLogic.IsManual(" - "), "«-» — задано вручную");
        Check(MaterialLogic.IsManual("См. чертёж"), "«см. …» — задано вручную");
        Check(!MaterialLogic.IsManual("Сталь 45"), "материал — не вручную");
        Check(!MaterialLogic.IsManual(""), "пусто — не вручную");
    }

    static void MassScale()
    {
        Eq("0,236", MassScaleLogic.FormatMass(0.2357), "до 1 кг — 3 знака");
        Eq("0,5", MassScaleLogic.FormatMass(0.5), "0,5 кг без добавки Specia");
        Eq("0,001", MassScaleLogic.FormatMass(0.0002), "лёгкая деталь — не 0");
        Eq("0", MassScaleLogic.FormatMass(0), "нулевая масса");
        Eq("1,25", MassScaleLogic.FormatMass(1.2512), "до 10 кг — 2 знака");
        Eq("12,3", MassScaleLogic.FormatMass(12.34), "до 100 кг — 1 знак");
        Eq("1235", MassScaleLogic.FormatMass(1234.6), "до 10 т — целые кг");
        Eq("12,3т", MassScaleLogic.FormatMass(12345), "до 100 т — тонны");
        Eq("123т", MassScaleLogic.FormatMass(123456), "от 100 т — целые тонны");
        Check(NoteLogic.IsNoDrawing("БЧ") && NoteLogic.IsNoDrawing(" бч ") && NoteLogic.IsNoDrawing("Б.Ч."), "формат БЧ");
        Check(!NoteLogic.IsNoDrawing("А4") && !NoteLogic.IsNoDrawing("") && !NoteLogic.IsNoDrawing(null), "А4 и пустой — не БЧ");
        Check(NoteLogic.UsesMass("=<Mass&> кг") && !NoteLogic.UsesMass("Покупное") && !NoteLogic.UsesMass(null), "формула с массой");
        Eq("1,25 кг", NoteLogic.MassNote("1,25"), "примечание с массой");
        Eq("1:1", MassScaleLogic.FormatScale(1), "1:1");
        Eq("2:1", MassScaleLogic.FormatScale(2), "увеличение");
        Eq("2,5:1", MassScaleLogic.FormatScale(2.5), "увеличение 2,5");
        Eq("1:2", MassScaleLogic.FormatScale(0.5), "уменьшение");
        Eq("1:2,5", MassScaleLogic.FormatScale(0.4), "уменьшение 1:2,5");
        Eq("1:3", MassScaleLogic.FormatScale(1.0 / 3), "1:3 без ошибки округления");
        Eq("1:5", MassScaleLogic.FormatScale(0.2), "1:5");
    }

    static void MaterialInName()
    {
        SpecSettings s = new SpecSettings();
        string mat = "Лист\\Б-ПН-1 ГОСТ 19904-90\\ОК360В - III ГОСТ 16523-97";
        List<SpecLine> n = Layout.NameLines("Панель " + mat, mat, s);
        Eq(3, n.Count, "наименование, числитель, знаменатель");
        Eq("Панель", n[0].Name, "текст до материала — отдельной строкой");
        Check(n[0].Frac == null, "первая строка — не дробь");
        Check(n[1].FracUp && n[1].Frac.Rolling == "Лист", "числитель с сортаментом");
        Eq("Б-ПН-1 ГОСТ 19904-90", n[1].Name, "числитель");
        Check(!n[2].FracUp && n[2].Frac == n[1].Frac, "знаменатель той же дроби");
        Eq("ОК360В - III ГОСТ 16523-97", n[2].Name, "знаменатель");

        string prefix, suffix;
        MaterialFraction f = MaterialLogic.Fraction("Круг 20-h11|Сталь 45|ГОСТ 1050-2013 L=120", null, out prefix, out suffix);
        Eq("Круг 20-h11", f.Rolling, "без материала модели — сортамент вся первая часть");
        f = MaterialLogic.Fraction("Ось Круг 20-h11\\Сталь 45\\ГОСТ 1050-2013 L=120", "Круг 20-h11\\Сталь 45\\ГОСТ 1050-2013", out prefix, out suffix);
        Eq("Ось|Круг 20-h11|L=120", prefix + "|" + f.Rolling + "|" + suffix, "текст до и после материала модели");
        Check(MaterialLogic.Fraction("Панель", mat, out prefix, out suffix) == null, "без материала — не дробь");
        Check(MaterialLogic.Fraction("A\\B", null, out prefix, out suffix) == null, "две части — не дробь");

        n = Layout.NameLines("Панель$" + mat, "", s);
        Eq("Панель|Б-ПН-1 ГОСТ 19904-90|ОК360В - III ГОСТ 16523-97", n[0].Name + "|" + n[1].Name + "|" + n[2].Name, "с переносами «$»");

        // строка записи: позиция в первой строке, дробь — во второй и третьей
        SpecData data = Merge(Bom(Exec("A"), new BomItem { Key = "p", Designation = "АБВГ.547176.283", Name = "Панель " + mat,
            Section = Sections.Parts, Qty = "1", Unit = "", Format = "", Note = "", ItemNumber = "", Material = mat }));
        List<SpecLine> lines = DataLines(Layout.Build(data));
        int at = lines.FindIndex(l => l.Row != null && l.Row.Key == "p");
        Check(lines[at + 1].FracUp && lines[at + 2].Frac != null, "дробь в листе спецификации");

        // запись с дробью у конца листа переносится на следующий лист целиком (ГОСТ 2.106 и 2.113)
        foreach (string type in new[] { "2.106", "2.113" })
            for (int fill = 0; fill < 60; fill++)
            {
                List<BomItem> items = new List<BomItem>();
                for (int i = 0; i < fill; i++) items.Add(Item("f" + i, "АБВГ.000000." + (100 + i), "Деталь " + i, Sections.Parts, "1"));
                items.Add(new BomItem { Key = "p", Designation = "АБВГ.547176.999", Name = "Панель " + mat, Section = Sections.Parts,
                                        Qty = "1", Unit = "", Format = "", Note = "", ItemNumber = "", Material = mat });
                SpecData d = Merge(Bom(Exec("A"), items.ToArray()));
                d.SpecType = type;
                int pageOfRow = -1;
                bool whole = true;
                foreach (SpecPage p in Layout.Build(d))
                {
                    int cnt = p.Lines.FindAll(l => l.Row != null && l.Row.Key == "p").Count;
                    if (cnt == 0) continue;
                    whole &= pageOfRow < 0 && cnt == 3;
                    pageOfRow = p.Number;
                }
                if (!whole) { Check(false, type + ": запись с дробью разорвана при " + fill + " строках перед ней"); break; }
            }
    }

    static void SpecTypeAuto()
    {
        Execution main = Exec("АБВГ.100000.001"), e2 = Exec("АБВГ.100000.001-02");
        SpecData one = Merge(Bom(main, Item("x", "АБВГ.1.1", "Деталь", Sections.Parts, "1")));
        Eq(SpecTypes.Gost2106, one.EffectiveType(), "одна 3D-модель — ГОСТ 2.106");
        SpecData two = Merge(Bom(main, Item("x", "АБВГ.1.1", "Деталь", Sections.Parts, "1")),
                             Bom(e2, Item("x", "АБВГ.1.1", "Деталь", Sections.Parts, "2")));
        Eq(SpecTypes.Gost2113, two.EffectiveType(), "несколько 3D-моделей — ГОСТ 2.113");
        two.SpecType = SpecTypes.Gost2106;
        Eq(SpecTypes.Gost2106, two.EffectiveType(), "ручное переключение");

        Eq(SpecTypes.Auto, SpecData.FromXml(one.ToXml()).SpecType, "новая спецификация сохраняется с типом «по числу моделей»");
        string legacy = one.ToXml().Replace("<SpecType />", "");
        Check(!legacy.Contains("SpecType"), "данные без SpecType (сохранены до ГОСТ 2.106)");
        Eq(SpecTypes.Gost2113, SpecData.FromXml(legacy).SpecType, "старые данные — групповая спецификация");
    }

    static void Gost2106()
    {
        Execution main = Exec("АБВГ.100000.001-01"), e2 = Exec("АБВГ.100000.001-02");
        SpecData data = Merge(
            Bom(main, Item("d1", "АБВГ.300000.001", "Скоба", Sections.Parts, "2"),
                      Item("d2", "АБВГ.300000.001-01", "Скоба", Sections.Parts, "1")),
            Bom(e2, Item("d3", "АБВГ.300000.002", "Только в -02", Sections.Parts, "1")));
        data.SpecType = SpecTypes.Gost2106;
        data.Settings.AddAssemblyDrawing = true;
        SpecLogic.EnsureAssemblyDrawingRow(data);
        SpecLogic.Renumber(data);
        Eq("1", data.Rows.Find(r => r.Key == "d1").Pos, "позиции подряд: первая");
        Eq("2", data.Rows.Find(r => r.Key == "d2").Pos, "позиции подряд: вторая");
        Eq("", data.Rows.Find(r => r.Key == "d3").Pos, "строка только другого исполнения без позиции");
        SpecRow asm = data.Rows.Find(r => r.Key == SpecLogic.AsmDrawingKey);
        Eq("АБВГ.100000.001-01СБ", asm.Designation, "сборочный чертёж — полное обозначение изделия");

        List<SpecPage> pages = Layout.Build(data);
        Check(pages.TrueForAll(p => p.Gost2106), "листы ГОСТ 2.106");
        Eq(29, Layout.Capacity(pages[0], data.Settings), "строк на первом листе (форма 1)");
        Eq(1, pages[0].Execs.Count, "одна графа «Кол.»");
        List<SpecLine> lines = DataLines(pages);
        Check(!lines.Exists(l => l.Row != null && l.Row.Key == "d3"), "строка только другого исполнения не входит");
        SpecLine d1 = lines.Find(l => l.FirstOfRow && l.Row.Key == "d1");
        Eq("2", d1.Qty[0], "количество основного исполнения");
        SpecLine d2 = lines.Find(l => l.FirstOfRow && l.Row.Key == "d2");
        Eq("АБВГ.300000.001-01", d2.Designation, "обозначение не сокращается до «-01»");
        SpecLine doc = lines.Find(l => l.FirstOfRow && l.Row.Key == SpecLogic.AsmDrawingKey);
        Check(string.IsNullOrEmpty(doc.Qty[0]), "у документа графа «Кол.» пуста");

        SpecPage next = new SpecPage { Number = 2, Gost2106 = true };
        Eq(32, Layout.Capacity(next, data.Settings), "строк на последующих листах (форма 1а)");

        // над основной надписью листа чертежа — одна таблица без разбиения на листы
        for (int i = 0; i < 40; i++)
            data.Rows.Add(new SpecRow { Key = "m" + i, Section = Sections.Materials, Name = "Материал " + i, Qty = { new QtyEntry(main.Key, "1") } });
        Check(Layout.Build(data).Count > 1, "на листах «СП-N» — несколько листов");
        data.OnDrawingSheet = true;
        List<SpecPage> one = Layout.Build(data);
        Eq(1, one.Count, "на листе чертежа — одна таблица");
        Check(one[0].OnDrawing && one[0].Lines.Count > 40, "все строки в таблице над основной надписью");
        Check(!one[0].Lines.Exists(l => l.Name == Sections.Documentation || l.Row != null && l.Row.Section == Sections.Documentation),
              "на поле чертежа раздел «Документация» не выводится");
        Check(DataLines(Layout.Build(new SpecData { SpecType = SpecTypes.Gost2106, Rows = data.Rows, Executions = data.Executions }))
              .Exists(l => l.Row != null && l.Row.Section == Sections.Documentation), "на листах «СП-N» — выводится");
        Check(SpecData.FromXml(data.ToXml()).OnDrawingSheet, "выбор сохраняется в чертеже");
        data.SpecType = SpecTypes.Gost2113;
        Check(!data.OnDrawing && Layout.Build(data).Count > 1, "групповая — всегда на отдельных листах");
    }

    static void Form5()
    {
        Execution e0 = Exec("АБВГ.100000.001"), e1 = Exec("АБВГ.100000.001-01"), e2 = Exec("АБВГ.100000.001-02");
        SpecData data = Merge(
            Bom(e0, Item("d1", "АБВГ.300000.001", "Скоба", Sections.Parts, "2")),
            Bom(e1, Item("d1", "АБВГ.300000.001", "Скоба", Sections.Parts, "1"),
                    Item("d2", "АБВГ.300000.001-01", "Скоба", Sections.Parts, "1")),
            Bom(e2, Item("d3", "АБВГ.300000.002", "Только в -02", Sections.Parts, "4")));
        data.SpecType = SpecTypes.Gost2113Form5;
        Eq(SpecTypes.Gost2113Form5, data.EffectiveType(), "тип выбран вручную");
        Eq(SpecTypes.Gost2113Form5, SpecData.FromXml(data.ToXml()).SpecType, "тип сохраняется в чертеже");
        Check(data.IsForm5 && data.Portrait && !data.Is2106, "форма 5 — групповая на А4 книжном");
        data.OnDrawingSheet = true;
        Check(!data.OnDrawing, "форма 5 — только на отдельных листах");
        data.OnDrawingSheet = false;
        SpecLogic.Renumber(data);

        List<string> warn = new List<string>();
        List<SpecPage> pages = Layout.Build(data, warn);
        Eq(1, pages.Count, "один лист");
        Check(pages[0].Form5 && pages[0].Portrait && !pages[0].Gost2106, "лист формы 5");
        Eq(3, pages[0].Execs.Count, "три графы «Кол. на»");
        Eq(29, Layout.Capacity(pages[0], data.Settings), "строк на первом листе — как у формы 1");
        Eq(32, Layout.Capacity(new SpecPage { Number = 2, Form5 = true }, data.Settings), "строк на последующих листах");
        Eq(0, warn.Count, "до трёх исполнений — без предупреждений");
        List<SpecLine> lines = DataLines(pages);
        SpecLine d1 = lines.Find(l => l.FirstOfRow && l.Row.Key == "d1");
        Eq("2", d1.Qty[0], "кол. в исполнении «–»");
        Eq("1", d1.Qty[1], "кол. в исполнении «01»");
        Check(lines.Exists(l => l.FirstOfRow && l.Row.Key == "d3" && l.Qty[2] == "4"), "строка только исполнения -02 входит");
        SpecLine d2 = lines.Find(l => l.FirstOfRow && l.Row.Key == "d2");
        Eq("-01", d2.Designation, "сокращение «-01» как в групповой (п. 5.3)");

        // наименование переносится по ширине графы 43 мм, а не 63 мм
        string longName = "Кронштейн крепления верхний правый усиленный";
        Check(Layout.NameLines(longName, "", data.Settings, null, Layout.WNameForm5).Count >
              Layout.NameLines(longName, "", data.Settings).Count, "перенос наименования по графе 43 мм");

        // больше трёх исполнений — по три на лист и предупреждение
        Execution e3 = Exec("АБВГ.100000.001-03");
        data.Executions.Add(e3);
        data.Rows.Find(r => r.Key == "d1").Qty.Add(new QtyEntry(e3.Key, "5"));
        warn.Clear();
        pages = Layout.Build(data, warn);
        Eq(2, pages.Count, "четвёртое исполнение — на следующем листе");
        Eq(1, pages[1].Execs.Count, "на втором листе одна графа");
        Eq(1, warn.Count, "предупреждение о числе исполнений");
    }

    static string Kinds(SpecPage p)
    {
        StringBuilder sb = new StringBuilder();
        foreach (SpecLine l in p.Lines) sb.Append(l.Kind == LineKind.Blank ? "_" : l.Kind == LineKind.Header ? "H" : "d");
        return sb.ToString();
    }

    static void Gaps()
    {
        Execution e = Exec("АБВГ.100000.001");
        SpecData data = Merge(Bom(e,
            Item("p1", "АБВГ.200000.001", "Деталь А", Sections.Parts, "1"),
            Item("s1", "", "Болт М8х20 ГОСТ 7798-70", Sections.Standard, "4")));
        data.Settings.ReserveLines = 1;
        Eq("_H_d__H_d_", Kinds(Layout.Build(data)[0]), "по умолчанию: строка до и после заголовка, резерв из параметров");

        data.SetGapLines(Sections.Standard, GapKind.Before, 0);
        data.SetGapLines(Sections.Parts, GapKind.Reserve, 0);
        data.SetGapLines(Sections.Parts, GapKind.After, data.GapLines(Sections.Parts, GapKind.After) - 1);
        Eq("_HdH_d_", Kinds(Layout.Build(data)[0]), "свободные строки удалены в чертеже");
        Eq(1, data.Settings.ReserveLines, "параметр «Свободных строк после раздела» не меняется");

        data.Settings.ReserveLines = 2;
        Eq("_HdH_d__", Kinds(Layout.Build(data)[0]), "раздел без правок следует параметрам, с правками — нет");

        SpecData copy = SpecData.FromXml(data.ToXml());
        Eq(0, copy.GapLines(Sections.Parts, GapKind.After), "правки сохраняются в данных чертежа");
        Eq(1, copy.GapLines(Sections.Parts, GapKind.Before), "неизменённое — по умолчанию");

        data.ResetGaps(Sections.Parts);
        Eq("_H_d__H_d__", Kinds(Layout.Build(data)[0]), "возврат по умолчанию для раздела");
        data.ResetGaps(null);
        Eq("_H_d___H_d__", Kinds(Layout.Build(data)[0]), "возврат по умолчанию для всех разделов");
    }
}
