using System;
using System.Threading;
using System.Windows.Forms;

namespace QuickScreenshot
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            try { NativeMethods.SetProcessDPIAware(); } catch { }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "QuickScreenshot_SingleInstance_8F3A7C", out createdNew))
            {
                if (!createdNew)
                {
                    MessageBox.Show("QuickScreenshot 已经在运行了。", "提示",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (AppContext ctx = new AppContext())
                {
                    Application.Run(ctx);
                }
            }
        }
    }
}
