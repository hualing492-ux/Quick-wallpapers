using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickWallpapers
{
    public enum SnackbarKind
    {
        Info,
        Success,
        Error
    }

    /// <summary>MD3 Snackbar：底部居中、圆角反色、自动消失，用于展示校验/保存/权限等反馈。</summary>
    public sealed class M3Snackbar : Control
    {
        private readonly Timer animator;
        private DateTime phaseStart;
        private int durationMs = 4200;
        private string message = string.Empty;
        private SnackbarKind kind = SnackbarKind.Info;
        private int phase = 0; // 0 隐藏，1 进入，2 停留，3 退出
        private float offsetPx;
        private float maxBoxWidth = 640f;
        private float bottomInsetLogical = 18f;
        private Timer hideTimer;
        private const int EnterMs = 220;
        private const int ExitMs = 180;

        public M3Snackbar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Surface;
            Visible = false;
            TabStop = false;
            AccessibleRole = AccessibleRole.Alert;
            animator = new Timer();
            animator.Interval = 15;
            animator.Tick += AnimatorTick;
            hideTimer = new Timer();
            hideTimer.Tick += HideTimerTick;
        }

        public SnackbarKind Kind { get { return kind; } }
        public string Message { get { return message; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // 提示条只负责显示，不拦截鼠标：即使短暂覆盖到底部按钮，点击也会穿透。
                cp.ExStyle |= 0x20; // WS_EX_TRANSPARENT
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // WM_NCHITTEST -> HTTRANSPARENT：提示条显示期间点击会落到下面的按钮/窗口。
            if (m.Msg == 0x0084)
            {
                m.Result = (IntPtr)(-1);
                return;
            }
            base.WndProc(ref m);
        }

        public void Present(string text, SnackbarKind snackKind, int showMs)
        {
            message = text ?? string.Empty;
            kind = snackKind;
            durationMs = Math.Max(1800, showMs);
            AccessibleName = message;
            AccessibleDescription = kind == SnackbarKind.Error ? "错误提示" : (kind == SnackbarKind.Success ? "成功提示" : "提示");
            ComputeLayout();
            phase = 1;
            phaseStart = DateTime.UtcNow;
            offsetPx = 18f * GetScale();
            ApplyPosition();
            Visible = true;
            BringToFront();
            animator.Start();
            hideTimer.Stop();
        }

        public void Relayout()
        {
            if (!Visible) return;
            ComputeLayout();
            ApplyPosition();
            Invalidate();
        }

        /// <summary>设置 Snackbar 距父容器底部的逻辑像素，预览页用于避开底部主操作按钮。</summary>
        public void SetBottomInset(float logicalPixels)
        {
            bottomInsetLogical = Math.Max(8f, logicalPixels);
            if (Visible) ApplyPosition();
        }

        public void Dismiss()
        {
            if (!Visible) return;
            hideTimer.Stop();
            if (phase != 3)
            {
                phase = 3;
                phaseStart = DateTime.UtcNow;
                animator.Start();
            }
        }

        private void HideTimerTick(object sender, EventArgs e)
        {
            hideTimer.Stop();
            Dismiss();
        }

        private float GetScale()
        {
            using (Graphics g = CreateGraphics()) return Math.Max(1f, g.DpiX / 96f);
        }

        private void ComputeLayout()
        {
            float scale = GetScale();
            Control parent = Parent;
            int parentW = parent == null ? Screen.PrimaryScreen.WorkingArea.Width : parent.ClientSize.Width;
            float maxLogical = Math.Min(660f, Math.Max(280f, parentW / scale - 32f));
            float fontPx = 13.5f;
            Font font = UiTheme.Font(fontPx, FontStyle.Regular);
            float sidePad = 20f;
            float iconSize = 20f;
            float iconGap = 10f;
            float maxTextW = maxLogical - sidePad * 2f - iconSize - iconGap;
            SizeF measured;
            using (Graphics g = CreateGraphics())
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.FormatFlags &= ~StringFormatFlags.NoWrap;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                measured = g.MeasureString(message, font, new SizeF(maxTextW, 300f), sf);
            }
            float boxLogicalW = Math.Min(maxLogical, Math.Max(176f, measured.Width + sidePad * 2f + iconSize + iconGap + 2f));
            // 对接近上限的多行文字使用最大宽度，避免计算宽度与绘制换行不一致。
            if (measured.Height > fontPx * 1.6f) boxLogicalW = maxLogical;
            float boxLogicalH = Math.Max(52f, measured.Height + 22f);
            maxBoxWidth = maxLogical;
            Size = new Size((int)Math.Ceiling(boxLogicalW * scale), (int)Math.Ceiling(boxLogicalH * scale));
            // 用圆角 Region 裁掉矩形四角，避免覆盖到深色预览卡片上时出现一块父背景色方块。
            Region old = Region;
            Region = new Region(UiDrawing.RoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 16f * scale));
            if (old != null) old.Dispose();
        }

        private void ApplyPosition()
        {
            Control parent = Parent;
            if (parent == null) return;
            float scale = GetScale();
            int finalLeft = (int)Math.Round((parent.ClientSize.Width - Width) / 2f);
            int finalTop = parent.ClientSize.Height - Height - (int)Math.Round(bottomInsetLogical * scale);
            Location = new Point(finalLeft, finalTop + (int)Math.Round(offsetPx));
        }

        private void AnimatorTick(object sender, EventArgs e)
        {
            float elapsed = (float)(DateTime.UtcNow - phaseStart).TotalMilliseconds;
            float scale = GetScale();
            if (phase == 1)
            {
                float t = Math.Min(1f, elapsed / EnterMs);
                float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                offsetPx = (1f - eased) * 18f * scale;
                ApplyPosition();
                if (t >= 1f)
                {
                    phase = 2;
                    offsetPx = 0f;
                    ApplyPosition();
                    hideTimer.Interval = durationMs;
                    hideTimer.Start();
                }
            }
            else if (phase == 3)
            {
                float t = Math.Min(1f, elapsed / ExitMs);
                offsetPx = t * 16f * scale;
                ApplyPosition();
                if (t >= 1f)
                {
                    animator.Stop();
                    phase = 0;
                    Visible = false;
                    offsetPx = 0f;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Surface);
            float scale = Math.Max(1f, g.DpiX / 96f);
            g.ScaleTransform(scale, scale);
            float w = Width / scale, h = Height / scale;
            if (w <= 0 || h <= 0) return;

            RectangleF box = new RectangleF(0.75f, 0.75f, w - 1.5f, h - 1.5f);
            UiDrawing.DrawShadow(g, box, 16f, 3, 44);
            UiDrawing.FillRoundRect(g, box, 16f, UiTheme.InverseSurface);

            Color iconColor;
            UiIcon icon;
            if (kind == SnackbarKind.Error)
            {
                icon = UiIcon.Error;
                iconColor = Color.FromArgb(0xFF, 0xB4, 0xAB);
            }
            else if (kind == SnackbarKind.Success)
            {
                icon = UiIcon.CheckCircle;
                iconColor = Color.FromArgb(0x9C, 0xE7, 0xB4);
            }
            else
            {
                icon = UiIcon.Info;
                iconColor = UiTheme.InversePrimary;
            }

            float sidePad = 20f;
            float iconSize = 20f;
            float iconGap = 10f;
            float iconY = (h - iconSize) / 2f;
            UiDrawing.DrawIcon(g, icon, new RectangleF(sidePad, iconY, iconSize, iconSize), iconColor, 2f);
            RectangleF textRect = new RectangleF(sidePad + iconSize + iconGap, 8f, w - sidePad * 2f - iconSize - iconGap, h - 16f);
            UiDrawing.DrawText(g, message, UiTheme.Font(13.5f, FontStyle.Regular), UiTheme.InverseOnSurface, textRect, TextAnchor.Left, true, true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animator.Stop(); animator.Dispose();
                hideTimer.Stop(); hideTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
