using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Xml;

[assembly: AssemblyTitle("Спецификация ГОСТ для Autodesk Inventor 2026")]
[assembly: AssemblyProduct("ESKD Specia SchlosserV")]
[assembly: AssemblyFileVersion("1.1.1.0")]
[assembly: AssemblyInformationalVersion("1.1.1")]

class Setup
{
    const string Name = "ESKD_Specia_SchlosserV";
    const string Caption = Name + " v1.1.1 — Inventor 2026";

    static Stream Resource(string name)
    {
        return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    }

    static void Publish(string source, string destination, string backup)
    {
        if (File.Exists(destination)) File.Replace(source, destination, backup);
        else File.Move(source, destination);
    }

    static void Install(string profile)
    {
        string dir = Path.Combine(profile, "Autodesk", "Inventor 2026", "Addins");
        Directory.CreateDirectory(dir);
        string dll = Path.Combine(dir, Name + ".dll");
        string manifest = Path.Combine(dir, Name + ".addin");
        string old = Path.Combine(dir, "GroupSpecB.addin");
        string suffix = "." + Guid.NewGuid().ToString("N").Substring(0, 12);
        string temp = dll + suffix, xml = manifest + suffix;
        bool legacy = File.Exists(old), updated = false, moved = false;
        try
        {
            using (Stream input = Resource("payload"))
            using (Stream output = File.Create(temp)) input.CopyTo(output);
            if (AssemblyName.GetAssemblyName(temp).Name != Name)
                throw new InvalidDataException("Проверьте установочный файл.");
            XmlDocument doc = new XmlDocument();
            using (Stream input = Resource("manifest")) doc.Load(input);
            doc.SelectSingleNode("/Addin/Assembly").InnerText = dll;
            doc.Save(xml);
            if (legacy)
            {
                File.Move(old, old + suffix + ".bak");
                moved = true;
            }
            Publish(temp, dll, dll + suffix + ".bak");
            updated = true;
            Publish(xml, manifest, manifest + suffix + ".bak");
        }
        catch
        {
            if (updated)
            {
                string backup = dll + suffix + ".bak";
                if (File.Exists(backup)) File.Replace(backup, dll, null);
                else File.Delete(dll);
            }
            if (moved) File.Move(old + suffix + ".bak", old);
            throw;
        }
        finally
        {
            File.Delete(temp);
            File.Delete(xml);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        bool check = args.Length == 1 && args[0] == "/test";
        try
        {
            if (check)
            {
                string root = Path.Combine(Path.GetTempPath(), "Тест & " + Path.GetRandomFileName());
                string dir = Path.Combine(root, "Autodesk", "Inventor 2026", "Addins");
                Install(root);
                string manifest = Path.Combine(dir, Name + ".addin");
                string legacy = Path.Combine(dir, "GroupSpecB.addin");
                File.Copy(manifest, legacy);
                Install(root);
                XmlDocument doc = new XmlDocument();
                doc.Load(manifest);
                string dll = doc.SelectSingleNode("/Addin/Assembly").InnerText;
                if (dll != Path.Combine(dir, Name + ".dll") || !File.Exists(dll)
                    || File.Exists(legacy) || Directory.GetFiles(dir, "*.bak").Length != 3)
                    return 2;
                Directory.Delete(root, true);
                return 0;
            }
            if (Process.GetProcessesByName("Inventor").Length > 0)
                throw new InvalidOperationException("Закройте Inventor и запустите установщик повторно.");
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (String.IsNullOrEmpty(profile)) throw new IOException("Недоступна папка AppData.");
            if (MessageBox.Show("Установить надстройку «Спецификация ГОСТ» для текущего пользователя?"
                + "\n\nТребуется Autodesk Inventor 2026. Предыдущие файлы надстройки в папке Addins будут сохранены с расширением .bak.",
                Caption, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 0;
            Install(profile);
            MessageBox.Show("Надстройка установлена. Запустите Inventor 2026 и откройте сборку или чертёж. На ленте появится панель «Спецификация ГОСТ».",
                Caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception ex)
        {
            if (!check) MessageBox.Show(ex.Message, Caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
            else Console.Error.WriteLine(ex);
            return 1;
        }
    }
}

