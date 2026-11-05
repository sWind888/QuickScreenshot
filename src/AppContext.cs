using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace QuickScreenshot
{
    /// <summary>应用主控：托盘图标 + 菜单 + 热键 + 各窗体协调</summary>
    internal class AppContext : ApplicationContext
    {
        private NotifyIcon _tray;
        private HotkeyForm _hotkey;
        private ToolStripMenuItem _autoItem;
        private bool _captureOpen;
        private List<PinForm> _pins = new List<PinForm>();
        private bool _exiting;

        // 复用的定时器（避免每次截图都 new Timer，也便于反复重排延迟任务）
        private System.Windows.Forms.Timer _trimTimer;
        private System.Windows.Forms.Timer _captureTimer;

        public AppContext()
        {
            Config.Load();
            _hotkey = new HotkeyForm(this);
            _hotkey.EnsureHandle();
            if (!_hotkey.Register())
            {
                ShowBalloon("热键注册失败",
                    "快捷键 " + Config.HotKeyDisplay() + " 可能被其他程序占用，请在设置里更换。",
                    ToolTipIcon.Warning);
            }
            BuildTray();

            // 启动 3 秒后压缩一次工作集：任务管理器里显示的占用会显著变小
            ScheduleTrim(3000);
        }

        /// <summary>延迟执行内存压缩：刚操作完立刻全堆 GC 容易造成卡顿，推迟一点更顺畅</summary>
        private void ScheduleTrim(int ms)
        {
            if (_trimTimer == null)
            {
                _trimTimer = new System.Windows.Forms.Timer();
                _trimTimer.Tick += delegate
                {
                    _trimTimer.Stop();
                    TrimMemory();
                };
            }
            _trimTimer.Stop();
            _trimTimer.Interval = ms;
            _trimTimer.Start();
        }

        /// <summary>压缩工作集 + 强制回收：让任务管理器看到的占用更小</summary>
        public static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                using (Process p = Process.GetCurrentProcess())
                {
                    NativeMethods.SetProcessWorkingSetSize(p.Handle, -1, -1);
                }
            }
            catch { }
        }

        private void BuildTray()
        {
            _tray = new NotifyIcon();
            _tray.Icon = IconHelper.CreateTrayIcon();
            _tray.Text = "QuickScreenshot 截图工具";
            _tray.Visible = true;
            _tray.DoubleClick += delegate { StartCapture(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("立即截图", null, delegate { StartCapture(); });
            menu.Items.Add("从剪贴板贴图", null, delegate { PinClipboard(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("设置...", null, delegate { OpenSettings(); });
            _autoItem = new ToolStripMenuItem("开机自启");
            _autoItem.Checked = Config.AutoStart;
            _autoItem.Click += delegate { ToggleAutoStart(); };
            menu.Items.Add(_autoItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { ExitApp(); });
            _tray.ContextMenuStrip = menu;
        }

        public void ShowBalloon(string title, string text, ToolTipIcon icon)
        {
            try
            {
                _tray.BalloonTipTitle = title;
                _tray.BalloonTipText = text;
                _tray.BalloonTipIcon = icon;
                _tray.ShowBalloonTip(2500);
            }
            catch { }
        }

        public void RegisterPin(PinForm p)
        {
            if (!_pins.Contains(p)) _pins.Add(p);
        }

        public void UnregisterPin(PinForm p)
        {
            _pins.Remove(p);
        }

        /// <summary>触发截图：隐藏贴图 -> 延迟截屏 -> 打开选区界面</summary>
        public void StartCapture()
        {
            if (_captureOpen || _exiting) return;
            _captureOpen = true;
            foreach (PinForm p in _pins)
            {
                try { if (!p.IsDisposed) p.Hide(); } catch { }
            }
            if (_captureTimer == null)
            {
                _captureTimer = new System.Windows.Forms.Timer();
                _captureTimer.Tick += delegate
                {
                    _captureTimer.Stop();
                    CaptureForm f = new CaptureForm(this);
                    f.FormClosed += delegate { OnCaptureClosed(); };
                    f.Show();
                    f.Activate();
                };
            }
            _captureTimer.Stop();
            _captureTimer.Interval = 80;   // 等贴图真正隐藏后再截，避免把贴图截进画面
            _captureTimer.Start();
        }

        private void OnCaptureClosed()
        {
            _captureOpen = false;
            foreach (PinForm p in _pins)
            {
                try { if (!p.IsDisposed) p.Show(); } catch { }
            }
            ScheduleTrim(800);
        }

        /// <summary>把剪贴板里的图片直接贴到桌面</summary>
        public void PinClipboard()
        {
            try
            {
                Image img = Clipboard.GetImage();
                if (img == null)
                {
                    ShowBalloon("剪贴板里没有图片", "", ToolTipIcon.Info);
                    return;
                }
                Bitmap bmp = new Bitmap(img);
                img.Dispose();
                PinForm p = new PinForm(this, bmp);
                p.Show();
            }
            catch { }
        }

        private void ToggleAutoStart()
        {
            Config.AutoStart = !Config.AutoStart;
            Config.Save();
            _autoItem.Checked = Config.AutoStart;
            ShowBalloon("开机自启", Config.AutoStart ? "已开启" : "已关闭", ToolTipIcon.Info);
        }

        private void OpenSettings()
        {
            using (SettingsForm f = new SettingsForm(_hotkey))
            {
                f.ShowDialog();
            }
            _autoItem.Checked = Config.AutoStart;
        }

        private void ExitApp()
        {
            if (_exiting) return;
            _exiting = true;
            _hotkey.Unregister();
            if (_trimTimer != null) { _trimTimer.Stop(); _trimTimer.Dispose(); _trimTimer = null; }
            if (_captureTimer != null) { _captureTimer.Stop(); _captureTimer.Dispose(); _captureTimer = null; }
            _tray.Visible = false;
            _tray.Dispose();
            foreach (PinForm p in _pins.ToArray())
            {
                try { p.Close(); } catch { }
            }
            ExitThread();
        }
    }
}
