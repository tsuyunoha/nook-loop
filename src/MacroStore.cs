using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string, object>;

namespace NookLoop
{
    static partial class MacroStore
    {
        // 只讀取，不改寫檔案
        public static Json Load(string path)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var data = serializer.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Json;
            if (data == null) throw new Exception("巨集檔格式錯誤");
            return data;
        }

        public static string Text(Json data, string key, string fallback)
        {
            object value;
            return data.TryGetValue(key, out value) && value != null ? value.ToString() : fallback;
        }

        public static double Number(Json data, string key, double fallback)
        {
            object value;
            if (!data.TryGetValue(key, out value) || value == null) return fallback;
            double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (double.IsNaN(number) || double.IsInfinity(number)) throw new Exception(key + " 不是有效的數字");
            return number;
        }

        public static double Required(Json data, string key)
        {
            if (!data.ContainsKey(key) || data[key] == null) throw new Exception("指令缺少 " + key);
            return Number(data, key, 0);
        }

        public static Json Child(Json data, string key)
        {
            object value;
            return data.TryGetValue(key, out value) && value is Json ? (Json)value : new Json();
        }

        public static Json[] Commands(Json data)
        {
            object value;
            if (!data.TryGetValue("commands", out value) || value == null) return new Json[0];
            var list = new List<Json>();
            foreach (var item in (object[])value) list.Add((Json)item);
            return list.ToArray();
        }
    }
}
