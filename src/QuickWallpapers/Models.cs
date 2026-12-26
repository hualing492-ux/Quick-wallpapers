using System;
using System.Collections.Generic;
using System.Drawing;

namespace QuickWallpapers
{
    /// <summary>生成的 BAT 采用的两种策略。</summary>
    public enum WallpaperMode
    {
        /// <summary>小图模式：图片 Base64 内嵌在单个 BAT 中。</summary>
        Embedded = 0,
        /// <summary>大图模式：BAT 与同目录图片文件配套使用。</summary>
        External = 1
    }

    /// <summary>多显示器显示范围。</summary>
    public enum DisplayScope
    {
        PrimaryOnly = 0,
        AllDisplays = 1
    }

    public sealed class GenerationRequest
    {
        public string WorkingImagePath;
        public string Extension;
        public WallpaperMode Mode;
        public DisplayScope Scope;
        public string OutputRoot;
    }

    public sealed class GeneratedFile
    {
        public string Name;
        public string FullPath;
        public long Size;
        public string Role;
    }

    public sealed class GenerationResult
    {
        public string FolderPath;
        public string BatPath;
        public WallpaperMode Mode;
        public DisplayScope Scope;
        public List<GeneratedFile> Files = new List<GeneratedFile>();
    }

    /// <summary>
    /// 加载图片后得到的不可变工作结果。预览使用单独的小图，避免反复缩放原始大图。
    /// </summary>
    public sealed class PreparedImage
    {
        public string OriginalPath;
        public string OriginalFileName;
        public long OriginalSize;
        public string OriginalFormat;

        /// <summary>实际用于生成的工作文件（WebP 会先转成 JPG/PNG）。</summary>
        public string WorkingPath;
        public long WorkingSize;
        public string WorkingExtension;
        public string WorkingFormat;
        public bool WasConverted;
        public int Width;
        public int Height;
        public Bitmap PreviewBitmap;

        public bool IsEmbedded
        {
            get { return WorkingSize <= ImageLimits.EmbeddedLimit; }
        }
    }

    public static class ImageLimits
    {
        public const long MaxUploadBytes = 100L * 1024L * 1024L;
        public const long EmbeddedLimit = 5L * 1024L * 1024L;
        public const long MaxPixels = 150000000L;

        public static readonly string[] AllowedExtensions = new string[]
        {
            ".jpg", ".jpeg", ".png", ".bmp", ".webp"
        };
    }

    /// <summary>选择“压缩到 5 MB 以内”后得到的工作副本。</summary>
    public sealed class CompressedImage
    {
        public string Path;
        public long Size;
        public int Width;
        public int Height;
        public int Quality;
    }

    /// <summary>图片校验失败时向用户展示的友好错误。</summary>
    public sealed class ImageValidationException : Exception
    {
        public ImageValidationException(string message) : base(message) { }
        public ImageValidationException(string message, Exception inner) : base(message, inner) { }
    }
}
