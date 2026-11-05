using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace QuickScreenshot
{
    /// <summary>
    /// 应用图标：直接读取 exe 内嵌的多尺寸 ICO（16~256 逐档手工绘制），
    /// 按当前 DPI 取最合适的一档，避免系统缩放导致发虚。
    /// </summary>
    internal static class IconHelper
    {
        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        private const int SM_CXSMICON = 49;
        private const string RES_NAME = "QuickScreenshot.app.ico";

        private static Icon _appIcon;
        private static Icon _trayIcon;

        /// <summary>窗口图标（设置页标题栏）</summary>
        public static Icon AppIcon
        {
            get
            {
                if (_appIcon == null)
                {
                    _appIcon = Load(0);
                    if (_appIcon == null) _appIcon = SystemIcons.Application;
                }
                return _appIcon;
            }
        }

        /// <summary>托盘图标：按系统小图标尺寸（16/20/24/32…）取对应像素档</summary>
        public static Icon CreateTrayIcon()
        {
            if (_trayIcon == null)
            {
                int cx = GetSystemMetrics(SM_CXSMICON);
                if (cx <= 0) cx = 16;
                _trayIcon = Load(cx);
                if (_trayIcon == null) _trayIcon = AppIcon;
            }
            return _trayIcon;
        }

        /// <summary>兼容旧调用名</summary>
        public static Icon CreateIcon()
        {
            return CreateTrayIcon();
        }

        private static Icon Load(int size)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                Stream s = asm.GetManifestResourceStream(RES_NAME);
                if (s == null) return null;
                using (s)
                {
                    if (size > 0)
                    {
                        try { return new Icon(s, size, size); }
                        catch { }
                        s.Position = 0;
                    }
                    return new Icon(s);
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
