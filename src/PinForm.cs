using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace QuickScreenshot
{
    /// <summary>贴图窗口：置顶、可拖动、右下角缩放、右上角关闭按钮、右键菜单（含画笔）、双击复制关闭</summary>
    internal class PinForm : Form
    {
        private const int BTN_SIZE = 45;        // 右上角 ✕ 按钮边长（窗口太小时自动缩小）
        private const float PEN_WIDTH = 3f;
        private static readonly Color PEN_COLOR = Color.FromArgb(229, 57, 53);

        // ✕ 按钮透明度（不透明度）：平时 20%，悬停 50%，按下 100%
        private const double BTN_ALPHA_IDLE = 0.20;
        private const double BTN_ALPHA_HOVER = 0.50;
        private const double BTN_ALPHA_DOWN = 1.00;

        private AppContext _app;
        private Bitmap _img;
        private Point _dragOffset;
        private bool _dragging;
        private bool _resizing;
        private ContextMenuStrip _menu;

        // 关闭按钮状态
        private double _btnAlpha = BTN_ALPHA_IDLE;
        private double _btnTarget = BTN_ALPHA_IDLE;
        private bool _btnHover;
        private bool _btnDown;
        private Timer _anim;

        // 画笔
        private bool _drawMode;
        private ToolStripMenuItem _drawItem;
        private readonly List<PointF[]> _strokes = new List<PointF[]>();  // 图片原始坐标系，存数组避免重绘时分配
        private List<PointF> _currentStroke;

        // 复用的 GDI 对象（重绘热路径不再每帧 new）
        private readonly Pen _penStroke = new Pen(PEN_COLOR, PEN_WIDTH);
        private readonly Pen _penBorder = new Pen(Color.FromArgb(130, 130, 130), 1f);
        private readonly SolidBrush _brushDot = new SolidBrush(PEN_COLOR);

        public PinForm(AppContext app, Bitmap img)
        {
            _app = app;
            _img = img;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;

            ClientSize = FitSize(img);
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + (wa.Height - Height) / 2);

            BuildMenu();

            _penStroke.StartCap = LineCap.Round;
            _penStroke.EndCap = LineCap.Round;
            _penStroke.LineJoin = LineJoin.Round;

            // 动画定时器按需启动（SetBtnState 里启动、到目标后停止），空闲时不唤醒 CPU
            _anim = new Timer();
            _anim.Interval = 15;
            _anim.Tick += OnAnimTick;

            MouseDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseUp += OnMouseUp;
            MouseDoubleClick += OnDoubleClick;
            _app.RegisterPin(this);
        }

        private Size FitSize(Bitmap img)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            double maxW = wa.Width * 0.55;
            double maxH = wa.Height * 0.55;
            int w = img.Width;
            int h = img.Height;
            if (w < 1 || h < 1) return new Size(200, 120);
            if (w > maxW || h > maxH)
            {
                double r = Math.Min(maxW / w, maxH / h);
                w = (int)Math.Max(1, w * r);
                h = (int)Math.Max(1, h * r);
            }
            return new Size(w, h);
        }

        // ---------- 坐标 / 按钮 ----------

        private float ScaleX { get { return _img == null ? 1f : (float)ClientSize.Width / _img.Width; } }
        private float ScaleY { get { return _img == null ? 1f : (float)ClientSize.Height / _img.Height; } }

        private Rectangle CloseRect
        {
            get
            {
                int size = BtnSize;
                int x = Math.Max(0, ClientSize.Width - size - 4);
                int y = Math.Max(0, Math.Min(4, ClientSize.Height - size));
                return new Rectangle(x, y, size, size);
            }
        }

        /// <summary>按钮边长：默认 45，窗口比它还小时缩到窗口内，避免盖满整张图</summary>
        private int BtnSize
        {
            get
            {
                int lim = Math.Min(ClientSize.Width, ClientSize.Height);
                if (lim <= 0) return BTN_SIZE;
                return Math.Min(BTN_SIZE, Math.Max(18, lim));
            }
        }

        private void OnAnimTick(object sender, EventArgs e)
        {
            double diff = _btnTarget - _btnAlpha;
            if (Math.Abs(diff) < 0.01)
            {
                if (_btnAlpha != _btnTarget)
                {
                    _btnAlpha = _btnTarget;
                    Invalidate(InflateBtn(CloseRect));
                }
                _anim.Stop();     // 到达目标就停，静置时零开销
                return;
            }
            _btnAlpha += diff * 0.4;
            Invalidate(InflateBtn(CloseRect));
        }

        private Rectangle InflateBtn(Rectangle r)
        {
            return Rectangle.Intersect(ClientRectangle,
                new Rectangle(r.X - 6, r.Y - 6, r.Width + 12, r.Height + 12));
        }

        private void SetBtnState(bool hover, bool down)
        {
            _btnHover = hover;
            _btnDown = down;
            _btnTarget = down ? BTN_ALPHA_DOWN : (hover ? BTN_ALPHA_HOVER : BTN_ALPHA_IDLE);
            if (_anim != null && !_anim.Enabled && Math.Abs(_btnTarget - _btnAlpha) > 0.005)
                _anim.Start();
        }

        // ---------- 绘制 ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_img == null) return;
            Graphics g = e.Graphics;
            // 1:1 时直接块拷贝（最快、无插值损失）；缩放时才做重采样
            if (ClientSize.Width == _img.Width && ClientSize.Height == _img.Height)
            {
                g.DrawImageUnscaled(_img, 0, 0);
            }
            else
            {
                // Bicubic 每帧都很贵，改 Bilinear：肉眼几乎无差别，重绘快很多
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(_img, new Rectangle(0, 0, ClientSize.Width, ClientSize.Height));
            }
            DrawStrokes(g, ScaleX, ScaleY);
            g.DrawRectangle(_penBorder, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            DrawCloseButton(g);
        }

        private void DrawCloseButton(Graphics g)
        {
            if (_img == null) return;
            Rectangle r = CloseRect;
            if (r.Width < 8 || r.Height < 8) return;
            int a = (int)Math.Round(_btnAlpha * 255);
            if (a <= 0) return;
            if (a > 255) a = 255;

            int size = Math.Min(r.Width, r.Height);
            int inset = Math.Max(1, size / 12);          // 圆底略微内缩，45px 时留 3px
            float stroke = Math.Max(2f, size / 15f);     // 45px 时约 3px 粗
            int pad = Math.Max(4, size / 4);             // ✕ 距圆底边缘，45px 时约 11px

            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // 半透明底色圆，保证浅色图片上也看得见
            using (SolidBrush bg = new SolidBrush(Color.FromArgb((int)(a * 0.55), 30, 30, 30)))
            {
                g.FillEllipse(bg, r.X + inset, r.Y + inset, size - inset * 2, size - inset * 2);
            }
            using (Pen pen = new Pen(Color.FromArgb(a, 255, 255, 255), stroke))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, r.X + pad, r.Y + pad, r.Right - pad, r.Bottom - pad);
                g.DrawLine(pen, r.Right - pad, r.Y + pad, r.X + pad, r.Bottom - pad);
            }
            g.SmoothingMode = old;
        }

        private void DrawStrokes(Graphics g, float sx, float sy)
        {
            if (_strokes.Count == 0 && _currentStroke == null) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float pw = Math.Max(1.5f, PEN_WIDTH * Math.Min(sx, sy));
            _penStroke.Width = pw;      // 复用同一个 Pen，只改线宽

            for (int i = 0; i <= _strokes.Count; i++)
            {
                PointF[] s;
                if (i == _strokes.Count)
                {
                    if (_currentStroke == null) continue;
                    s = _currentStroke.ToArray();
                }
                else s = _strokes[i];
                if (s.Length == 0) continue;
                if (s.Length == 1)
                {
                    g.FillEllipse(_brushDot, s[0].X * sx - pw / 2, s[0].Y * sy - pw / 2, pw, pw);
                    continue;
                }
                PointF[] pts = new PointF[s.Length];
                for (int k = 0; k < s.Length; k++) pts[k] = new PointF(s[k].X * sx, s[k].Y * sy);
                g.DrawLines(_penStroke, pts);
            }
            g.SmoothingMode = old;
        }

        /// <summary>把画笔合成到图片副本上（复制 / 保存用）</summary>
        private Bitmap Flatten()
        {
            Bitmap bmp = new Bitmap(_img.Width, _img.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(_img, new Rectangle(0, 0, _img.Width, _img.Height));
                if (_strokes.Count > 0 || _currentStroke != null)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    _penStroke.Width = PEN_WIDTH;   // 合成时固定原图线宽
                    for (int i = 0; i <= _strokes.Count; i++)
                    {
                        PointF[] s;
                        if (i == _strokes.Count)
                        {
                            if (_currentStroke == null) continue;
                            s = _currentStroke.ToArray();
                        }
                        else s = _strokes[i];
                        if (s.Length == 0) continue;
                        if (s.Length == 1)
                        {
                            g.FillEllipse(_brushDot, s[0].X - PEN_WIDTH / 2, s[0].Y - PEN_WIDTH / 2, PEN_WIDTH, PEN_WIDTH);
                            continue;
                        }
                        g.DrawLines(_penStroke, s);
                    }
                }
            }
            return bmp;
        }

        // ---------- 鼠标 ----------

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && CloseRect.Contains(e.Location))
            {
                SetBtnState(true, true);
                Capture = true;
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            if (_drawMode && _img != null)
            {
                _currentStroke = new List<PointF>();
                _currentStroke.Add(ToImagePoint(e.Location));
                Capture = true;
                Invalidate();
                return;
            }

            Rectangle grip = new Rectangle(ClientSize.Width - 14, ClientSize.Height - 14, 14, 14);
            if (grip.Contains(e.Location)) _resizing = true;
            else
            {
                _dragging = true;
                _dragOffset = new Point(Cursor.Position.X - Location.X, Cursor.Position.Y - Location.Y);
            }
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            // 关闭按钮悬停判定
            bool hover = CloseRect.Contains(e.Location) && !_dragging && !_resizing;
            if (hover != _btnHover) SetBtnState(hover, hover ? _btnDown : false);

            if (_drawMode && _currentStroke != null)
            {
                PointF pt = ToImagePoint(e.Location);
                PointF last = _currentStroke[_currentStroke.Count - 1];
                if (Math.Abs(pt.X - last.X) + Math.Abs(pt.Y - last.Y) > 1.2f)
                {
                    _currentStroke.Add(pt);
                    InvalidateStroke(last, pt);   // 局部重绘，避免整窗重采样
                }
                return;
            }

            if (_resizing)
            {
                double ratio = (double)_img.Width / Math.Max(1, _img.Height);
                int w = Math.Max(24, e.X);
                int h = (int)(w / ratio);
                h = Math.Max(24, h);
                ClientSize = new Size((int)(h * ratio), h);
                Invalidate();
            }
            else if (_dragging)
            {
                Location = new Point(Cursor.Position.X - _dragOffset.X, Cursor.Position.Y - _dragOffset.Y);
            }
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                Capture = false;
                _menu.Show(this, e.Location);
                return;
            }

            if (_btnDown)
            {
                bool inside = CloseRect.Contains(e.Location);
                SetBtnState(inside, false);
                Capture = false;
                if (inside) { Close(); return; }
            }

            if (_currentStroke != null)
            {
                if (_currentStroke.Count > 0) _strokes.Add(_currentStroke.ToArray());
                _currentStroke = null;
                Capture = false;
                Invalidate();
            }

            _dragging = false;
            _resizing = false;
        }

        private PointF ToImagePoint(Point p)
        {
            float sx = ScaleX;
            float sy = ScaleY;
            if (sx <= 0) sx = 1;
            if (sy <= 0) sy = 1;
            return new PointF(p.X / sx, p.Y / sy);
        }

        /// <summary>只重绘刚画的一小段（图片坐标 → 屏幕坐标后取并集）</summary>
        private void InvalidateStroke(PointF a, PointF b)
        {
            float sx = ScaleX;
            float sy = ScaleY;
            if (sx <= 0) sx = 1;
            if (sy <= 0) sy = 1;
            int pad = (int)(PEN_WIDTH * Math.Max(sx, sy)) + 5;
            int x1 = (int)(a.X * sx);
            int y1 = (int)(a.Y * sy);
            int x2 = (int)(b.X * sx);
            int y2 = (int)(b.Y * sy);
            int x = Math.Min(x1, x2) - pad;
            int y = Math.Min(y1, y2) - pad;
            int w = Math.Abs(x2 - x1) + pad * 2;
            int h = Math.Abs(y2 - y1) + pad * 2;
            Invalidate(Rectangle.Intersect(ClientRectangle, new Rectangle(x, y, w, h)));
        }

        private void OnDoubleClick(object sender, MouseEventArgs e)
        {
            // 画模式下双击不当成"复制关闭"，避免误关
            if (_drawMode) return;
            if (CloseRect.Contains(e.Location)) return;
            Copy();
            Close();
        }

        // ---------- 右键菜单 ----------

        private void BuildMenu()
        {
            _menu = new ContextMenuStrip();

            _drawItem = new ToolStripMenuItem("画笔标注");
            _drawItem.CheckOnClick = true;
            _drawItem.CheckedChanged += delegate
            {
                _drawMode = _drawItem.Checked;
                Cursor = _drawMode ? Cursors.Cross : Cursors.Default;
                _currentStroke = null;
            };
            _menu.Items.Add(_drawItem);
            _menu.Items.Add("清除画笔", null, delegate
            {
                _strokes.Clear();
                _currentStroke = null;
                Invalidate();
            });
            _menu.Items.Add(new ToolStripSeparator());

            _menu.Items.Add("复制到剪贴板", null, delegate { Copy(); });
            _menu.Items.Add("保存到指定位置", null, delegate { Save(); });
            _menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem zoom = new ToolStripMenuItem("缩放");
            zoom.DropDownItems.Add("50%", null, delegate { SetScale(0.5); });
            zoom.DropDownItems.Add("100%", null, delegate { SetScale(1.0); });
            zoom.DropDownItems.Add("200%", null, delegate { SetScale(2.0); });
            _menu.Items.Add(zoom);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add("关闭", null, delegate { Close(); });
        }

        private void SetScale(double s)
        {
            int w = (int)(_img.Width * s);
            int h = (int)(_img.Height * s);
            ClientSize = new Size(Math.Max(24, w), Math.Max(24, h));
            Invalidate();
        }

        private void Copy()
        {
            try
            {
                using (Bitmap flat = Flatten())
                {
                    Clipboard.SetImage(flat);
                }
                _app.ShowBalloon("已复制到剪贴板", "", ToolTipIcon.Info);
            }
            catch { }
        }

        private void Save()
        {
            try
            {
                string file;
                string dir = Config.SavePath;
                if (String.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    SaveFileDialog dlg = new SaveFileDialog();
                    dlg.Title = "保存贴图";
                    dlg.Filter = "PNG 图片 (*.png)|*.png";
                    dlg.FileName = "贴图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    file = dlg.FileName;
                }
                else
                {
                    file = Path.Combine(dir, "贴图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                }
                using (Bitmap flat = Flatten())
                {
                    flat.Save(file, ImageFormat.Png);
                }
                _app.ShowBalloon("已保存：" + file, "", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (_anim != null)
            {
                _anim.Stop();
                _anim.Dispose();
                _anim = null;
            }
            _app.UnregisterPin(this);
            _penStroke.Dispose();
            _penBorder.Dispose();
            _brushDot.Dispose();
            if (_img != null)
            {
                _img.Dispose();
                _img = null;
            }
        }
    }
}
