using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    // 巨集清單的新增、改名、刪除、移動。id 是「名稱」或「資料夾/名稱」
    static partial class MacroStore
    {
        public static string Root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "macros");

        static string CheckName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.EndsWith(".") || name.IndexOfAny("<>:\"/\\|?*".ToCharArray()) >= 0
                || name.Any(c => c < 32)
                || Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)(\..*)?$", RegexOptions.IgnoreCase))
                throw new Exception("這個名稱不能用：" + name);
            return name;
        }

        public static string FolderPath(string folder)
        {
            return string.IsNullOrEmpty(folder) ? Root : Path.Combine(Root, CheckName(folder));
        }

        public static string FilePath(string id)
        {
            var parts = id.Split('/');
            if (parts.Length > 2) throw new Exception("資料夾只能有一層");
            string folder = parts.Length == 2 ? parts[0] : "";
            return Path.Combine(FolderPath(folder), CheckName(parts[parts.Length - 1]) + ".json");
        }

        static string Id(string folder, string name) { return string.IsNullOrEmpty(folder) ? name : folder + "/" + name; }

        public static string[] Folders()
        {
            Directory.CreateDirectory(Root);
            return Directory.GetDirectories(Root).Select(Path.GetFileName)
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        public static string[] Macros(string folder)
        {
            Directory.CreateDirectory(Root);
            return Directory.GetFiles(FolderPath(folder), "*.json")
                .Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                .Select(f => Id(folder, Path.GetFileNameWithoutExtension(f)))
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        public static void Save(string path, Json data)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            string temp = path + ".tmp";
            File.WriteAllText(temp, serializer.Serialize(data), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        static string FreeName(string folder, string name)
        {
            string result = name;
            for (int n = 2; File.Exists(FilePath(Id(folder, result))); n++) result = name + " (" + n + ")";
            return result;
        }

        // 匯入備份用：內容相同就跳過，同名但不同就加上 (2)
        public static bool Add(string folder, string name, byte[] bytes)
        {
            string path = FilePath(Id(folder, name));
            if (File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(bytes)) return false;
            Directory.CreateDirectory(FolderPath(folder));
            string free = FreeName(folder, name);
            path = FilePath(Id(folder, free));
            File.WriteAllBytes(path, bytes);
            if (free != name)
            {
                var data = Load(path);
                data["name"] = free;
                Save(path, data);
            }
            return true;
        }

        public static string Create(string folder, string name)
        {
            name = FreeName(folder, CheckName(name));
            var data = new Json
            {
                { "name", name }, { "enabled", false }, { "hotkey", "" }, { "window_title", "" },
                { "execution_mode", "background" },
                { "repeat", new Json { { "mode", "once" }, { "interval", 30 } } },
                { "commands", new object[0] }
            };
            Save(FilePath(Id(folder, name)), data);
            return Id(folder, name);
        }

        public static void CreateFolder(string name)
        {
            string path = FolderPath(CheckName(name));
            if (Directory.Exists(path) || File.Exists(path)) throw new Exception("已經有同名的資料夾");
            Directory.CreateDirectory(path);
        }

        public static string Rename(string id, string name)
        {
            name = CheckName(name);
            int slash = id.IndexOf('/');
            string folder = slash < 0 ? "" : id.Substring(0, slash);
            string source = FilePath(id), newId = Id(folder, name), target = FilePath(newId);
            bool caseOnly = string.Equals(source, target, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && File.Exists(target)) throw new Exception("已經有同名的巨集");
            var data = Load(source);
            data["name"] = name;
            if (source != target) File.Move(source, target);
            Save(target, data);
            return newId;
        }

        public static string Move(string id, string folder)
        {
            string old = id.Substring(id.IndexOf('/') + 1);
            string current = id.Contains("/") ? id.Substring(0, id.IndexOf('/')) : "";
            if (current == folder) return id;
            string name = FreeName(folder, old), newId = Id(folder, name);
            File.Move(FilePath(id), FilePath(newId));
            if (name != old)
            {
                var data = Load(FilePath(newId));
                data["name"] = name;
                Save(FilePath(newId), data);
            }
            return newId;
        }

        public static void RenameFolder(string folder, string name)
        {
            string source = FolderPath(folder), target = FolderPath(CheckName(name));
            if (source == target) return;
            if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
                throw new Exception("只改大小寫的話，請先改成別的名稱");
            if (Directory.Exists(target)) throw new Exception("已經有同名的資料夾");
            Directory.Move(source, target);
        }

        // 裡面的巨集移到最外層，不刪除
        public static void DeleteFolder(string folder)
        {
            foreach (string id in Macros(folder)) Move(id, "");
            if (Directory.EnumerateFileSystemEntries(FolderPath(folder)).Any())
                throw new Exception("資料夾裡還有其他檔案，所以保留資料夾");
            Directory.Delete(FolderPath(folder));
        }

        public static void Delete(string id) { File.Delete(FilePath(id)); }

        public static void Enable(string id, bool value)
        {
            var data = Load(FilePath(id));
            data["enabled"] = value;
            Save(FilePath(id), data);
        }
    }
}
