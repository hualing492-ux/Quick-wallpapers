using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace QuickWallpapers
{
    /// <summary>
    /// 图片读取、格式校验、WebP 转码与可选压缩。所有耗时方法都在 UI 线程之外调用。
    /// </summary>
    public static class ImageService
    {
        private const int PreviewMaxWidth = 1400;
        private const int PreviewMaxHeight = 1000;

        public static PreparedImage Prepare(string originalPath, string workspaceDir)
        {
            string fullPath;
            try { fullPath = Path.GetFullPath(originalPath); }
            catch (Exception ex) { throw new ImageValidationException("文件路径无效。", ex); }

            if (!File.Exists(fullPath))
                throw new ImageValidationException("找不到所选文件，它可能已被移动或删除。");

            FileInfo file = new FileInfo(fullPath);
            if (file.Length <= 0) throw new ImageValidationException("这个文件是空的，无法作为图片使用。");
            if (file.Length > ImageLimits.MaxUploadBytes)
                throw new ImageValidationException("图片超过 100 MB 的大小限制，请压缩或换一张图片。");

            string extension = Path.GetExtension(fullPath).ToLowerInvariant();
            if (Array.IndexOf(ImageLimits.AllowedExtensions, extension) < 0)
                throw new ImageValidationException("仅支持 JPG、PNG、BMP、WebP 格式的图片。");

            Directory.CreateDirectory(workspaceDir);
            string workingPath = fullPath;
            string workingExt = extension;
            bool converted = false;
            string format = FormatName(extension);

            try
            {
                if (extension == ".webp")
                {
                    // 系统 GDI+ 在 Win7/8/部分 Win10 上不能解 WebP，统一走托管解码器。
                    WebPCodec.Conversion conversion = WebPCodec.ConvertToCompatible(fullPath, workspaceDir);
                    workingPath = conversion.Path;
                    workingExt = conversion.Extension;
                    format = conversion.FormatLabel;
                    converted = true;
                }

                if (workingExt == ".jpeg") workingExt = ".jpg";
                if (workingExt != ".jpg" && workingExt != ".png" && workingExt != ".bmp")
                    throw new ImageValidationException("图片内容不是受支持的 JPG、PNG 或 BMP 格式。");

                int width;
                int height;
                Bitmap preview = LoadAndCreatePreview(workingPath, out width, out height);
                string actualExt = DetectCompatibleFormat(workingPath);
                if (actualExt != null && actualExt != workingExt)
                {
                    // 扩展名与真实格式不一致时，以真实内容为准，避免生成错误的 .jpg/.png 副本。
                    workingExt = actualExt;
                    if (!converted) format = FormatName(actualExt);
                }

                PreparedImage result = new PreparedImage();
                result.OriginalPath = fullPath;
                result.OriginalFileName = Path.GetFileName(fullPath);
                result.OriginalSize = file.Length;
                result.OriginalFormat = FormatName(extension);
                result.WorkingPath = workingPath;
                result.WorkingSize = new FileInfo(workingPath).Length;
                result.WorkingExtension = workingExt;
                result.WorkingFormat = format;
                result.WasConverted = converted;
                result.Width = width;
                result.Height = height;
                result.PreviewBitmap = preview;
                return result;
            }
            catch (ImageValidationException)
            {
                throw;
            }
            catch (OutOfMemoryException ex)
            {
                // GDI+ 对损坏文件经常抛出 OutOfMemoryException，需要给用户可理解的提示。
                throw new ImageValidationException("无法读取图片：文件可能已损坏，或图片尺寸过大导致内存不足。", ex);
            }
            catch (ExternalException ex)
            {
                throw new ImageValidationException("无法解码图片：文件可能已损坏或不是有效的图片。", ex);
            }
            catch (ArgumentException ex)
            {
                throw new ImageValidationException("无法解码图片：文件可能已损坏或不是有效的图片。", ex);
            }
            catch (IOException ex)
            {
                throw new ImageValidationException("读取图片失败：" + ex.Message, ex);
            }
            catch (UnauthorizedAccessException ex)
            {
                throw new ImageValidationException("没有权限读取这个文件，请检查文件访问权限。", ex);
            }
            catch (Exception ex)
            {
                // ImageSharp 的异常类型会随版本变化，在这里统一转换成可展示的提示。
                if (ex.GetType().Namespace != null && ex.GetType().Namespace.StartsWith("SixLabors.", StringComparison.Ordinal))
                    throw new ImageValidationException("无法解码 WebP 图片：文件可能已损坏，或使用了不受支持的变体。", ex);
                if (ex.GetType().Namespace != null && ex.GetType().Namespace.StartsWith("System.Runtime.CompilerServices", StringComparison.Ordinal))
                    throw new ImageValidationException("当前运行环境缺少 WebP 解码组件所需的 .NET 组件，请安装 .NET Framework 4.7.2 或更高版本。", ex);
                throw;
            }
        }

        /// <summary>
        /// 将大于 5 MB 的图片压缩为 JPG，逐步降低质量并在必要时缩小分辨率，直到 ≤ 5 MB。
        /// 返回的工作文件可直接用于小图模式（Base64 内嵌单文件）。
        /// </summary>
        public static CompressedImage CompressToFit(PreparedImage source, string workspaceDir)
        {
            Directory.CreateDirectory(workspaceDir);
            string output = Path.Combine(workspaceDir, "optimized.jpg");
            try
            {
                using (FileStream fs = new FileStream(source.WorkingPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (Image image = Image.FromStream(fs, true, true))
                {
                    if ((long)image.Width * (long)image.Height > ImageLimits.MaxPixels)
                        throw new ImageValidationException("图片像素过多，无法安全压缩。请换用分辨率较低的图片。");

                    double scale = 1.0;
                    for (int round = 0; round < 14; round++)
                    {
                        int targetW = Math.Max(1, (int)Math.Round(image.Width * scale));
                        int targetH = Math.Max(1, (int)Math.Round(image.Height * scale));
                        if (targetW < 96 || targetH < 96) break;

                        // 先在当前分辨率下二分查找能压到 5 MB 以内的最高 JPEG 质量。
                        byte[] trial = EncodeJpeg(image, targetW, targetH, 92);
                        if (trial.LongLength <= ImageLimits.EmbeddedLimit)
                            return WriteCompressed(output, trial, targetW, targetH, 92);
                        trial = EncodeJpeg(image, targetW, targetH, 30);
                        if (trial.LongLength > ImageLimits.EmbeddedLimit)
                        {
                            scale *= 0.82;
                            continue;
                        }

                        int low = 30;
                        int high = 92;
                        byte[] best = trial;
                        // 保持 low 总是可用的质量，high 总是超出限制的质量。
                        while (high - low > 3)
                        {
                            int mid = (low + high) / 2;
                            byte[] candidate = EncodeJpeg(image, targetW, targetH, mid);
                            if (candidate.LongLength <= ImageLimits.EmbeddedLimit)
                            {
                                low = mid;
                                best = candidate;
                            }
                            else
                            {
                                high = mid;
                            }
                        }
                        return WriteCompressed(output, best, targetW, targetH, low);
                    }
                    throw new InvalidOperationException("未能在限制内完成压缩。");
                }
            }
            catch (ImageValidationException) { throw; }
            catch (OutOfMemoryException ex)
            {
                throw new ImageValidationException("图片过大，压缩时内存不足。请换用分辨率较低的图片。", ex);
            }
            catch (ExternalException ex)
            {
                throw new ImageValidationException("压缩图片失败：当前环境无法重新编码这张图片。", ex);
            }
            catch (Exception ex)
            {
                if (ex is ImageValidationException) throw;
                throw new ImageValidationException("压缩图片失败：" + ex.Message, ex);
            }
        }

        private static CompressedImage WriteCompressed(string output, byte[] bytes, int width, int height, int quality)
        {
            File.WriteAllBytes(output, bytes);
            CompressedImage result = new CompressedImage();
            result.Path = output;
            result.Size = bytes.LongLength;
            result.Width = width;
            result.Height = height;
            result.Quality = quality;
            return result;
        }

        private static byte[] EncodeJpeg(Image image, int targetW, int targetH, long quality)
        {
            ImageFormat jpeg = ImageFormat.Jpeg;
            ImageCodecInfo codec = FindEncoder(jpeg);
            EncoderParameters parameters = new EncoderParameters(1);
            parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
            using (MemoryStream memory = new MemoryStream())
            {
                bool hasAlpha = (image.Flags & (int)ImageFlags.HasAlpha) != 0;
                if (targetW == image.Width && targetH == image.Height && !hasAlpha)
                {
                    // 尺寸不变且不透明时直接编码，避免大图额外拷贝。
                    image.Save(memory, codec, parameters);
                }
                else
                {
                    using (Bitmap canvas = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(canvas))
                        {
                            g.Clear(Color.White);
                            g.CompositingMode = CompositingMode.SourceOver;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            using (ImageAttributes attrs = new ImageAttributes())
                            {
                                attrs.SetWrapMode(WrapMode.TileFlipXY);
                                g.DrawImage(image, new Rectangle(0, 0, targetW, targetH), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attrs);
                            }
                        }
                        canvas.Save(memory, codec, parameters);
                    }
                }
                parameters.Dispose();
                return memory.ToArray();
            }
        }

        private static ImageCodecInfo FindEncoder(ImageFormat format)
        {
            ImageCodecInfo[] encoders = ImageCodecInfo.GetImageEncoders();
            foreach (ImageCodecInfo codec in encoders)
            {
                if (codec.FormatID == format.Guid) return codec;
            }
            throw new InvalidOperationException("系统缺少 JPEG 编码器。");
        }

        private static Bitmap LoadAndCreatePreview(string path, out int width, out int height)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (Image source = Image.FromStream(fs, true, true))
            {
                width = source.Width;
                height = source.Height;
                if (width <= 0 || height <= 0) throw new InvalidDataException("图片尺寸无效。");
                if ((long)width * (long)height > ImageLimits.MaxPixels)
                    throw new ImageValidationException("图片像素过多，无法安全处理。请换用分辨率较低的图片。");

                double scale = Math.Min(1.0, Math.Min((double)PreviewMaxWidth / width, (double)PreviewMaxHeight / height));
                int pw = Math.Max(1, (int)Math.Round(width * scale));
                int ph = Math.Max(1, (int)Math.Round(height * scale));
                Bitmap preview = new Bitmap(pw, ph, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(preview))
                {
                    g.Clear(Color.Transparent);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    using (ImageAttributes attrs = new ImageAttributes())
                    {
                        attrs.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(source, new Rectangle(0, 0, pw, ph), 0, 0, width, height, GraphicsUnit.Pixel, attrs);
                    }
                }
                return preview;
            }
        }

        private static string DetectCompatibleFormat(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (Image image = Image.FromStream(fs, true, true))
            {
                if (image.RawFormat.Guid == ImageFormat.Jpeg.Guid) return ".jpg";
                if (image.RawFormat.Guid == ImageFormat.Png.Guid) return ".png";
                if (image.RawFormat.Guid == ImageFormat.Bmp.Guid) return ".bmp";
                return null;
            }
        }

        private static string FormatName(string extension)
        {
            switch (extension.ToLowerInvariant())
            {
                case ".jpg":
                case ".jpeg": return "JPG";
                case ".png": return "PNG";
                case ".bmp": return "BMP";
                case ".webp": return "WebP";
                default: return extension.TrimStart('.').ToUpperInvariant();
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= 1024L) return (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB";
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }
    }
}
