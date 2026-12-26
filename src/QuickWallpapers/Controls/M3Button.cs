using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickWallpapers
{
    public enum ButtonVariant
    {
        Filled,
        Tonal,
        Outlined,
        Text
    }

    public enum SegmentPosition
    {
        None,
        Left,
        Right
    }

    /// <summary>
    /// MD3 按钮（Filled / Tonal / Outlined / Text）。自绘状态层、涟漪、焦点环与按压缩放动效，
    /// 同时保留 WinForms Button 的键盘激活与无障碍角色。
    /// </summary>
    public class M3Button : Button
    {
        private ButtonVariant variant = ButtonVariant.Filled;
        private UiIcon icon = UiIcon.AddBox;
        private bool hasIcon = false;
        private SegmentPosition segment = SegmentPosition.None;
        private bool selected = false;
        private float hoverProgress = 0f;
        private float pressProgress = 0f;
        private float hoverTarget = 0f;
        private float pressTarget = 0f;
        private float rippleProgress = 1f;
        private PointF rippleCenter = PointF.Empty;
        private readonly Timer animator;
        private DateTime lastTick = DateTime.UtcNow;

        public M3Button()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            // 按钮只会出现在 Surface 背景上；使用不透明底色可避免 WinForms 透明子控件在
            // 自定义绘制/远程桌面/部分显卡驱动下出现黑块或残影。
            BackColor = UiTheme.Surface;
            TabStop = true;
            Cursor = Cursors.Hand;
            animator = new Timer();
            animator.Interval = 15;
            animator.Tick += AnimatorTick;
        }

        public ButtonVariant Variant
        {
            get { return variant; }
            set { variant = value; Invalidate(); }
        }

        public UiIcon Icon
        {
            get { return icon; }
            set { icon = value; hasIcon = true; Invalidate(); }
        }

        public bool HasIcon
        {
            get { return hasIcon; }
            set { hasIcon = value; Invalidate(); }
        }

        public SegmentPosition Segment
        {
            get { return segment; }
            set { segment = value; Invalidate(); }
        }

        public bool Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            if (!Enabled)
            {
                hoverTarget = 0f;
                pressTarget = 0f;
            }
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (!Enabled) return;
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

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (!Enabled) return;
            if (mevent.Button == MouseButtons.Left)
            {
                pressTarget = 1f;
                float s = GetScale();
                rippleCenter = new PointF(mevent.X / s, mevent.Y / s);
                rippleProgress = 0f;
                StartAnimation();
            }
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            pressTarget = 0f;
            StartAnimation();
        }

        protected override void OnKeyDown(KeyEventArgs kevent)
        {
            base.OnKeyDown(kevent);
            if (!Enabled) return;
            if (kevent.KeyCode == Keys.Space || kevent.KeyCode == Keys.Enter)
            {
                pressTarget = 1f;
                if (rippleProgress >= 1f)
                {
                    float s = GetScale();
                    rippleCenter = new PointF(Width / s / 2f, Height / s / 2f);
                    rippleProgress = 0f;
                }
                StartAnimation();
            }
        }

        protected override void OnKeyUp(KeyEventArgs kevent)
        {
            base.OnKeyUp(kevent);
            pressTarget = 0f;
            StartAnimation();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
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
            hoverProgress = MoveToward(hoverProgress, hoverTarget, dt * 7.5f);
            pressProgress = MoveToward(pressProgress, pressTarget, dt * 11f);
            if (rippleProgress < 1f) rippleProgress = Math.Min(1f, rippleProgress + dt / 0.42f);
            Invalidate();

            if (Math.Abs(hoverProgress - hoverTarget) < 0.01f &&
                Math.Abs(pressProgress - pressTarget) < 0.01f &&
                rippleProgress >= 1f)
            {
                hoverProgress = hoverTarget;
                pressProgress = pressTarget;
                animator.Stop();
            }
        }

        private static float MoveToward(float current, float target, float step)
        {
            if (current < target) return Math.Min(target, current + step);
            if (current > target) return Math.Max(target, current - step);
            return target;
        }

        private float GetScale()
        {
            using (Graphics g = CreateGraphics()) return Math.Max(1f, g.DpiX / 96f);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.Clear(UiTheme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float scale = Math.Max(1f, g.DpiX / 96f);
            SizeF size = new SizeF(Width / scale, Height / scale);
            g.ScaleTransform(scale, scale);
            if (size.Width <= 0 || size.Height <= 0) return;

            if (segment != SegmentPosition.None) { PaintSegment(g, size); return; }

            Color container;
            Color content;
            bool outline = false;
            bool shadow = false;
            if (variant == ButtonVariant.Filled)
            {
                container = UiTheme.Primary; content = UiTheme.OnPrimary; shadow = true;
            }
            else if (variant == ButtonVariant.Tonal)
            {
                container = UiTheme.SecondaryContainer; content = UiTheme.OnSecondaryContainer;
            }
            else if (variant == ButtonVariant.Outlined)
            {
                container = Color.Transparent; content = UiTheme.Primary; outline = true;
            }
            else
            {
                container = Color.Transparent; content = UiTheme.Primary;
            }

            if (!Enabled)
            {
                container = variant == ButtonVariant.Filled || variant == ButtonVariant.Tonal
                    ? UiTheme.Alpha(UiTheme.OnSurface, 12) : Color.Transparent;
                content = UiTheme.Alpha(UiTheme.OnSurface, 38);
            }

            RectangleF full = new RectangleF(0.75f, 0.75f, size.Width - 1.5f, size.Height - 1.5f);
            float radius = full.Height / 2f;
            if (shadow)
            {
                int elevation = pressProgress > 0.2f ? 0 : (hoverProgress > 0.3f ? 3 : 2);
                if (Enabled && elevation > 0)
                    UiDrawing.DrawShadow(g, RectangleF.Inflate(full, -1.5f, -2f), radius, elevation, 34);
            }
            if (container.A > 0) UiDrawing.FillRoundRect(g, full, radius, container);
            if (outline) UiDrawing.DrawRoundRect(g, full, radius, Enabled ? UiTheme.Outline : UiTheme.Alpha(UiTheme.OnSurface, 12), 1f);

            // MD3 state layer：悬停 8%，按下 10%。
            int stateAlpha = (int)Math.Round((hoverProgress * 0.08f + pressProgress * 0.10f) * 255f);
            if (stateAlpha > 0 && Enabled)
            {
                Color stateColor = variant == ButtonVariant.Outlined || variant == ButtonVariant.Text ? UiTheme.Primary : content;
                UiDrawing.FillRoundRect(g, full, radius, UiTheme.Alpha(stateColor, stateAlpha));
            }

            // 涟漪：只在按钮形状范围内扩散并逐渐淡出。
            if (rippleProgress < 1f && Enabled)
            {
                float maxRadius = (float)Math.Sqrt(size.Width * size.Width + size.Height * size.Height);
                float radiusNow = maxRadius * EaseOut(rippleProgress);
                int rippleAlpha = (int)((1f - rippleProgress) * 48f);
                using (GraphicsPath clip = UiDrawing.RoundedRect(full, radius))
                {
                    GraphicsState state = g.Save();
                    try
                    {
                        g.SetClip(clip, CombineMode.Intersect);
                        using (SolidBrush brush = new SolidBrush(UiTheme.Alpha(content, rippleAlpha)))
                        {
                            g.FillEllipse(brush, rippleCenter.X - radiusNow, rippleCenter.Y - radiusNow, radiusNow * 2f, radiusNow * 2f);
                        }
                    }
                    finally { g.Restore(state); }
                }
            }

            if (Focused && Enabled)
            {
                // 焦点环必须绘制在控件自身边界内：WinForms 会裁剪超出控件的像素，
                // 若向外扩张，椭圆两端就只剩几段圆弧残片（v1.0.0 的焦点环 bug）。
                const float focusInset = 2f;
                RectangleF ring = RectangleF.Inflate(full, -focusInset, -focusInset);
                Color focusColor = variant == ButtonVariant.Filled ? UiTheme.OnPrimary : UiTheme.Primary;
                UiDrawing.DrawRoundRect(g, ring, Math.Max(1f, radius - focusInset), UiTheme.Alpha(focusColor, 230), 1.7f);
            }

            Font font = UiTheme.Font(14.5f, FontStyle.Bold);
            string label = Text ?? string.Empty;
            SizeF textSize = g.MeasureString(label, font, 2000, StringFormat.GenericTypographic);
            float iconSize = hasIcon ? 19f : 0f;
            float gap = hasIcon && label.Length > 0 ? 7f : 0f;
            float contentWidth = iconSize + gap + textSize.Width;
            float startX = (size.Width - contentWidth) / 2f;
            if (hasIcon)
            {
                RectangleF iconRect = new RectangleF(startX, (size.Height - iconSize) / 2f - 0.3f, iconSize, iconSize);
                UiDrawing.DrawIcon(g, icon, iconRect, content, 2f);
            }
            if (label.Length > 0)
            {
                RectangleF textRect = new RectangleF(startX + iconSize + gap, 0, textSize.Width + 2f, size.Height - 1f);
                UiDrawing.DrawText(g, label, font, content, textRect, TextAnchor.Left, false, false);
            }
        }

        private void PaintSegment(Graphics g, SizeF size)
        {
            bool isLeft = segment == SegmentPosition.Left;
            RectangleF full = new RectangleF(0.75f, 0.75f, size.Width - 1.5f, size.Height - 1.5f);
            float radius = full.Height / 2f;
            float[] radii = isLeft
                ? new float[] { radius, radius, 0, 0 }
                : new float[] { 0, 0, radius, radius };

            Color background = Selected ? UiTheme.SecondaryContainer : Color.Transparent;
            Color content = !Enabled ? UiTheme.Alpha(UiTheme.OnSurface, 38) : (Selected ? UiTheme.OnSecondaryContainer : UiTheme.OnSurfaceVariant);
            using (GraphicsPath path = PartialRoundedRect(full, radii))
            {
                if (background.A > 0)
                {
                    using (SolidBrush brush = new SolidBrush(background)) g.FillPath(brush, path);
                }
                int stateAlpha = (int)((hoverProgress * 0.08f + pressProgress * 0.10f) * 255f);
                if (stateAlpha > 0 && Enabled)
                {
                    using (SolidBrush brush = new SolidBrush(UiTheme.Alpha(UiTheme.Primary, stateAlpha))) g.FillPath(brush, path);
                }
                using (Pen pen = new Pen(Enabled ? UiTheme.OutlineVariant : UiTheme.Alpha(UiTheme.OnSurface, 12), 1f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, path);
                }
            }
            if (Focused && Enabled)
            {
                // 分段按钮同样在自身范围内绘制焦点环，避免左右两端出现被裁剪的弧线。
                const float focusInset = 2f;
                RectangleF ring = RectangleF.Inflate(full, -focusInset, -focusInset);
                float ringRadius = Math.Max(1f, radius - focusInset);
                using (GraphicsPath ringPath = PartialRoundedRect(ring, isLeft ? new float[] { ringRadius, ringRadius, 0, 0 } : new float[] { 0, 0, ringRadius, ringRadius }))
                using (Pen ringPen = new Pen(UiTheme.Alpha(UiTheme.Primary, 230), 1.7f))
                {
                    g.DrawPath(ringPen, ringPath);
                }
            }

            Font font = UiTheme.Font(13.5f, FontStyle.Bold);
            string label = Text ?? string.Empty;
            SizeF textSize = g.MeasureString(label, font, 2000, StringFormat.GenericTypographic);
            float iconSize = hasIcon ? 17f : 0f;
            float gap = hasIcon ? 6f : 0f;
            float contentWidth = iconSize + gap + textSize.Width;
            float startX = (size.Width - contentWidth) / 2f;
            if (hasIcon)
            {
                // 把图标略向右移，让两段之间的视觉间距更均衡。
                RectangleF iconRect = new RectangleF(startX, (size.Height - iconSize) / 2f, iconSize, iconSize);
                UiDrawing.DrawIcon(g, icon, iconRect, content, 1.9f);
            }
            RectangleF textRect = new RectangleF(startX + iconSize + gap, 0, textSize.Width + 2f, size.Height - 1f);
            UiDrawing.DrawText(g, label, font, content, textRect, TextAnchor.Left, false, false);
        }

        private static GraphicsPath PartialRoundedRect(RectangleF bounds, float[] radii)
        {
            // radii 顺序：左上、右上、右下、左下。
            GraphicsPath path = new GraphicsPath();
            float tl = radii[0], tr = radii[1], br = radii[2], bl = radii[3];
            // 沿轮廓连续绘制，圆角之间的直边用 AddLine 连接，避免路径断裂。
            path.AddLine(bounds.X + tl, bounds.Y, bounds.Right - tr, bounds.Y);
            if (tr > 0) path.AddArc(bounds.Right - tr * 2, bounds.Y, tr * 2, tr * 2, 270, 90);
            path.AddLine(bounds.Right, bounds.Y + tr, bounds.Right, bounds.Bottom - br);
            if (br > 0) path.AddArc(bounds.Right - br * 2, bounds.Bottom - br * 2, br * 2, br * 2, 0, 90);
            path.AddLine(bounds.Right - br, bounds.Bottom, bounds.X + bl, bounds.Bottom);
            if (bl > 0) path.AddArc(bounds.X, bounds.Bottom - bl * 2, bl * 2, bl * 2, 90, 90);
            path.AddLine(bounds.X, bounds.Bottom - bl, bounds.X, bounds.Y + tl);
            if (tl > 0) path.AddArc(bounds.X, bounds.Y, tl * 2, tl * 2, 180, 90);
            path.CloseFigure();
            return path;
        }

        private static float EaseOut(float value)
        {
            float inv = 1f - value;
            return 1f - inv * inv * inv;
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
