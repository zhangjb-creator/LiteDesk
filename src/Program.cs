using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiteDesk
{
    internal static class Program
    {
        private static void LogError(string title, Exception ex)
        {
            try
            {
                string dir = LayoutStore.DataDir;
                Directory.CreateDirectory(dir);
                string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + title + "\r\n" + ex + "\r\n\r\n";
                File.AppendAllText(Path.Combine(dir, "error.log"), line, Encoding.UTF8);
            }
            catch { }
        }

        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex mutex = new Mutex(true, "LiteDesk_SingleInstance", out created))
            {
                if (!created)
                {
                    // 已经有实例在跑：把它的格子全部显示出来然后退出
                    try
                    {
                        using (EventWaitHandle ev = EventWaitHandle.OpenExisting("LiteDesk_ShowAll")) ev.Set();
                    }
                    catch { }
                    return;
                }

                Native.TryEnablePerMonitorDpi();
                Ui.Init();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // 兜底：界面线程未处理异常写日志（%APPDATA%\LiteDesk\error.log）并继续，不弹崩溃框
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    LogError("UI", e.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    LogError("AppDomain", e.ExceptionObject as Exception);
                };
                Application.Run(new TrayAppContext());
            }
        }
    }
}
