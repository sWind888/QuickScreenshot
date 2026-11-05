using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickScreenshot
{
    /// <summary>隐藏消息窗口：接收全局热键消息</summary>
    internal class HotkeyForm : Form
    {
        private AppContext _app;
        private const int HOTKEY_ID = 0x0001;
        private bool _registered;

        public HotkeyForm(AppContext app)
        {
            _app = app;
            Text = "QuickScreenshotHotkey";
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
        }

        public void EnsureHandle()
        {
            if (!IsHandleCreated) CreateHandle();
        }

        public bool Register()
        {
            Unregister();
            if (!IsHandleCreated) return false;
            _registered = NativeMethods.RegisterHotKey(Handle, HOTKEY_ID,
                (uint)Config.HotKeyMods, (uint)Config.HotKeyVk);
            return _registered;
        }

        public void Unregister()
        {
            if (_registered && IsHandleCreated)
                NativeMethods.UnregisterHotKey(Handle, HOTKEY_ID);
            _registered = false;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                _app.StartCapture();
                return;
            }
            base.WndProc(ref m);
        }
    }
}
