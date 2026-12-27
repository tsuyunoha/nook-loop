using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace NookLoop
{
    // 請遊戲自己載入 lib 裡的小元件（NookLoop-hook64.dll 或 NookLoop-hook32.dll）
    static class Injector
    {
        // 已經載入過就不重複
        public static void Load(uint pid)
        {
            // 建立執行緒、查詢、讀寫記憶體
            IntPtr process = Native.OpenProcess(0x2 | 0x8 | 0x10 | 0x20 | 0x400, false, pid);
            if (process == IntPtr.Zero) throw Failed("無法存取遊戲");
            try
            {
                bool is32;
                Native.IsWow64Process(process, out is32);
                string name = is32 ? "NookLoop-hook32.dll" : "NookLoop-hook64.dll";
                if (FindModule(process, is32, name) != IntPtr.Zero) return;

                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lib", name);
                if (!File.Exists(path)) throw new Exception("找不到 lib\\" + name + "（可能被防毒軟體移除）");
                IntPtr kernel = FindModule(process, is32, "kernel32.dll");
                if (kernel == IntPtr.Zero) throw new Exception("遊戲還沒準備好，請稍後再試");
                string system = Environment.GetFolderPath(is32 ? Environment.SpecialFolder.SystemX86 : Environment.SpecialFolder.System);
                long offset = ExportOffset(Path.Combine(system, "kernel32.dll"), "LoadLibraryW");
                CallLoadLibrary(process, new IntPtr(kernel.ToInt64() + offset), path);
            }
            finally { Native.CloseHandle(process); }
        }

        static void CallLoadLibrary(IntPtr process, IntPtr function, string path)
        {
            byte[] text = Encoding.Unicode.GetBytes(path + "\0");
            var size = new UIntPtr((uint)text.Length);
            IntPtr memory = Native.VirtualAllocEx(process, IntPtr.Zero, size, 0x3000, 0x04);
            if (memory == IntPtr.Zero) throw Failed("無法在遊戲裡準備資料");
            bool finished = true;
            try
            {
                if (!Native.WriteProcessMemory(process, memory, text, size, IntPtr.Zero)) throw Failed("無法在遊戲裡準備資料");
                IntPtr thread = Native.CreateRemoteThread(process, IntPtr.Zero, UIntPtr.Zero, function, memory, 0, IntPtr.Zero);
                if (thread == IntPtr.Zero) throw Failed("無法在遊戲裡載入元件");
                finished = Native.WaitForSingleObject(thread, 10000) == 0;
                Native.CloseHandle(thread);
            }
            // 遊戲還在讀這塊記憶體時不能釋放
            finally { if (finished) Native.VirtualFreeEx(process, memory, UIntPtr.Zero, 0x8000); }
        }

        static IntPtr FindModule(IntPtr process, bool is32, string wanted)
        {
            var modules = new IntPtr[2048];
            int needed;
            if (!Native.EnumProcessModulesEx(process, modules, modules.Length * IntPtr.Size, out needed, is32 ? 1u : 2u)) return IntPtr.Zero;
            int count = Math.Min(modules.Length, needed / IntPtr.Size);
            for (int i = 0; i < count; i++)
            {
                var name = new StringBuilder(260);
                Native.GetModuleBaseName(process, modules[i], name, name.Capacity);
                if (string.Equals(name.ToString(), wanted, StringComparison.OrdinalIgnoreCase)) return modules[i];
            }
            return IntPtr.Zero;
        }

        // 從 DLL 檔案找出函式的位置。32 位元遊戲不能直接用本程式的位置，所以要自己查
        static long ExportOffset(string file, string function)
        {
            byte[] d = File.ReadAllBytes(file);
            int pe = BitConverter.ToInt32(d, 0x3C);
            int sections = BitConverter.ToUInt16(d, pe + 6);
            int optional = pe + 24;
            int table = optional + BitConverter.ToUInt16(d, pe + 20);
            bool is64 = BitConverter.ToUInt16(d, optional) == 0x20B;
            Func<int, int> at = rva =>
            {
                for (int i = 0; i < sections; i++)
                {
                    int section = table + i * 40;
                    int start = BitConverter.ToInt32(d, section + 12);
                    int length = Math.Max(BitConverter.ToInt32(d, section + 8), BitConverter.ToInt32(d, section + 16));
                    if (rva >= start && rva < start + length) return rva - start + BitConverter.ToInt32(d, section + 20);
                }
                throw new Exception("無法讀取 " + file);
            };
            int export = at(BitConverter.ToInt32(d, optional + (is64 ? 112 : 96)));
            int count = BitConverter.ToInt32(d, export + 24);
            int functions = at(BitConverter.ToInt32(d, export + 28));
            int names = at(BitConverter.ToInt32(d, export + 32));
            int ordinals = at(BitConverter.ToInt32(d, export + 36));
            for (int i = 0; i < count; i++)
            {
                int text = at(BitConverter.ToInt32(d, names + i * 4));
                int end = Array.IndexOf(d, (byte)0, text);
                if (Encoding.ASCII.GetString(d, text, end - text) == function)
                    return BitConverter.ToUInt32(d, functions + BitConverter.ToUInt16(d, ordinals + i * 2) * 4);
            }
            throw new Exception("找不到系統函式 " + function);
        }

        static Exception Failed(string message)
        {
            var error = new Win32Exception(Marshal.GetLastWin32Error());
            return new Exception(message + (error.NativeErrorCode == 5
                ? "：權限不足，請用系統管理員身分執行本程式（有反作弊的遊戲也可能拒絕）" : "：" + error.Message));
        }
    }
}
