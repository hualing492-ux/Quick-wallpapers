using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickWallpapers
{
    /// <summary>
    /// 模式提示卡片。小图模式展示“单文件 BAT”；大图模式展示“BAT + 图片文件”，
    /// 并可用整卡可点击的 MD3 Switch 启用压缩，使大图也变成单文件内嵌模式。
    /// </summary>
    public sealed class ModeCard : Control
    {
        private bool allowCompression;
        private bool compressedFits;
        private bool busy;
        private string compressionSummary = string.Empty;
        private bool checkedState;
        private float checkedVisual;
        private float checkedTarget;
        private float hoverProgress;
        private float hoverTarget;
        private float pressProgress;
        private float pressTarget;
        private float spinAngle;
        private readonly Timer animator;
        private DateTime lastTick = DateTime.UtcNow;

        public event EventHandler CheckedChanged;

        public ModeCard()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.Selectable, true);
            BackColor = UiTheme.Surface;
            TabStop = false;
            AccessibleRole = AccessibleRole.CheckButton;
            AccessibleName = "压缩到 5 MB 以内（推荐）";
            animator = new Timer();
            animator.Interval = 15;
            animator.Tick += AnimatorTick;
            UpdateAccessibleState();
        }

        public bool AllowCompression
        {
            get { return allowCompression; }
            set
            {
                allowCompression = value;
                TabStop = value;
                Cursor = value && !busy ? Cursors.Hand : Cursors.Default;
                if (!value)
                {
                    checkedState = false;
                    checkedVisual = 0f;
                    checkedTarget = 0f;
                }
                UpdateAccessibleState();
                Invalidate();
            }
        }

        /// <summary>压缩后的图片是否已成功压到 5 MB 以内。</summary>
        public bool CompressedFits
        {
            get { return compressedFits; }
            set { compressedFits = value; Invalidate(); }
        }

        /// <summary>压缩结果说明，例如“4.2 MB · 2560 × 1440”。</summary>
        public string CompressionSummary
        {
            get { return compressionSummary ?? string.Empty; }
            set { compressionSummary = value ?? string.Empty; Invalidate(); }
        }

        public bool Busy
        {
            get { return busy; }
            set
            {
                busy = value;
                Cursor = allowCompression && !busy ? Cursors.Hand : Cursors.Default;
                if (busy) StartAnimation();
                UpdateAccessibleState();
                Invalidate();
            }
        }

        public bool Checked
        {
            get { return checkedState; }
            set
            {
                if (checkedState == value) return;
                checkedState = value;
                checkedTarget = value ? 1f : 0f;
                UpdateAccessibleState();
                StartAnimation();
                Invalidate();
            }
        }

        /// <summary>当前实际会采用的生成模式（压缩完成且 ≤5 MB 时为内嵌）。</summary>
        public bool EffectiveEmbedded
        {
            get { return !allowCompression || (checkedState && compressedFits); }
        }

        private void UpdateAccessibleState()
        {
            if (!allowCompression)
            {
                AccessibleName = "生成模式说明";
                AccessibleDescription = "当前为小图模式，图片内嵌在单个 BAT 文件中。";
            }
            else
            {
                AccessibleName = "压缩到 5 MB 以内（推荐）";
                string state = busy ? "正在压缩" : (checkedState ? "已开启" : "已关闭");
                AccessibleDescription = "当前" + state + "。开启并压缩成功后生成单个 BAT，关闭时生成 BAT 和配套图片。";
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (allowCompression && !busy) { hoverTarget = 1f; StartAnimation(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverTarget = 0f; pressTarget = 0f; StartAnimation();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && allowCompression && !busy)
            {
                Focus();
                pressTarget = 1f;
                StartAnimation();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            pressTarget = 0f;
            StartAnimation();
        }

        protected override void OnClick(EventArgs e)
        {
            if (allowCompression && !busy)
            {
                ToggleFromUser();
            }
            base.OnClick(e);
        }

        private void ToggleFromUser()
        {
            if (!allowCompression || busy) return;
            Checked = !Checked;
            EventHandler handler = CheckedChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ModeCardAccessibleObject(this);
        }

        private sealed class ModeCardAccessibleObject : ControlAccessibleObject
        {
            private readonly ModeCard owner;

            public ModeCardAccessibleObject(ModeCard owner) : base(owner) { this.owner = owner; }

            public override string DefaultAction
            {
                get { return owner.allowCompression && !owner.busy ? "切换压缩开关" : null; }
            }

            public override void DoDefaultAction() { owner.ToggleFromUser(); }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates state = base.State;
                    if (owner.allowCompression)
                    {
                        if (owner.Checked) state |= AccessibleStates.Checked;
                        if (owner.Busy) state |= AccessibleStates.Unavailable;
                    }
                    return state;
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (!allowCompression || busy) return;
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                pressTarget = 1f;
                StartAnimation();
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            pressTarget = 0f;
            StartAnimation();
            if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) && allowCompression && !busy)
            {
                // Button 的键盘 Click 由 OnKeyUp 触发；这里只负责按下视觉。
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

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
            checkedVisual = MoveToward(checkedVisual, checkedTarget, dt * 7.5f);
            hoverProgress = MoveToward(hoverProgress, hoverTarget, dt * 8f);
            pressProgress = MoveToward(pressProgress, pressTarget, dt * 12f);
            if (busy) spinAngle = (spinAngle + dt * 300f) % 360f;
            Invalidate();
            if (!busy && Math.Abs(checkedVisual - checkedTarget) < 0.01f &&
                Math.Abs(hoverProgress - hoverTarget) < 0.01f &&
                Math.Abs(pressProgress - pressTarget) < 0.01f)
            {
                checkedVisual = checkedTarget; hoverProgress = hoverTarget; pressProgress = pressTarget;
                animator.Stop();
            }
        }

        private static float MoveToward(float current, float target, float step)
        {
            if (current < target) return Math.Min(target, current + step);
            if (current > target) return Math.Max(target, current - step);
            return target;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(UiTheme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float scale = Math.Max(1f, g.DpiX / 96f);
            g.ScaleTransform(scale, scale);
            float w = Width / scale, h = Height / scale;
            if (w <= 0 || h <= 0) return;

            bool showingEmbeddedInfo = EffectiveEmbedded;
            Color background = showingEmbeddedInfo ? UiTheme.PrimaryContainer : UiTheme.SecondaryContainer;
            Color foreground = showingEmbeddedInfo ? UiTheme.OnPrimaryContainer : UiTheme.OnSecondaryContainer;
            RectangleF card = new RectangleF(0.75f, 0.75f, w - 1.5f, h - 1.5f);
            UiDrawing.FillRoundRect(g, card, 20f, background);
            if (allowCompression && hoverProgress > 0.001f)
                UiDrawing.FillRoundRect(g, card, 20f, UiTheme.Alpha(foreground, (int)(hoverProgress * 10f)));
            if (allowCompression && pressProgress > 0.001f)
                UiDrawing.FillRoundRect(g, card, 20f, UiTheme.Alpha(foreground, (int)(pressProgress * 12f)));
            if (Focused && allowCompression)
            {
                // 内缩的焦点环：保持在控件边界内，避免四角被裁剪成零散弧线。
                const float focusInset = 2.5f;
                UiDrawing.DrawRoundRect(g, RectangleF.Inflate(card, -focusInset, -focusInset),
                    20f - focusInset, UiTheme.Alpha(foreground, 210), 1.8f);
            }

            string title;
            string body;
            if (!allowCompression)
            {
                title = "小图模式 · 单文件 BAT";
                body = "图片将内嵌在 BAT 中，只需拷贝一个文件即可使用。";
            }
            else if (busy)
            {
                title = "正在压缩图片…";
                body = "正在重新编码并检查大小，请稍候。";
            }
            else if (checkedState && compressedFits)
            {
                title = "小图模式 · 单文件 BAT";
                body = "已压缩为 " + CompressionSummary + "，单个 BAT 即可使用。";
            }
            else if (checkedState && compressionSummary.Length > 0)
            {
                title = "大图模式 · BAT + 图片文件";
                body = "压缩后为 " + CompressionSummary + "，仍超过 5 MB；BAT 与图片需一起拷贝。";
            }
            else if (checkedState)
            {
                title = "正在准备压缩…";
                body = "即将压缩图片并内嵌到单个 BAT 中。";
            }
            else
            {
                title = "大图模式 · BAT + 图片文件";
                body = "把 BAT 和配套图片一起拷到 U 盘，并放在同一文件夹。";
            }

            RectangleF iconTile = new RectangleF(16f, 15f, 34f, 34f);
            UiDrawing.FillRoundRect(g, iconTile, 11f, UiTheme.Alpha(foreground, 24));
            UiDrawing.DrawIcon(g, UiIcon.Tune, new RectangleF(24f, 23f, 18f, 18f), foreground, 2f);

            RectangleF titleRect = new RectangleF(59f, 12f, w - 76f, 26f);
            UiDrawing.DrawText(g, title, UiTheme.Font(14f, FontStyle.Bold), foreground, titleRect, TextAnchor.Left, false, true);

            float bodyHeight = allowCompression ? 43f : 45f;
            RectangleF bodyRect = new RectangleF(17f, 41f, w - 34f, bodyHeight);
            UiDrawing.DrawText(g, body, UiTheme.Font(12.2f, FontStyle.Regular), UiTheme.Alpha(foreground, 230), bodyRect, TextAnchor.Left, true, true);

            if (allowCompression)
            {
                string switchLabel = busy ? "正在压缩图片…" : "压缩到 5 MB 以内（推荐）";
                RectangleF switchLabelRect = new RectangleF(17f, h - 42f, w - 84f, 28f);
                UiDrawing.DrawText(g, switchLabel, UiTheme.Font(12.8f, FontStyle.Bold), foreground, switchLabelRect, TextAnchor.Left, false, true);
                RectangleF switchRect = new RectangleF(w - 66f, h - 40f, 50f, 28f);
                PaintSwitch(g, switchRect, foreground);
            }
        }

        private void PaintSwitch(Graphics g, RectangleF bounds, Color foreground)
        {
            float t = checkedVisual;
            float trackW = 46f, trackH = 26f;
            RectangleF track = new RectangleF(bounds.X + (bounds.Width - trackW) / 2f, bounds.Y + (bounds.Height - trackH) / 2f, trackW, trackH);
            Color trackColor = Blend(UiTheme.SurfaceContainerHighest, UiTheme.InversePrimary, t);
            Color handleColor = Blend(UiTheme.Outline, UiTheme.OnPrimary, t);
            int dim = busy ? 100 : 255;
            UiDrawing.FillRoundRect(g, track, 13f, UiTheme.Alpha(trackColor, dim));
            if (t < 0.98f)
            {
                using (Pen border = new Pen(UiTheme.Alpha(UiTheme.Outline, (int)((1f - t) * 0.9f * dim)), 2f))
                using (GraphicsPath path = UiDrawing.RoundedRect(RectangleF.Inflate(track, -1f, -1f), 13f))
                    g.DrawPath(border, path);
            }
            float handleSize = 16f + 6f * t;
            float offX = track.X + 4f + 8f;
            float onX = track.Right - 4f - 10f;
            float cx = offX + (onX - offX) * t;
            float cy = track.Y + trackH / 2f;
            using (SolidBrush handle = new SolidBrush(UiTheme.Alpha(handleColor, dim)))
                g.FillEllipse(handle, cx - handleSize / 2f, cy - handleSize / 2f, handleSize, handleSize);

            if (busy)
            {
                // 压缩过程中用旋转圆弧代替开关手柄，明确显示后台仍在工作。
                using (Pen spinner = new Pen(UiTheme.Primary, 2.6f))
                {
                    spinner.StartCap = LineCap.Round;
                    spinner.EndCap = LineCap.Round;
                    g.DrawArc(spinner, track.X + 5f, track.Y + 2f, 30f, 22f, spinAngle, 110f);
                }
            }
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
