using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuickScreenshot
{
    /// <summary>配置存储：注册表 HKCU\Software\QuickScreenshot + 开机自启 Run 键</summary>
    internal static class Config
    {
        private const string KEY = @"Software\QuickScreenshot";

        public static int HotKeyMods = 2 | 1;   // 默认 Ctrl+Alt
        public static int HotKeyVk = 0x41;      // 默认 A
        public static string SavePath = "";
        public static bool AutoStart = false;

        public static void Load()
        {
            SavePath = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) + @"\QuickScreenshot";
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(KEY))
                {
                    if (k != null)
                    {
                        object m = k.GetValue("HotKeyMods");
                        if (m != null) HotKeyMods = Convert.ToInt32(m);
                        object v = k.GetValue("HotKeyVk");
                        if (v != null) HotKeyVk = Convert.ToInt32(v);
                        object s = k.GetValue("SavePath");
                        if (s != null && !String.IsNullOrEmpty(s.ToString())) SavePath = s.ToString();
                        object a = k.GetValue("AutoStart");
                        if (a != null) AutoStart = Convert.ToInt32(a) == 1;
                    }
                }
            }
            catch { }
        }

        public static void Save()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KEY))
                {
                    k.SetValue("HotKeyMods", HotKeyMods, RegistryValueKind.DWord);
                    k.SetValue("HotKeyVk", HotKeyVk, RegistryValueKind.DWord);
                    k.SetValue("SavePath", SavePath, RegistryValueKind.String);
                    k.SetValue("AutoStart", AutoStart ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            catch { }
            ApplyAutoStart();
        }

        /// <summary>写入/删除开机自启注册表 Run 键</summary>
        public static void ApplyAutoStart()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk == null) return;
                    if (AutoStart)
                        rk.SetValue("QuickScreenshot", "\"" + Application.ExecutablePath + "\"");
                    else
                        rk.DeleteValue("QuickScreenshot", false);
                }
            }
            catch { }
        }

        public static string FormatHotkey(int mods, int vk)
        {
            string s = "";
            if ((mods & (int)NativeMethods.MOD_CONTROL) != 0) s += "Ctrl+";
            if ((mods & (int)NativeMethods.MOD_ALT) != 0) s += "Alt+";
            if ((mods & (int)NativeMethods.MOD_SHIFT) != 0) s += "Shift+";
            if ((mods & (int)NativeMethods.MOD_WIN) != 0) s += "Win+";
            s += KeyName(vk);
            return s;
        }

        public static string HotKeyDisplay()
        {
            return FormatHotkey(HotKeyMods, HotKeyVk);
        }

        public static string KeyName(int vk)
        {
            Keys k = (Keys)vk;
            switch (k)
            {
                case Keys.Back: return "Backspace";
                case Keys.Tab: return "Tab";
                case Keys.Enter: return "Enter";
                case Keys.Space: return "Space";
                case Keys.Escape: return "Esc";
                case Keys.PageUp: return "PageUp";
                case Keys.PageDown: return "PageDown";
                case Keys.End: return "End";
                case Keys.Home: return "Home";
                case Keys.Insert: return "Insert";
                case Keys.Delete: return "Delete";
                case Keys.Left: return "Left";
                case Keys.Up: return "Up";
                case Keys.Right: return "Right";
                case Keys.Down: return "Down";
                case Keys.PrintScreen: return "PrintScreen";
                default:
                    if (k >= Keys.F1 && k <= Keys.F24)
                        return "F" + ((int)k - (int)Keys.F1 + 1);
                    return k.ToString();
            }
        }
    }
}
