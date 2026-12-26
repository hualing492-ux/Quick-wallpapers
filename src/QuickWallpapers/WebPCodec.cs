using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;

namespace QuickWallpapers
{
    /// <summary>
    /// WebP 解码适配层。Windows 7/8 与部分 Windows 10 没有 WebP 系统解码器，
    /// 因此使用纯托管的 ImageSharp 2.1.11（Apache-2.0）把 WebP 转成 JPG 或 PNG。
    /// 只有本类会触发 ImageSharp 程序集加载，依赖 DLL 已压缩嵌入主 EXE。
    /// </summary>
    public static class WebPCodec
    {
        public sealed class Conversion
        {
            public string Path;
            public int Width;
            public int Height;
            public bool HasAlpha;
            public string Extension;
            public string FormatLabel;
        }

        public static Conversion ConvertToCompatible(string inputPath, string workspaceDir)
        {
            IImageInfo info = SixLabors.ImageSharp.Image.Identify(inputPath);
            if (info == null) throw new InvalidDataException("WebP 文件头无法识别。");
            if (info.Width <= 0 || info.Height <= 0) throw new InvalidDataException("WebP 尺寸无效。");
            if ((long)info.Width * (long)info.Height > ImageLimits.MaxPixels)
                throw new ImageValidationException("图片像素过多，无法安全处理。请换用分辨率较低的图片。");

            using (SixLabors.ImageSharp.Image image = SixLabors.ImageSharp.Image.Load(inputPath))
            {
                // 先无损写入 PNG（保留 Alpha）。ImageSharp 2.1 的 PixelType.AlphaRepresentation
                // 对部分 WebP 不返回 Alpha 信息，因此再用 GDI+ 读取 PNG 并扫描 Alpha 字节。
                string pngPath = Path.Combine(workspaceDir, "webp-source.png");
                string jpgPath = Path.Combine(workspaceDir, "webp-source.jpg");
                image.Save(pngPath, new PngEncoder());

                bool hasAlpha = PngHasTransparency(pngPath);
                string output;
                string extension;
                string formatLabel;
                if (hasAlpha)
                {
                    output = pngPath;
                    extension = ".png";
                    formatLabel = "PNG";
                    if (File.Exists(jpgPath)) { try { File.Delete(jpgPath); } catch { } }
                }
                else
                {
                    // 全部像素不透明：转成高质量 JPEG 以控制文件体积，避免照片型 WebP 变成巨大的 PNG。
                    image.Save(jpgPath, new JpegEncoder { Quality = 92 });
                    output = jpgPath;
                    extension = ".jpg";
                    formatLabel = "JPG";
                    try { if (File.Exists(pngPath)) File.Delete(pngPath); } catch { }
                }
                Conversion result = new Conversion();
                result.Path = output;
                result.Width = image.Width;
                result.Height = image.Height;
                result.HasAlpha = hasAlpha;
                result.Extension = extension;
                result.FormatLabel = formatLabel;
                return result;
            }
        }

        /// <summary>扫描 PNG 的实际 Alpha 字节；任何像素透明度不为 255 就按带透明通道处理。</summary>
        private static bool PngHasTransparency(string path)
        {
            using (Bitmap bitmap = new Bitmap(path))
            {
                if ((bitmap.PixelFormat & System.Drawing.Imaging.PixelFormat.Alpha) == 0 &&
                    bitmap.PixelFormat != System.Drawing.Imaging.PixelFormat.Format32bppArgb &&
                    bitmap.PixelFormat != System.Drawing.Imaging.PixelFormat.Format32bppPArgb)
                    return false;
                BitmapData data = bitmap.LockBits(new System.Drawing.Rectangle(0, 0, bitmap.Width, bitmap.Height),
                    ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                try
                {
                    int stride = Math.Abs(data.Stride);
                    byte[] row = new byte[stride];
                    for (int y = 0; y < bitmap.Height; y++)
                    {
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, stride);
                        for (int x = 0; x < bitmap.Width; x++)
                        {
                            if (row[x * 4 + 3] != 255) return true;
                        }
                    }
                    return false;
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
            }
        }
    }
}
