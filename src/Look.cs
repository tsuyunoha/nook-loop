using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    // 設定面板用的功能：外觀設定、匯入字體、備份
    static class Look
    {
        static readonly string[] FontTypes = { ".ttf", ".otf", ".woff", ".woff2" };
        static string DataDir { get { return Path.GetDirectoryName(MacroStore.Root); } }
        static string ConfigPath { get { return Path.Combine(DataDir, "config.json"); } }
        static string FontDir { get { return Path.Combine(DataDir, "fonts"); } }

        // 檔案不存在或壞掉就用預設外觀
        static Json Load()
        {
            try { return File.Exists(ConfigPath) ? MacroStore.Load(ConfigPath) : new Json(); }
            catch (Exception) { return new Json(); }
        }

        public static Json Config()
        {
            return new Json { { "settings", Load() }, { "fonts", Fonts() }, { "version", Application.ProductVersion.Split('+')[0] } };
        }

        public static void Save(Json changes)
        {
            var data = Load();      // 保留其他欄位
            foreach (var item in changes) data[item.Key] = item.Value;
            Directory.CreateDirectory(DataDir);
            MacroStore.Save(ConfigPath, data);
        }

        static bool IsFont(string name) { return FontTypes.Contains(Path.GetExtension(name).ToLowerInvariant()); }

        static string[] Fonts()
        {
            return Directory.Exists(FontDir) ? Directory.GetFiles(FontDir).Select(Path.GetFileName).Where(IsFont).ToArray() : new string[0];
        }

        static string FontFile(string name)
        {
            if (name != Path.GetFileName(name) || !IsFont(name)) throw new Exception("找不到這個字體");
            return Path.Combine(FontDir, name);
        }

        public static string FontData(string name) { return Convert.ToBase64String(File.ReadAllBytes(FontFile(name))); }

        public static void RemoveFont(string name) { File.Delete(FontFile(name)); }

        // 回傳匯入後的檔名，取消回傳 null
        public static string ImportFont()
        {
            using (var dialog = new OpenFileDialog { Title = "匯入字體", Filter = "字體|*.ttf;*.otf;*.woff;*.woff2" })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return null;
                if (!IsFont(dialog.FileName)) throw new Exception("只能匯入 TTF、OTF、WOFF、WOFF2 字體");
                Directory.CreateDirectory(FontDir);
                string name = Path.GetFileName(dialog.FileName);
                for (int n = 2; File.Exists(Path.Combine(FontDir, name)); n++)
                    name = Path.GetFileNameWithoutExtension(dialog.FileName) + " (" + n + ")" + Path.GetExtension(dialog.FileName);
                File.Copy(dialog.FileName, Path.Combine(FontDir, name));
                return name;
            }
        }

        public static void OpenData()
        {
            Directory.CreateDirectory(DataDir);
            Process.Start("explorer.exe", "\"" + DataDir + "\"");
        }

        public static string Export()
        {
            using (var dialog = new SaveFileDialog
            {
                Title = "匯出備份", Filter = "備份檔|*.zip",
                FileName = "NookLoop-備份-" + DateTime.Now.ToString("yyyy-MM-dd") + ".zip"
            })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return null;
                Directory.CreateDirectory(DataDir);
                var files = Directory.GetFiles(DataDir, "*", SearchOption.AllDirectories)
                    .Where(f => !f.EndsWith(".tmp") && !string.Equals(f, dialog.FileName, StringComparison.OrdinalIgnoreCase)).ToArray();
                File.Delete(dialog.FileName);
                using (var zip = ZipFile.Open(dialog.FileName, ZipArchiveMode.Create))
                    foreach (string file in files)
                        zip.CreateEntryFromFile(file, file.Substring(DataDir.Length + 1).Replace('\\', '/'));
                return "已匯出備份";
            }
        }

        // 只新增，不覆蓋現有的巨集和字體；外觀設定會換成備份裡的
        public static string Import()
        {
            using (var dialog = new OpenFileDialog { Title = "匯入備份", Filter = "備份檔|*.zip" })
            {
                if (dialog.ShowDialog() != DialogResult.OK) return null;
                int count = 0;
                using (var zip = ZipFile.OpenRead(dialog.FileName))
                    foreach (var entry in zip.Entries)
                    {
                        var parts = entry.FullName.Replace('\\', '/').Split('/');
                        string last = parts[parts.Length - 1];
                        if (last.Length == 0) continue;
                        byte[] bytes;
                        using (var input = entry.Open())
                        using (var memory = new MemoryStream()) { input.CopyTo(memory); bytes = memory.ToArray(); }

                        if (parts.Length == 1 && last == "config.json")
                        {
                            Directory.CreateDirectory(DataDir);
                            File.WriteAllBytes(ConfigPath, bytes);
                        }
                        else if (parts.Length == 2 && parts[0] == "fonts" && IsFont(last))
                        {
                            Directory.CreateDirectory(FontDir);
                            if (!File.Exists(FontFile(last))) File.WriteAllBytes(FontFile(last), bytes);
                        }
                        else if ((parts.Length == 2 || parts.Length == 3) && parts[0] == "macros" && last.EndsWith(".json"))
                        {
                            string folder = parts.Length == 3 ? parts[1] : "";
                            if (MacroStore.Add(folder, last.Substring(0, last.Length - 5), bytes)) count++;
                        }
                    }
                return "已匯入 " + count + " 個巨集";
            }
        }
    }
}
