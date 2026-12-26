using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickWallpapers
{
    /// <summary>
    /// 首页唯一的操作入口。整张卡片可点击、可聚焦、可接收拖拽文件；
    /// 方框加号图标与“上传图片”文字按 MD3 的层级和留白排布。
    /// </summary>
    public sealed class UploadZone : Control
    {
        private float hoverProgress;
        private float hoverTarget;
        private float pressProgress;
        private float pressTarget;
        private float dragProgress;
        private float dragTarget;
        private float rippleProgress = 1f;
        private PointF rippleCenter = PointF.Empty;
        private readonly Timer animator;
        private DateTime lastTick = DateTime.UtcNow;

        public event EventHandler<string[]> FilesDropped;

        public UploadZone()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AllowDrop = true;
            Cursor = Cursors.Hand;
            BackColor = UiTheme.Surface;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "上传图片";
            AccessibleDescription = "点击浏览文件，或将图片拖拽到这里。支持 JPG、PNG、BMP、WebP，最大 100 MB。";
            animator = new Timer();
            animator.Interval = 15;
            animator.Tick += AnimatorTick;
        }

        /// <summary>供键盘/无障碍默认操作和自动化测试调用，等价于用鼠标点击整张上传卡片。</summary>
        public void PerformClick()
        {
            if (!Enabled) return;
            OnClick(EventArgs.Empty);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new UploadZoneAccessibleObject(this);
        }

        private sealed class UploadZoneAccessibleObject : ControlAccessibleObject
        {
            private readonly UploadZone owner;

            public UploadZoneAccessibleObject(UploadZone owner) : base(owner) { this.owner = owner; }

            public override string DefaultAction { get { return "打开文件选择"; } }

            public override void DoDefaultAction() { owner.PerformClick(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float scale = Math.Max(1f, g.DpiX / 96f);
            g.ScaleTransform(scale, scale);
            float w = Width / scale, h = Height / scale;
            if (w <= 0 || h <= 0) return;

            RectangleF card = new RectangleF(10f, 8f, w - 20f, h - 24f);
            float radius = 28f;
            float active = Math.Max(dragProgress, pressProgress * 0.65f);
            int elevation = 2 + (int)Math.Round(hoverProgress * 2f + active * 2f);
            UiDrawing.DrawShadow(g, RectangleF.Inflate(card, -1f, -2f), radius, elevation, 26 + (int)(active * 16f));

            Color cardColor = Blend(UiTheme.SurfaceContainerLowest, UiTheme.PrimaryContainer, active);
            UiDrawing.FillRoundRect(g, card, radius, cardColor);

            // 悬停/按下/拖拽状态层。
            if (dragProgress > 0.001f)
                UiDrawing.FillRoundRect(g, card, radius, UiTheme.Alpha(UiTheme.Primary, (int)(dragProgress * 18f)));
            if (hoverProgress > 0.001f)
                UiDrawing.FillRoundRect(g, card, radius, UiTheme.Alpha(UiTheme.Primary, (int)(hoverProgress * 10f)));
            if (pressProgress > 0.001f)
                UiDrawing.FillRoundRect(g, card, radius, UiTheme.Alpha(UiTheme.Primary, (int)(pressProgress * 10f)));

            using (GraphicsPath outlinePath = UiDrawing.RoundedRect(RectangleF.Inflate(card, -0.5f, -0.5f), radius + 0.5f))
            using (Pen outline = new Pen(UiTheme.Alpha(Blend(UiTheme.OutlineVariant, UiTheme.Primary, Math.Max(hoverProgress, dragProgress)), 255), 1.6f + dragProgress * 0.4f))
            {
                outline.DashStyle = DashStyle.Custom;
                outline.DashPattern = new float[] { 3.8f, 3.6f };
                outline.DashCap = DashCap.Round;
                outline.LineJoin = LineJoin.Round;
                g.DrawPath(outline, outlinePath);
            }

            // 键盘焦点环。
            if (Focused)
                UiDrawing.DrawRoundRect(g, RectangleF.Inflate(card, 4f, 4f), radius + 4f, UiTheme.Alpha(UiTheme.Primary, 170), 2f);

            float contentHeight = 238f;
            float top = card.Y + Math.Max(24f, (card.Height - contentHeight) / 2f - 2f);
            RectangleF tile = new RectangleF((w - 112f) / 2f, top, 112f, 112f);
            Color tileColor = Blend(UiTheme.PrimaryContainer, UiTheme.Primary, active);
            UiDrawing.FillRoundRect(g, tile, 34f, tileColor);
            using (GraphicsPath tilePath = UiDrawing.RoundedRect(tile, 34f))
            using (Pen highlight = new Pen(UiTheme.Alpha(Color.White, (int)(18f + active * 18f)), 1f))
            {
                g.DrawPath(highlight, tilePath);
            }

            Color iconColor = Blend(UiTheme.OnPrimaryContainer, UiTheme.OnPrimary, active);
            Color titleColor = Blend(UiTheme.OnSurface, UiTheme.OnPrimaryContainer, active);
            Color bodyColor = Blend(UiTheme.OnSurfaceVariant, UiTheme.OnPrimaryContainer, active);
            RectangleF iconRect = new RectangleF(tile.X + 23f, tile.Y + 23f, 66f, 66f);
            UiDrawing.DrawIcon(g, UiIcon.AddBox, iconRect, iconColor, 1.9f);

            // 涟漪跟随点击位置，扩散范围裁剪在卡片圆角内。
            if (rippleProgress < 1f)
            {
                float maxRadius = (float)Math.Sqrt(w * w + h * h);
                float r = maxRadius * EaseOut(rippleProgress);
                using (GraphicsPath clip = UiDrawing.RoundedRect(card, radius))
                {
                    GraphicsState state = g.Save();
                    try
                    {
                        g.SetClip(clip, CombineMode.Intersect);
                        using (SolidBrush brush = new SolidBrush(UiTheme.Alpha(UiTheme.Primary, (int)((1f - rippleProgress) * 35f))))
                            g.FillEllipse(brush, rippleCenter.X - r, rippleCenter.Y - r, r * 2f, r * 2f);
                    }
                    finally { g.Restore(state); }
                }
            }

            Font titleFont = UiTheme.Font(22f, FontStyle.Bold);
            Font bodyFont = UiTheme.Font(14.5f, FontStyle.Regular);
            Font metaFont = UiTheme.Font(12.5f, FontStyle.Regular);
            float titleTop = tile.Bottom + 19f;
            RectangleF titleRect = new RectangleF(card.X + 24f, titleTop, card.Width - 48f, 34f);
            UiDrawing.DrawText(g, "上传图片", titleFont, titleColor, titleRect, TextAnchor.Center, false, false);

            string body = dragProgress > 0.35f ? "松开鼠标，导入这张图片" : "点击浏览，或将图片拖拽到这里";
            RectangleF bodyRect = new RectangleF(card.X + 24f, titleTop + 38f, card.Width - 48f, 24f);
            UiDrawing.DrawText(g, body, bodyFont, bodyColor, bodyRect, TextAnchor.Center, false, false);

            string meta = "支持 JPG · PNG · BMP · WebP    |    最大 100 MB";
            RectangleF metaRect = new RectangleF(card.X + 24f, titleTop + 74f, card.Width - 48f, 20f);
            using (SolidBrush metaBrush = new SolidBrush(UiTheme.Alpha(bodyColor, 205)))
            {
                StringFormat sf = new StringFormat(StringFormat.GenericTypographic);
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                g.DrawString(meta, metaFont, metaBrush, metaRect, sf);
                sf.Dispose();
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hoverTarget = 1f;
            StartAnimation();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverTarget = 0f;
            pressTarget = 0f;
            StartAnimation();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left)
            {
                pressTarget = 1f;
                float scale = 1f;
                using (Graphics g = CreateGraphics())
                {
                    scale = Math.Max(1f, g.DpiX / 96f);
                }
                rippleCenter = new PointF(e.X / scale, e.Y / scale);
                rippleProgress = 0f;
                StartAnimation();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressTarget = 0f;
            StartAnimation();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                pressTarget = 1f;
                StartAnimation();
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            pressTarget = 0f;
            StartAnimation();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnDragEnter(DragEventArgs drgevent)
        {
            base.OnDragEnter(drgevent);
            if (drgevent.Data != null && drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                drgevent.Effect = DragDropEffects.Copy;
                dragTarget = 1f;
                StartAnimation();
            }
            else
            {
                drgevent.Effect = DragDropEffects.None;
            }
        }

        protected override void OnDragOver(DragEventArgs drgevent)
        {
            base.OnDragOver(drgevent);
            if (drgevent.Data != null && drgevent.Data.GetDataPresent(DataFormats.FileDrop))
            {
                drgevent.Effect = DragDropEffects.Copy;
                if (dragTarget < 1f) { dragTarget = 1f; StartAnimation(); }
            }
            else drgevent.Effect = DragDropEffects.None;
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            dragTarget = 0f;
            StartAnimation();
        }

        protected override void OnDragDrop(DragEventArgs drgevent)
        {
            base.OnDragDrop(drgevent);
            dragTarget = 0f;
            StartAnimation();
            if (drgevent.Data == null || !drgevent.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = drgevent.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            EventHandler<string[]> handler = FilesDropped;
            if (handler != null) handler(this, files);
        }

        private void StartAnimation()
        {
            lastTick = DateTime.UtcNow;
            if (!animator.Enabled) animator.Start();
        }

        private void AnimatorTick(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            float dt = (float)Math.Min(0.05, (now - lastTick).TotalSeconds);
            lastTick = now;
            hoverProgress = MoveToward(hoverProgress, hoverTarget, dt * 8f);
            pressProgress = MoveToward(pressProgress, pressTarget, dt * 11f);
            dragProgress = MoveToward(dragProgress, dragTarget, dt * 11f);
            if (rippleProgress < 1f) rippleProgress = Math.Min(1f, rippleProgress + dt / 0.48f);
            Invalidate();
            if (Math.Abs(hoverProgress - hoverTarget) < 0.01f &&
                Math.Abs(pressProgress - pressTarget) < 0.01f &&
                Math.Abs(dragProgress - dragTarget) < 0.01f &&
                rippleProgress >= 1f)
            {
                hoverProgress = hoverTarget; pressProgress = pressTarget; dragProgress = dragTarget;
                animator.Stop();
            }
        }

        private static float MoveToward(float current, float target, float step)
        {
            if (current < target) return Math.Min(target, current + step);
            if (current > target) return Math.Max(target, current - step);
            return target;
        }

        private static float EaseOut(float v)
        {
            float inv = 1f - v;
            return 1f - inv * inv * inv;
        }

        private static Color Blend(Color from, Color to, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)Math.Round(from.A + (to.A - from.A) * t),
                (int)Math.Round(from.R + (to.R - from.R) * t),
                (int)Math.Round(from.G + (to.G - from.G) * t),
                (int)Math.Round(from.B + (to.B - from.B) * t));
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
