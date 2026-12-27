using System;
using System.Collections.Generic;
using System.Linq;

namespace NookLoop
{
    static class Keys
    {
        static readonly Dictionary<string, int> Map = Build();

        static Dictionary<string, int> Build()
        {
            var map = new Dictionary<string, int>
            {
                {"BACKSPACE", 0x08}, {"TAB", 0x09}, {"ENTER", 0x0D}, {"SHIFT", 0x10}, {"CTRL", 0x11},
                {"ALT", 0x12}, {"ESC", 0x1B}, {"ESCAPE", 0x1B}, {"SPACE", 0x20}, {"LEFT", 0x25},
                {"UP", 0x26}, {"RIGHT", 0x27}, {"DOWN", 0x28}, {"DELETE", 0x2E}
            };
            for (char c = 'A'; c <= 'Z'; c++) map[c.ToString()] = c;
            for (char c = '0'; c <= '9'; c++) map[c.ToString()] = c;
            for (int i = 1; i <= 12; i++) map["F" + i] = 0x6F + i;
            return map;
        }

        // 找不到（不支援的按鍵）回傳 null
        public static string Name(int vk) { return Map.FirstOrDefault(p => p.Value == vk).Key; }

        public static int[] Parse(string text)
        {
            return text.Split('+').Select(part =>
            {
                int vk;
                if (!Map.TryGetValue(part.Trim().ToUpperInvariant(), out vk))
                    throw new Exception("不支援的按鍵：" + text);
                return vk;
            }).Distinct().ToArray();
        }

        public static bool IsExtended(int vk) { return (vk >= 0x25 && vk <= 0x28) || vk == 0x2E; }
    }
}
