using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace QuickScreenshot
{
    /// <summary>全屏截图遮罩 + 鼠标拖选 + 工具栏 + 画笔标注</summary>
    internal class CaptureForm : Form
    {
        private AppContext _app;
        private Bitmap _screen;      // 截取的全屏画面
        private Point _start;        // 拖动起点
        private Rectangle _sel;      // 当前选区（窗体客户区坐标）
        private bool _dragging;
        private ToolForm _toolbar;

        // 画笔：命令记录（只存点，不存位图快照，内存占用极小）
        // 已完成笔画直接存 Point[]，避免每次重绘都 ToArray 产生垃圾
        private readonly List<Point[]> _strokes = new List<Point[]>();
        private List<Point> _currentStroke;
        private bool _drawMode;
        private static readonly Color PEN_COLOR = Color.FromArgb(229, 57, 53);   // 红
        private const float PEN_WIDTH = 3f;

        // 重绘热路径复用的 GDI 对象（每帧 new 会产生大量临时对象和 GDI 句柄开销）
        private readonly Pen _penStroke = new Pen(PEN_COLOR, PEN_WIDTH);
        private readonly Pen _penBorder = new Pen(Color.FromArgb(24, 101, 214), 1.5f);
        private readonly Pen _penHandle = new Pen(Color.FromArgb(24, 101, 214), 1f);
        private readonly SolidBrush _brushMask = new SolidBrush(Color.FromArgb(80, 0, 0, 0));
        private readonly SolidBrush _brushLabel = new SolidBrush(Color.FromArgb(24, 101, 214));
        private readonly SolidBrush _brushHandle = new SolidBrush(Color.White);
        private readonly Font _fontTip = new Font("Microsoft YaHei UI", 9f);
        private string _tipText = "";
        private Size _tipSize = Size.Empty;

        // 选区边缘拖动调整（类似 QQ 截图：四边四角都能拖）
        [Flags]
        private enum SelEdge { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }
        private const int GRAB = 6;          // 边缘热区宽度
        private bool _resizingSel;
        private SelEdge _resizeEdge = SelEdge.None;
        private Rectangle _resizeStartSel;

        public CaptureForm(AppContext app)
        {
            _app = app;
            // 画笔端点圆头，构造时设置一次，重绘时直接复用
            _penStroke.StartCap = LineCap.Round;
            _penStroke.EndCap = LineCap.Round;
            _penStroke.LineJoin = LineJoin.Round;

            Rectangle vs = SystemInformation.VirtualScreen;
            // 截屏位图不含 alpha，用 32bppRgb：blit 时无需 alpha 混合，绘制更快
            _screen = new Bitmap(vs.Width, vs.Height, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(_screen))
            {
                g.CopyFromScreen(vs.X, vs.Y, 0, 0, vs.Size);
            }

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            Cursor = Cursors.Cross;
            StartPosition = FormStartPosition.Manual;
            Location = vs.Location;
            Size = vs.Size;
            DoubleBuffered = true;
            KeyPreview = true;

            MouseDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseUp += OnMouseUp;
            KeyDown += OnFormKeyDown;
        }

        // ---------- 鼠标选区 ----------

        private void OnMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_drawMode)
                {
                    // 先判边缘：靠近选区四边/四角时开始调整截图范围
                    SelEdge edge = HitEdge(e.Location);
                    if (edge != SelEdge.None)
                    {
                        _resizingSel = true;
                        _resizeEdge = edge;
                        _resizeStartSel = _sel;
                        UpdateCursorFor(e.Location);
                        Capture = true;
                        return;
                    }
                    // 只在图片（选区）内才能落笔，图片外不画
                    if (!_sel.Contains(e.Location)) return;
                    _currentStroke = new List<Point>();
                    _currentStroke.Add(ClampToSel(e.Location));
                    Invalidate();
                    return;
                }
                _dragging = true;
                _start = e.Location;
                _sel = new Rectangle(e.Location, new Size(0, 0));
                Invalidate();
            }
        }

        /// <summary>把点限制在选区（图片）范围内，避免画到图片外</summary>
        private Point ClampToSel(Point p)
        {
            if (_sel.Width <= 0 || _sel.Height <= 0) return p;
            int x = Math.Max(_sel.Left, Math.Min(p.X, _sel.Right - 1));
            int y = Math.Max(_sel.Top, Math.Min(p.Y, _sel.Bottom - 1));
            return new Point(x, y);
        }

        // ---------- 选区四边/四角拖动调整 ----------

        private const int MIN_SEL = 12;   // 选区最小边长

        /// <summary>边缘热区宽度：小选区自动收窄，保证中间还能画线</summary>
        private int GrabWidth
        {
            get
            {
                int m = Math.Min(_sel.Width, _sel.Height) / 3;
                return Math.Max(4, Math.Min(GRAB, m));
            }
        }

        private SelEdge HitEdge(Point p)
        {
            if (_sel.Width <= 0 || _sel.Height <= 0) return SelEdge.None;
            int gw = GrabWidth;
            Rectangle outer = _sel;
            outer.Inflate(gw, gw);
            if (!outer.Contains(p)) return SelEdge.None;
            Rectangle inner = _sel;
            inner.Inflate(-gw, -gw);
            if (inner.Width > 0 && inner.Height > 0 && inner.Contains(p)) return SelEdge.None;

            SelEdge edge = SelEdge.None;
            if (Math.Abs(p.X - _sel.Left) <= gw) edge |= SelEdge.Left;
            if (Math.Abs(p.X - (_sel.Right - 1)) <= gw) edge |= SelEdge.Right;
            if (Math.Abs(p.Y - _sel.Top) <= gw) edge |= SelEdge.Top;
            if (Math.Abs(p.Y - (_sel.Bottom - 1)) <= gw) edge |= SelEdge.Bottom;
            return edge;
        }

        private void UpdateCursorFor(Point p)
        {
            SelEdge edge = HitEdge(p);
            Cursor c;
            if (edge == SelEdge.None)
            {
                c = _sel.Contains(p) ? Cursors.Cross : Cursors.Default;
            }
            else if (edge == (SelEdge.Left | SelEdge.Top) || edge == (SelEdge.Right | SelEdge.Bottom))
            {
                c = Cursors.SizeNWSE;
            }
            else if (edge == (SelEdge.Right | SelEdge.Top) || edge == (SelEdge.Left | SelEdge.Bottom))
            {
                c = Cursors.SizeNESW;
            }
            else if ((edge & (SelEdge.Left | SelEdge.Right)) != 0)
            {
                c = Cursors.SizeWE;
            }
            else
            {
                c = Cursors.SizeNS;
            }
            if (Cursor != c) Cursor = c;
        }

        /// <summary>新点会改变上一段曲线，重绘相关控制点及曲线可能经过的区域。</summary>
        private void InvalidateStroke(Point beforePrevious, Point previous, Point from, Point to)
        {
            int left = Math.Min(beforePrevious.X, Math.Min(previous.X, Math.Min(from.X, to.X)));
            int top = Math.Min(beforePrevious.Y, Math.Min(previous.Y, Math.Min(from.Y, to.Y)));
            int right = Math.Max(beforePrevious.X, Math.Max(previous.X, Math.Max(from.X, to.X)));
            int bottom = Math.Max(beforePrevious.Y, Math.Max(previous.Y, Math.Max(from.Y, to.Y)));
            // 曲线可能稍微超出控制点范围；预留空间以清掉上一帧的边缘。
            int pad = (int)Math.Ceiling(PEN_WIDTH) + 4 + Math.Max(right - left, bottom - top) / 2;
            int x = left - pad;
            int y = top - pad;
            int w = right - left + pad * 2;
            int h = bottom - top + pad * 2;
            Invalidate(Rectangle.Intersect(ClientRectangle, new Rectangle(x, y, w, h)));
        }

        /// <summary>选区四边四角的手柄（不参与截图结果，仅屏幕提示）</summary>
        private void DrawHandles(Graphics g, Rectangle sel)
        {
            const int HS = 6;
            int[] xs = new int[] { sel.Left, sel.Left + sel.Width / 2, sel.Right - 1 };
            int[] ys = new int[] { sel.Top, sel.Top + sel.Height / 2, sel.Bottom - 1 };
            for (int i = 0; i < 3; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    if (i == 1 && j == 1) continue;   // 中心不画
                    Rectangle h = new Rectangle(xs[i] - HS / 2, ys[j] - HS / 2, HS, HS);
                    g.FillRectangle(_brushHandle, h);
                    g.DrawRectangle(_penHandle, h);
                }
            }
        }

        private void DoResizeSel(Point p)
        {
            p.X = Math.Max(0, Math.Min(p.X, ClientSize.Width - 1));
            p.Y = Math.Max(0, Math.Min(p.Y, ClientSize.Height - 1));

            Rectangle s = _resizeStartSel;
            int left = s.Left;
            int top = s.Top;
            int right = s.Right;
            int bottom = s.Bottom;

            if ((_resizeEdge & SelEdge.Left) != 0) left = p.X;
            if ((_resizeEdge & SelEdge.Right) != 0) right = p.X + 1;
            if ((_resizeEdge & SelEdge.Top) != 0) top = p.Y;
            if ((_resizeEdge & SelEdge.Bottom) != 0) bottom = p.Y + 1;

            // 不允许拖成负尺寸
            if (right - left < MIN_SEL)
            {
                if ((_resizeEdge & SelEdge.Left) != 0) left = right - MIN_SEL;
                else right = left + MIN_SEL;
            }
            if (bottom - top < MIN_SEL)
            {
                if ((_resizeEdge & SelEdge.Top) != 0) top = bottom - MIN_SEL;
                else bottom = top + MIN_SEL;
            }

            left = Math.Max(0, left);
            top = Math.Max(0, top);
            right = Math.Min(ClientSize.Width, right);
            bottom = Math.Min(ClientSize.Height, bottom);

            Rectangle nr = Rectangle.FromLTRB(left, top, right, bottom);
            if (nr.Width < MIN_SEL || nr.Height < MIN_SEL) return;
            _sel = nr;
            if (_toolbar != null) _toolbar.SetSelection(_sel);
            Invalidate();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (_drawMode)
            {
                if (_resizingSel)
                {
                    DoResizeSel(e.Location);
                    return;
                }
                if (_currentStroke != null)
                {
                    Point pt = ClampToSel(e.Location);
                    Point last = _currentStroke[_currentStroke.Count - 1];
                    if (Math.Abs(pt.X - last.X) + Math.Abs(pt.Y - last.Y) > 3)
                    {
                        Point previous = _currentStroke.Count > 1 ? _currentStroke[_currentStroke.Count - 2] : last;
                        Point beforePrevious = _currentStroke.Count > 2 ? _currentStroke[_currentStroke.Count - 3] : previous;
                        _currentStroke.Add(pt);
                        InvalidateStroke(beforePrevious, previous, last, pt);
                    }
                    return;
                }
                UpdateCursorFor(e.Location);
                return;
            }
            if (!_dragging) return;
            int x = Math.Min(_start.X, e.X);
            int y = Math.Min(_start.Y, e.Y);
            int w = Math.Abs(e.X - _start.X);
            int h = Math.Abs(e.Y - _start.Y);
            _sel = new Rectangle(x, y, w, h);
            Invalidate();
        }

        private void OnMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
            {
                if (_drawMode)   // 画模式下右键 = 清空所有画笔
                {
                    _strokes.Clear();
                    _currentStroke = null;
                    Invalidate();
                    return;
                }
                CancelAll();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (_drawMode)
            {
                if (_resizingSel)
                {
                    _resizingSel = false;
                    _resizeEdge = SelEdge.None;
                    Capture = false;
                    if (_toolbar != null) _toolbar.SetSelection(_sel);
                    UpdateCursorFor(e.Location);
                    Invalidate();
                    return;
                }
                if (_currentStroke != null && _currentStroke.Count > 1) _strokes.Add(_currentStroke.ToArray());
                _currentStroke = null;
                Invalidate();
                return;
            }
            _dragging = false;
            if (_sel.Width < 6 || _sel.Height < 6)
            {
                _sel = new Rectangle();
                Invalidate();
                return;
            }
            ShowToolbar();
        }

        /// <summary>把工具栏强制拉回最前（子控件被 OnPaint 重绘覆盖时保持可见）</summary>
        private void KeepToolbarVisible()
        {
            if (_toolbar != null)
                _toolbar.BringToFront();
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (_drawMode) KeepToolbarVisible();
        }

        private void ShowToolbar()
        {
            if (_drawMode) return;   // 画模式下绝不重建工具栏，保证一直显示
            if (_toolbar != null)
            {
                Controls.Remove(_toolbar);
                _toolbar.Dispose();
                _toolbar = null;
            }
            // 工具栏作为截图窗的子控件：子控件外的点击永远属于截图窗，画线的按下事件不会被吞
            _toolbar = new ToolForm(this, _sel);
            Controls.Add(_toolbar);
            _toolbar.BringToFront();
            // 选区松手自动进入画模式：不需要任何开关，直接就能画
            _drawMode = true;
            Cursor = Cursors.Cross;
        }

        private void OnFormKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) CancelAll();
            else if (e.KeyCode == Keys.Enter) CopySel();
            else if (e.KeyCode == Keys.Z && e.Control) UndoStroke();
            else if (e.KeyCode == Keys.S && e.Control) SaveSel();
            else if (e.KeyCode == Keys.P && e.Control) PinSel();
        }

        private void UndoStroke()
        {
            if (!_drawMode || _strokes.Count == 0) return;
            _strokes.RemoveAt(_strokes.Count - 1);
            Invalidate();
        }

        // ---------- 绘制 ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.DrawImage(_screen, 0, 0);
            // 画笔线条严格裁剪在选区（图片）内，绝不画到图片外
            if (_sel.Width > 0 && _sel.Height > 0)
            {
                Region oldClip = g.Clip;
                g.SetClip(_sel, CombineMode.Intersect);
                DrawStrokes(g, Point.Empty, true);
                g.Clip = oldClip;
                oldClip.Dispose();
            }
            else
            {
                DrawStrokes(g, Point.Empty, true);
            }
            if (_sel.Width > 0 && _sel.Height > 0)
            {
                Rectangle sel = _sel;
                Rectangle client = ClientRectangle;
                g.FillRectangle(_brushMask, 0, 0, client.Width, sel.Top);
                g.FillRectangle(_brushMask, 0, sel.Bottom, client.Width, client.Height - sel.Bottom);
                g.FillRectangle(_brushMask, 0, sel.Top, sel.Left, sel.Height);
                g.FillRectangle(_brushMask, sel.Right, sel.Top, client.Width - sel.Right, sel.Height);

                g.DrawRectangle(_penBorder, sel);
                // 选区确定后画 8 个手柄，提示四边四角可以拖动调整
                if (_drawMode) DrawHandles(g, sel);

                string tip = sel.Width + " x " + sel.Height;
                if (!String.Equals(tip, _tipText))   // 只在尺寸变化时重新测量，避免每帧测文本
                {
                    _tipText = tip;
                    _tipSize = TextRenderer.MeasureText(tip, _fontTip);
                }
                Size ts = _tipSize;
                Rectangle tr = new Rectangle(sel.X, sel.Y - ts.Height - 6, ts.Width + 10, ts.Height + 4);
                if (tr.Y < 0) tr.Y = sel.Bottom + 6;
                g.FillRectangle(_brushLabel, tr);
                TextRenderer.DrawText(g, tip, _fontTip, tr, Color.White,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
            base.OnPaint(e);
        }

        // ---------- 结果处理 ----------

        /// <summary>预览和导出使用同一套平滑曲线，已完成的笔画直接复用点数组。</summary>
        private void DrawStrokes(Graphics g, Point offset, bool includeCurrent)
        {
            if (_strokes.Count == 0 && (!includeCurrent || _currentStroke == null || _currentStroke.Count < 2)) return;
            GraphicsState state = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (!offset.IsEmpty) g.TranslateTransform(offset.X, offset.Y);
                for (int i = 0; i < _strokes.Count; i++)
                    DrawStroke(g, _strokes[i]);
                if (includeCurrent && _currentStroke != null && _currentStroke.Count > 1)
                    DrawStroke(g, _currentStroke.ToArray());
            }
            finally
            {
                g.Restore(state);
            }
        }

        private void DrawStroke(Graphics g, Point[] points)
        {
            if (points.Length == 2) g.DrawLines(_penStroke, points);
            else if (points.Length > 2) g.DrawCurve(_penStroke, points, 0.3f);
        }

        public Bitmap Crop()
        {
            if (_sel.Width < 1 || _sel.Height < 1) return null;
            Bitmap bmp = new Bitmap(_sel.Width, _sel.Height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.DrawImage(_screen, new Rectangle(0, 0, _sel.Width, _sel.Height), _sel, GraphicsUnit.Pixel);
                DrawStrokes(g, new Point(-_sel.X, -_sel.Y), false);
            }
            return bmp;
        }

        /// <summary>对号：复制到剪贴板</summary>
        public void CopySel()
        {
            Bitmap bmp = Crop();
            if (bmp == null) return;
            try
            {
                Clipboard.SetImage(bmp);
                _app.ShowBalloon("已复制到剪贴板", "", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "复制失败：" + ex.Message);
            }
            bmp.Dispose();
            CloseAll();
        }

        /// <summary>保存到指定位置</summary>
        public void SaveSel()
        {
            Bitmap bmp = Crop();
            if (bmp == null) return;
            try
            {
                string file;
                string dir = Config.SavePath;
                if (String.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                {
                    SaveFileDialog dlg = new SaveFileDialog();
                    dlg.Title = "保存截图";
                    dlg.Filter = "PNG 图片 (*.png)|*.png";
                    dlg.FileName = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
                    if (dlg.ShowDialog(this) != DialogResult.OK) { bmp.Dispose(); return; }
                    file = dlg.FileName;
                }
                else
                {
                    file = Path.Combine(dir, "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
                }
                bmp.Save(file, ImageFormat.Png);
                _app.ShowBalloon("已保存：" + file, "", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "保存失败：" + ex.Message);
            }
            bmp.Dispose();
            CloseAll();
        }

        /// <summary>钉在桌面：贴图窗口</summary>
        public void PinSel()
        {
            Bitmap bmp = Crop();
            if (bmp == null) return;
            PinForm p = new PinForm(_app, bmp);   // 图片所有权转给 PinForm
            p.Show();
            CloseAll();
        }

        public void CancelAll()
        {
            CloseAll();
        }

        public void CloseAll()
        {
            if (_toolbar != null)
            {
                Controls.Remove(_toolbar);
                _toolbar.Dispose();
                _toolbar = null;
            }
            if (!IsDisposed) Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (_screen != null)
            {
                _screen.Dispose();
                _screen = null;
            }
            // 释放复用的 GDI 对象
            _penStroke.Dispose();
            _penBorder.Dispose();
            _penHandle.Dispose();
            _brushMask.Dispose();
            _brushLabel.Dispose();
            _brushHandle.Dispose();
            _fontTip.Dispose();
        }
    }
}
