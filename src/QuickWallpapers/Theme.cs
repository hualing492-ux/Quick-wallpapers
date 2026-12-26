using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace QuickWallpapers
{
    /// <summary>Material Design 3 基线浅色配色与字体。颜色角色与 MD3 token 一一对应。</summary>
    public static class UiTheme
    {
        public static readonly Color Primary = Color.FromArgb(0x67, 0x50, 0xA4);
        public static readonly Color OnPrimary = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static readonly Color PrimaryContainer = Color.FromArgb(0xEA, 0xDD, 0xFF);
        public static readonly Color OnPrimaryContainer = Color.FromArgb(0x21, 0x00, 0x5D);
        public static readonly Color Secondary = Color.FromArgb(0x62, 0x5B, 0x71);
        public static readonly Color SecondaryContainer = Color.FromArgb(0xE8, 0xDE, 0xF8);
        public static readonly Color OnSecondaryContainer = Color.FromArgb(0x1D, 0x19, 0x2B);
        public static readonly Color Tertiary = Color.FromArgb(0x7D, 0x52, 0x60);
        public static readonly Color TertiaryContainer = Color.FromArgb(0xFF, 0xD8, 0xE4);
        public static readonly Color OnTertiaryContainer = Color.FromArgb(0x31, 0x10, 0x1A);
        public static readonly Color Surface = Color.FromArgb(0xFE, 0xF7, 0xFF);
        public static readonly Color SurfaceContainerLowest = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static readonly Color SurfaceContainerLow = Color.FromArgb(0xF7, 0xF2, 0xFA);
        public static readonly Color SurfaceContainer = Color.FromArgb(0xF3, 0xED, 0xF7);
        public static readonly Color SurfaceContainerHigh = Color.FromArgb(0xEC, 0xE6, 0xF0);
        public static readonly Color SurfaceContainerHighest = Color.FromArgb(0xE6, 0xE0, 0xE9);
        public static readonly Color OnSurface = Color.FromArgb(0x1D, 0x1B, 0x20);
        public static readonly Color OnSurfaceVariant = Color.FromArgb(0x49, 0x45, 0x4F);
        public static readonly Color Outline = Color.FromArgb(0x79, 0x74, 0x7E);
        public static readonly Color OutlineVariant = Color.FromArgb(0xCA, 0xC4, 0xD0);
        public static readonly Color ErrorColor = Color.FromArgb(0xB3, 0x26, 0x1E);
        public static readonly Color ErrorContainer = Color.FromArgb(0xF9, 0xDE, 0xDC);
        public static readonly Color OnErrorContainer = Color.FromArgb(0x41, 0x0E, 0x0B);
        public static readonly Color InverseSurface = Color.FromArgb(0x32, 0x2F, 0x35);
        public static readonly Color InverseOnSurface = Color.FromArgb(0xF5, 0xEF, 0xF7);
        public static readonly Color InversePrimary = Color.FromArgb(0xD0, 0xBC, 0xFF);

        private static readonly Dictionary<string, Font> FontCache = new Dictionary<string, Font>();
        private static readonly object FontLock = new object();
        private static string uiFamily;
        private static string brandFamily;

        public static Font Font(float pixelSize, FontStyle style)
        {
            string key = pixelSize.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "|" + ((int)style).ToString();
            lock (FontLock)
            {
                Font cached;
                if (FontCache.TryGetValue(key, out cached)) return cached;
                EnsureFamilies();
                Font font = new Font(uiFamily, pixelSize, style, GraphicsUnit.Pixel);
                FontCache[key] = font;
                return font;
            }
        }

        public static Font BrandFont(float pixelSize, FontStyle style)
        {
            EnsureFamilies();
            return new Font(brandFamily, pixelSize, style, GraphicsUnit.Pixel);
        }

        /// <summary>释放缓存字体。仅在应用退出时调用，避免跨进程句柄泄漏。</summary>
        public static void DisposeFonts()
        {
            lock (FontLock)
            {
                foreach (Font font in FontCache.Values) font.Dispose();
                FontCache.Clear();
            }
        }

        private static void EnsureFamilies()
        {
            if (uiFamily != null) return;
            List<string> installed = new List<string>();
            using (InstalledFontCollection fonts = new InstalledFontCollection())
            {
                foreach (FontFamily family in fonts.Families) installed.Add(family.Name);
            }
            uiFamily = Pick(installed, new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans SC", "SimHei", "Segoe UI" });
            brandFamily = Pick(installed, new string[] { "Segoe UI", "Microsoft YaHei UI", "Microsoft YaHei", "Arial" });
        }

        private static string Pick(List<string> installed, string[] preferences)
        {
            foreach (string preferred in preferences)
            {
                if (installed.Contains(preferred)) return preferred;
            }
            return FontFamily.GenericSansSerif.Name;
        }

        public static Color Alpha(Color color, int alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 255) alpha = 255;
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }
    }

    /// <summary>轻量级 Material Symbols 风格矢量图标，不依赖字体或图片资源。</summary>
    public enum UiIcon
    {
        AddBox,
        Image,
        Monitor,
        Monitors,
        Lock,
        Check,
        CheckCircle,
        Folder,
        ArrowBack,
        ArrowForward,
        Tune,
        Info,
        Error,
        Close,
        Shield,
        Restore,
        Sparkle,
        FileCode
    }

    public static class UiDrawing
    {
        public static GraphicsPath RoundedRect(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (bounds.Width <= 0 || bounds.Height <= 0) return path;
            float r = Math.Max(0, Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2f));
            if (r <= 0.01f)
            {
                path.AddRectangle(bounds);
                path.CloseFigure();
                return path;
            }
            float d = r * 2f;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundRect(Graphics g, RectangleF bounds, float radius, Color color)
        {
            using (GraphicsPath path = RoundedRect(bounds, radius))
            using (SolidBrush brush = new SolidBrush(color))
            {
                g.FillPath(brush, path);
            }
        }

        public static void DrawRoundRect(Graphics g, RectangleF bounds, float radius, Color color, float width)
        {
            using (GraphicsPath path = RoundedRect(bounds, radius))
            using (Pen pen = new Pen(color, width))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, path);
            }
        }

        /// <summary>
        /// 用多层半透明圆角矩形模拟 MD3 elevation 的柔和环境阴影（GDI+ 无原生模糊阴影）。
        /// </summary>
        public static void DrawShadow(Graphics g, RectangleF bounds, float radius, int elevation, int strength)
        {
            for (int layer = elevation; layer >= 1; layer--)
            {
                float spread = layer * 1.25f;
                float offsetY = layer * 0.55f;
                int alpha = Math.Max(1, (int)(strength * (1.0f - (float)(layer - 1) / (elevation + 1)) / elevation));
                RectangleF shadow = new RectangleF(bounds.X - spread, bounds.Y - spread + offsetY + 1.5f, bounds.Width + spread * 2, bounds.Height + spread * 2);
                FillRoundRect(g, shadow, radius + spread, Color.FromArgb(alpha, 28, 22, 38));
            }
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF bounds,
            TextAnchor align, bool wrap, bool ellipsis)
        {
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.FormatFlags |= StringFormatFlags.NoClip;
                if (!wrap) format.FormatFlags |= StringFormatFlags.NoWrap;
                if (ellipsis) format.Trimming = StringTrimming.EllipsisCharacter;
                else if (wrap) format.Trimming = StringTrimming.EllipsisWord;
                switch (align)
                {
                    case TextAnchor.Center: format.Alignment = StringAlignment.Center; break;
                    case TextAnchor.Right: format.Alignment = StringAlignment.Far; break;
                    default: format.Alignment = StringAlignment.Near; break;
                }
                format.LineAlignment = StringAlignment.Center;
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.DrawString(text, font, brush, bounds, format);
                }
            }
        }

        public static void DrawIcon(Graphics g, UiIcon icon, RectangleF bounds, Color color, float strokeWidth)
        {
            // 所有图标都在 24x24 网格内绘制，再按目标区域等比缩放。
            float scale = Math.Min(bounds.Width, bounds.Height) / 24f;
            GraphicsState state = g.Save();
            try
            {
                g.TranslateTransform(bounds.X + (bounds.Width - 24f * scale) / 2f, bounds.Y + (bounds.Height - 24f * scale) / 2f);
                g.ScaleTransform(scale, scale);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen pen = new Pen(color, strokeWidth))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    switch (icon)
                    {
                        case UiIcon.AddBox:
                            DrawRoundRect(g, new RectangleF(4, 4, 16, 16), 3f, color, strokeWidth);
                            g.DrawLine(pen, 12, 8.2f, 12, 15.8f);
                            g.DrawLine(pen, 8.2f, 12, 15.8f, 12);
                            break;
                        case UiIcon.Image:
                            DrawRoundRect(g, new RectangleF(3.5f, 4.5f, 17, 15), 3f, color, strokeWidth);
                            using (SolidBrush dot = new SolidBrush(color)) g.FillEllipse(dot, 7.2f, 8f, 2.6f, 2.6f);
                            g.DrawLines(pen, new PointF[] { new PointF(4.8f, 17.3f), new PointF(9.4f, 12.4f), new PointF(12.8f, 15.6f), new PointF(15.3f, 13.3f), new PointF(19.6f, 17.1f) });
                            break;
                        case UiIcon.Monitor:
                            DrawRoundRect(g, new RectangleF(3, 4, 18, 12.5f), 2.2f, color, strokeWidth);
                            g.DrawLine(pen, 12, 16.5f, 12, 20.5f);
                            g.DrawLine(pen, 8, 20.5f, 16, 20.5f);
                            break;
                        case UiIcon.Monitors:
                            DrawRoundRect(g, new RectangleF(8, 3.5f, 12.5f, 9.5f), 2f, color, strokeWidth);
                            DrawRoundRect(g, new RectangleF(3.5f, 8.5f, 12.5f, 10f), 2f, color, strokeWidth);
                            using (SolidBrush fill = new SolidBrush(UiTheme.SurfaceContainerHigh))
                            {
                                g.FillRectangle(fill, 8.5f, 3.2f, 11.5f, 5.2f);
                            }
                            g.DrawLine(pen, 9.7f, 18.5f, 9.7f, 21f);
                            g.DrawLine(pen, 6.5f, 21f, 13f, 21f);
                            break;
                        case UiIcon.Lock:
                            DrawRoundRect(g, new RectangleF(5, 10.5f, 14, 10f), 2.5f, color, strokeWidth);
                            using (GraphicsPath shackle = new GraphicsPath())
                            {
                                shackle.AddArc(7.5f, 3.5f, 9, 12, 180, 180);
                                g.DrawPath(pen, shackle);
                                g.DrawLine(pen, 7.5f, 9.5f, 7.5f, 11f);
                                g.DrawLine(pen, 16.5f, 9.5f, 16.5f, 11f);
                            }
                            using (SolidBrush dot = new SolidBrush(color)) g.FillEllipse(dot, 10.8f, 14f, 2.4f, 2.4f);
                            break;
                        case UiIcon.Check:
                            g.DrawLines(pen, new PointF[] { new PointF(5f, 12.3f), new PointF(10f, 17.2f), new PointF(19f, 7f) });
                            break;
                        case UiIcon.CheckCircle:
                            using (SolidBrush fill = new SolidBrush(color)) g.FillEllipse(fill, 2.5f, 2.5f, 19, 19);
                            using (Pen white = new Pen(Color.White, strokeWidth + 0.5f))
                            {
                                white.StartCap = LineCap.Round; white.EndCap = LineCap.Round; white.LineJoin = LineJoin.Round;
                                g.DrawLines(white, new PointF[] { new PointF(7.3f, 12.3f), new PointF(10.7f, 15.6f), new PointF(16.8f, 8.8f) });
                            }
                            break;
                        case UiIcon.Folder:
                            using (GraphicsPath folder = new GraphicsPath())
                            {
                                folder.AddLines(new PointF[] { new PointF(3, 7.3f), new PointF(9.2f, 7.3f), new PointF(11f, 9.3f), new PointF(21f, 9.3f), new PointF(21f, 19f), new PointF(3f, 19f) });
                                folder.CloseFigure();
                                g.DrawPath(pen, folder);
                            }
                            g.DrawLine(pen, 3, 10f, 21, 10f);
                            break;
                        case UiIcon.ArrowBack:
                            g.DrawLine(pen, 19, 12, 5.5f, 12);
                            g.DrawLines(pen, new PointF[] { new PointF(11.2f, 5.7f), new PointF(4.9f, 12f), new PointF(11.2f, 18.3f) });
                            break;
                        case UiIcon.ArrowForward:
                            g.DrawLine(pen, 5, 12, 18.5f, 12);
                            g.DrawLines(pen, new PointF[] { new PointF(12.8f, 5.7f), new PointF(19.1f, 12f), new PointF(12.8f, 18.3f) });
                            break;
                        case UiIcon.Tune:
                            g.DrawLine(pen, 3.5f, 7f, 20.5f, 7f);
                            g.DrawLine(pen, 3.5f, 12f, 20.5f, 12f);
                            g.DrawLine(pen, 3.5f, 17f, 20.5f, 17f);
                            using (SolidBrush fill = new SolidBrush(Color.White))
                            {
                                g.FillEllipse(fill, 7f, 4.5f, 5f, 5f);
                                g.FillEllipse(fill, 13.2f, 9.5f, 5f, 5f);
                                g.FillEllipse(fill, 6.2f, 14.5f, 5f, 5f);
                            }
                            using (Pen knob = new Pen(color, strokeWidth))
                            {
                                g.DrawEllipse(knob, 7f, 4.5f, 5f, 5f);
                                g.DrawEllipse(knob, 13.2f, 9.5f, 5f, 5f);
                                g.DrawEllipse(knob, 6.2f, 14.5f, 5f, 5f);
                            }
                            break;
                        case UiIcon.Info:
                            g.DrawEllipse(pen, 3, 3, 18, 18);
                            g.DrawLine(pen, 12, 10.5f, 12, 17f);
                            using (SolidBrush dot = new SolidBrush(color)) g.FillEllipse(dot, 10.9f, 6.6f, 2.2f, 2.2f);
                            break;
                        case UiIcon.Error:
                            using (SolidBrush fill = new SolidBrush(color)) g.FillEllipse(fill, 2.5f, 2.5f, 19, 19);
                            using (Pen white = new Pen(Color.White, strokeWidth + 0.3f))
                            {
                                white.StartCap = LineCap.Round; white.EndCap = LineCap.Round;
                                g.DrawLine(white, 12, 7f, 12, 13.2f);
                                using (SolidBrush wd = new SolidBrush(Color.White)) g.FillEllipse(wd, 10.9f, 16.1f, 2.2f, 2.2f);
                            }
                            break;
                        case UiIcon.Close:
                            g.DrawLine(pen, 6, 6, 18, 18);
                            g.DrawLine(pen, 18, 6, 6, 18);
                            break;
                        case UiIcon.Shield:
                            using (GraphicsPath shield = new GraphicsPath())
                            {
                                shield.AddLines(new PointF[] { new PointF(12, 3), new PointF(20, 6), new PointF(19.2f, 13.2f), new PointF(16.5f, 18f), new PointF(12, 21), new PointF(7.5f, 18f), new PointF(4.8f, 13.2f), new PointF(4, 6) });
                                shield.CloseFigure();
                                g.DrawPath(pen, shield);
                            }
                            g.DrawLines(pen, new PointF[] { new PointF(8.2f, 12.2f), new PointF(11.1f, 15f), new PointF(16.1f, 9.5f) });
                            break;
                        case UiIcon.Restore:
                            using (GraphicsPath arc = new GraphicsPath())
                            {
                                arc.AddArc(4, 4, 16, 16, -55, 280);
                                g.DrawPath(pen, arc);
                            }
                            g.DrawLines(pen, new PointF[] { new PointF(14.2f, 3.6f), new PointF(18.3f, 7.8f), new PointF(13f, 9.2f) });
                            break;
                        case UiIcon.Sparkle:
                            using (GraphicsPath star = new GraphicsPath())
                            {
                                star.AddLines(new PointF[] { new PointF(11f, 3f), new PointF(13f, 9f), new PointF(19f, 11f), new PointF(13f, 13f), new PointF(11f, 19f), new PointF(9f, 13f), new PointF(3f, 11f), new PointF(9f, 9f) });
                                star.CloseFigure();
                                using (SolidBrush fill = new SolidBrush(color)) g.FillPath(fill, star);
                            }
                            using (SolidBrush dot = new SolidBrush(color)) g.FillEllipse(dot, 18f, 3f, 2.6f, 2.6f);
                            break;
                        case UiIcon.FileCode:
                            using (GraphicsPath file = new GraphicsPath())
                            {
                                file.AddLines(new PointF[] { new PointF(6f, 3f), new PointF(14f, 3f), new PointF(19f, 8f), new PointF(19f, 21f), new PointF(6f, 21f) });
                                file.CloseFigure();
                                g.DrawPath(pen, file);
                            }
                            g.DrawLines(pen, new PointF[] { new PointF(14f, 3f), new PointF(14f, 8.2f), new PointF(19f, 8.2f) });
                            g.DrawLines(pen, new PointF[] { new PointF(10.5f, 12.3f), new PointF(8f, 14.7f), new PointF(10.5f, 17.1f) });
                            g.DrawLines(pen, new PointF[] { new PointF(14.5f, 12.3f), new PointF(17f, 14.7f), new PointF(14.5f, 17.1f) });
                            break;
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }
    }

    public enum TextAnchor
    {
        Left,
        Center,
        Right
    }
}
