using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace NookLoop
{
    static class Program
    {
        // 最外層只放 exe，其他元件都在 lib 資料夾
        public static readonly string LibDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lib");
        static readonly Dictionary<string, Assembly> loaded = new Dictionary<string, Assembly>();

        [STAThread]
        static void Main()
        {
            // 要在使用任何視窗功能之前指定，高 DPI 設定才會生效
            AppDomain.CurrentDomain.SetData("APP_CONFIG_FILE", Path.Combine(LibDir, "NookLoop.exe.config"));
            AppDomain.CurrentDomain.AssemblyResolve += LoadComponent;
            Run();
        }

        static Assembly LoadComponent(object sender, ResolveEventArgs e)
        {
            string name = new AssemblyName(e.Name).Name;
            lock (loaded)
            {
                Assembly assembly;
                if (loaded.TryGetValue(name, out assembly)) return assembly;
                string file = Path.Combine(LibDir, name + ".dll");
                if (!File.Exists(file)) return null;
                // 讀內容再載入：從網路下載的 DLL 直接載入會被 Windows 擋住
                return loaded[name] = Assembly.Load(File.ReadAllBytes(file));
            }
        }

        // 和 Main 分開，開始執行時才會去找 lib 裡的元件
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Run()
        {
            bool first;
            using (var mutex = new Mutex(true, "NookLoop.SingleInstance", out first))
            {
                if (!first) { MessageBox.Show("NookLoop 已經開啟了。"); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }
}
