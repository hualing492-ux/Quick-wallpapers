using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickWallpapers
{
    /// <summary>
    /// 读取图片、压缩与生成脚本期间的阻塞式遮罩。既不冻结界面，也阻止重复点击。
    /// 采用不透明 MD3 scrim 合成色，避免 WinForms 子控件透明叠加造成画面残影。
    /// </summary>
    public sealed class BusyOverlay : Control
    {
        private readonly Timer animator;
        private float angle;
        private string title = "正在处理…";
        private string detail = "请稍候";

        public BusyOverlay()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.FromArgb(0x6B, 0x65, 0x73);
            TabStop = true;
            AccessibleRole = AccessibleRole.Pane;
            AccessibleName = "正在处理";
            animator = new Timer();
            animator.Interval = 15;
            animator.Tick += AnimatorTick;
            Visible = false;
        }

        public string Title
        {
            get { return title; }
            set { title = value ?? string.Empty; AccessibleName = title; Invalidate(); }
        }

        public string Detail
        {
            get { return detail; }
            set { detail = value ?? string.Empty; AccessibleDescription = detail; Invalidate(); }
        }

        public void ShowBusy(string newTitle, string newDetail)
        {
            Title = newTitle;
            Detail = newDetail;
            if (!Visible)
            {
                BringToFront();
                Visible = true;
            }
            BringToFront();
            Focus();
        }

        public void HideBusy()
        {
            if (Visible) Visible = false;
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (animator == null) return;
            if (Visible)
            {
                angle = 0f;
                animator.Start();
                BringToFront();
            }
            else
            {
                animator.Stop();
            }
        }

        private void AnimatorTick(object sender, EventArgs e)
        {
            angle = (angle + 5.5f) % 360f;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(BackColor);
            float scale = Math.Max(1f, g.DpiX / 96f);
            g.ScaleTransform(scale, scale);
            float w = Width / scale, h = Height / scale;
            if (w <= 0 || h <= 0) return;

            float cardW = Math.Min(390f, w - 48f);
            float cardH = 184f;
            RectangleF card = new RectangleF((w - cardW) / 2f, (h - cardH) / 2f, cardW, cardH);
            UiDrawing.DrawShadow(g, card, 28f, 7, 44);
            UiDrawing.FillRoundRect(g, card, 28f, UiTheme.SurfaceContainerHigh);

            // MD3 圆形进度指示器。
            float spinnerSize = 38f;
            RectangleF spinner = new RectangleF((w - spinnerSize) / 2f, card.Y + 27f, spinnerSize, spinnerSize);
            using (Pen track = new Pen(UiTheme.Alpha(UiTheme.Primary, 38), 4f))
            using (Pen arc = new Pen(UiTheme.Primary, 4f))
            {
                track.StartCap = LineCap.Round;
                arc.StartCap = LineCap.Round;
                arc.EndCap = LineCap.Round;
                g.DrawEllipse(track, spinner);
                g.DrawArc(arc, spinner, angle, 112f);
            }

            RectangleF titleRect = new RectangleF(card.X + 28f, card.Y + 80f, card.Width - 56f, 32f);
            UiDrawing.DrawText(g, Title, UiTheme.Font(19f, FontStyle.Bold), UiTheme.OnSurface, titleRect, TextAnchor.Center, false, false);
            RectangleF detailRect = new RectangleF(card.X + 24f, card.Y + 114f, card.Width - 48f, 40f);
            UiDrawing.DrawText(g, Detail, UiTheme.Font(13.5f, FontStyle.Regular), UiTheme.OnSurfaceVariant, detailRect, TextAnchor.Center, true, false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animator.Stop();
                animator.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
