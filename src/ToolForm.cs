using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace QuickScreenshot
{
    /// <summary>截图工具栏：截图窗内部的面板（用子控件而非独立窗口，避免画线的按下事件被吞掉）</summary>
    internal class ToolForm : Panel
    {
        private enum IconKind { Copy, Save, Pin, Cancel }

        private CaptureForm _owner;

        public ToolForm(CaptureForm owner, Rectangle sel)
        {
            _owner = owner;
            BackColor = Color.FromArgb(34, 40, 49);
            Size = new Size(200, 40);

            SetSelection(sel);

            // 手动布局：每个按钮固定 50x40
            Add(0, IconKind.Copy, "复制到剪贴板", _owner.CopySel);
            Add(1, IconKind.Save, "保存到指定位置", _owner.SaveSel);
            Add(2, IconKind.Pin, "钉在桌面，可拖动", _owner.PinSel);
            Add(3, IconKind.Cancel, "取消", _owner.CancelAll);
        }

        /// <summary>选区变化（拖动四边/四角调整）时重新贴到选区旁</summary>
        public void SetSelection(Rectangle sel)
        {
            Rectangle vs = _owner.ClientRectangle;
            int x = sel.X + sel.Width / 2 - Width / 2;
            int y = sel.Bottom + 6;
            if (y + Height > vs.Height) y = sel.Y - Height - 6;
            // 边界约束：全屏选区翻转后仍可能出界（跑到屏幕外上方），强制收进可视区
            y = Math.Max(0, Math.Min(y, vs.Height - Height));
            x = Math.Max(0, Math.Min(x, vs.Width - Width));
            Point loc = new Point(x, y);
            if (Location != loc) Location = loc;
        }

        private void Add(int col, IconKind kind, string tip, Action handler)
        {
            Button b = new Button();
            b.Location = new Point(col * 50, 0);
            b.Size = new Size(50, 40);
            b.Margin = new Padding(0);
            b.Padding = new Padding(0);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(56, 66, 79);
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(72, 84, 98);
            b.BackColor = Color.Transparent;
            b.Text = "";
            b.Click += delegate { handler(); };
            b.Paint += delegate(object s, PaintEventArgs pe) { DrawIcon(pe.Graphics, kind, b.ClientSize); };
            ToolTip tt = new ToolTip();
            tt.SetToolTip(b, tip);
            Controls.Add(b);
        }

        private void DrawIcon(Graphics g, IconKind kind, Size size)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int cx = size.Width / 2;   // 25
            int cy = size.Height / 2;  // 20
            switch (kind)
            {
                case IconKind.Copy:   // 绿色对号
                    using (Pen pen = new Pen(Color.FromArgb(76, 175, 80), 2.5f))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, new Point[] {
                            new Point(cx - 14, cy),
                            new Point(cx - 5, cy + 8),
                            new Point(cx + 12, cy - 9) });
                    }
                    break;
                case IconKind.Save:   // 蓝色下载箭头
                    using (Pen pen = new Pen(Color.FromArgb(66, 165, 245), 2.5f))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, cx, cy - 10, cx, cy + 5);
                        g.DrawLine(pen, cx - 7, cy - 2, cx, cy + 5);
                        g.DrawLine(pen, cx + 7, cy - 2, cx, cy + 5);
                        g.DrawLine(pen, cx - 10, cy + 11, cx + 10, cy + 11);
                    }
                    break;
                case IconKind.Pin:    // 红色图钉
                    using (Pen pen = new Pen(Color.FromArgb(239, 83, 80), 2.5f))
                    {
                        g.DrawEllipse(pen, cx - 8, cy - 12, 16, 16);
                        g.DrawLine(pen, cx, cy + 4, cx, cy + 11);
                        g.DrawLine(pen, cx - 5, cy + 13, cx + 5, cy + 13);
                    }
                    break;
                case IconKind.Cancel: // 灰色 X
                    using (Pen pen = new Pen(Color.FromArgb(158, 158, 158), 2.5f))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, cx - 10, cy - 8, cx + 10, cy + 8);
                        g.DrawLine(pen, cx + 10, cy - 8, cx - 10, cy + 8);
                    }
                    break;
            }
        }
    }
}
