using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickScreenshot
{
    /// <summary>设置窗口：快捷键 / 保存位置 / 开机自启</summary>
    internal class SettingsForm : Form
    {
        private HotkeyForm _hotkey;
        private TextBox _hkBox;
        private TextBox _pathBox;
        private CheckBox _autoStart;
        private int _mods;
        private int _vk;

        public SettingsForm(HotkeyForm hotkey)
        {
            _hotkey = hotkey;
            _mods = Config.HotKeyMods;
            _vk = Config.HotKeyVk;

            Text = "QuickScreenshot 设置";
            Icon = IconHelper.AppIcon;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(440, 210);
            KeyPreview = true;
            Font = new Font("Microsoft YaHei UI", 9f);

            Label l1 = new Label();
            l1.Text = "截图快捷键";
            l1.Location = new Point(24, 28);
            l1.AutoSize = true;
            Controls.Add(l1);

            _hkBox = new TextBox();
            _hkBox.Location = new Point(140, 24);
            _hkBox.Size = new Size(210, 26);
            _hkBox.ReadOnly = true;
            _hkBox.BackColor = Color.White;
            _hkBox.Text = Config.FormatHotkey(_mods, _vk);
            Controls.Add(_hkBox);

            Label h1 = new Label();
            h1.Text = "点击输入框后直接按组合键，例如 Ctrl+Alt+A";
            h1.Location = new Point(140, 52);
            h1.AutoSize = true;
            h1.ForeColor = Color.Gray;
            h1.Font = new Font("Microsoft YaHei UI", 8.5f);
            Controls.Add(h1);

            Label l2 = new Label();
            l2.Text = "保存位置";
            l2.Location = new Point(24, 98);
            l2.AutoSize = true;
            Controls.Add(l2);

            _pathBox = new TextBox();
            _pathBox.Location = new Point(140, 94);
            _pathBox.Size = new Size(210, 26);
            _pathBox.Text = Config.SavePath;
            Controls.Add(_pathBox);

            Button browse = new Button();
            browse.Text = "浏览...";
            browse.Location = new Point(356, 92);
            browse.Size = new Size(64, 28);
            browse.Click += delegate { ChoosePath(); };
            Controls.Add(browse);

            _autoStart = new CheckBox();
            _autoStart.Text = "开机自动启动";
            _autoStart.Location = new Point(140, 130);
            _autoStart.AutoSize = true;
            _autoStart.Checked = Config.AutoStart;
            Controls.Add(_autoStart);

            Button ok = new Button();
            ok.Text = "确定";
            ok.Location = new Point(170, 166);
            ok.Size = new Size(90, 30);
            ok.Click += delegate { OnOk(); };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.Location = new Point(270, 166);
            cancel.Size = new Size(90, 30);
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);

            AcceptButton = ok;
            CancelButton = cancel;
        }

        private void ChoosePath()
        {
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            dlg.Description = "选择截图保存位置";
            dlg.SelectedPath = _pathBox.Text;
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _pathBox.Text = dlg.SelectedPath;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_hkBox.Focused)
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Tab)
                {
                    base.OnKeyDown(e);
                    return;
                }
                int mods = 0;
                if (e.Control) mods |= (int)NativeMethods.MOD_CONTROL;
                if (e.Alt) mods |= (int)NativeMethods.MOD_ALT;
                if (e.Shift) mods |= (int)NativeMethods.MOD_SHIFT;
                if (e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) mods |= (int)NativeMethods.MOD_WIN;

                Keys code = e.KeyCode;
                bool hasMod = mods != 0;
                bool allowed = hasMod ||
                    (code >= Keys.F1 && code <= Keys.F24) || code == Keys.PrintScreen ||
                    code == Keys.Space || code == Keys.Home || code == Keys.End ||
                    code == Keys.PageUp || code == Keys.PageDown || code == Keys.Insert ||
                    code == Keys.Delete || code == Keys.Left || code == Keys.Right ||
                    code == Keys.Up || code == Keys.Down || code == Keys.Back || code == Keys.Enter ||
                    (code >= Keys.A && code <= Keys.Z) ||
                    (code >= Keys.D0 && code <= Keys.D9) ||
                    (code >= Keys.NumPad0 && code <= Keys.NumPad9);

                if (allowed && code != Keys.ControlKey && code != Keys.Menu &&
                    code != Keys.ShiftKey && code != Keys.LWin && code != Keys.RWin)
                {
                    _mods = mods;
                    _vk = (int)code;
                    _hkBox.Text = Config.FormatHotkey(_mods, _vk);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            }
            base.OnKeyDown(e);
        }

        private void OnOk()
        {
            Config.HotKeyMods = _mods;
            Config.HotKeyVk = _vk;
            Config.SavePath = _pathBox.Text.Trim();
            Config.AutoStart = _autoStart.Checked;
            Config.Save();

            bool ok = _hotkey.Register();
            if (!ok)
            {
                MessageBox.Show(this,
                    "快捷键 " + Config.HotKeyDisplay() + " 注册失败，可能被其他程序占用，请换一个。",
                    "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
