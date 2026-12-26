using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using QuickWallpapers;

internal static class QWCoreTests
{
    private static string root;
    private static string assets;
    private static string work;
    private static int passed;
    private static int failed;

    private static int Main(string[] args)
    {
        // 测试进程没有主程序的嵌入资源解析器，从测试输出目录按简单程序集名加载依赖。
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            try
            {
                string simple = new AssemblyName(e.Name).Name + ".dll";
                string candidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, simple);
                if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
            }
            catch { }
            return null;
        };
        root = args.Length > 0 ? args[0] : Environment.CurrentDirectory;
        assets = Path.Combine(root, "tests", "assets");
        work = Path.Combine(root, "tests", "bin", "work-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        Console.OutputEncoding = Encoding.UTF8;
        try
        {
            TestPrepareFormats();
            TestValidation();
            TestCompression();
            TestScripts();
            TestGenerateOutputs();
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine("UNCAUGHT " + ex);
        }
        finally
        {
            try { Directory.Delete(work, true); } catch { }
        }
        Console.WriteLine("RESULT passed=" + passed + " failed=" + failed);
        return failed == 0 ? 0 : 1;
    }

    private static void Check(bool condition, string name, string detail = "")
    {
        if (condition) { passed++; Console.WriteLine("PASS " + name); }
        else { failed++; Console.WriteLine("FAIL " + name + (detail.Length > 0 ? " :: " + detail : "")); }
    }

    private static void CheckThrows<T>(Action action, string name, string messageContains)
    {
        try
        {
            action();
            Check(false, name, "没有抛出异常");
        }
        catch (Exception ex)
        {
            bool typeOk = ex is T;
            bool msgOk = string.IsNullOrEmpty(messageContains) || (ex.Message ?? "").Contains(messageContains);
            Check(typeOk && msgOk, name, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static PreparedImage Prepare(string file)
    {
        string dir = Path.Combine(work, "w-" + Guid.NewGuid().ToString("N"));
        return ImageService.Prepare(file, dir);
    }

    private static void TestPrepareFormats()
    {
        PreparedImage png = Prepare(Path.Combine(assets, "中文 文件名.png"));
        Check(png.Width == 960 && png.Height == 540, "PNG 尺寸读取正确");
        Check(png.WorkingExtension == ".png" && png.OriginalFormat == "PNG" && !png.WasConverted, "PNG 保留原格式");
        Check(png.IsEmbedded && png.WorkingSize <= ImageLimits.EmbeddedLimit, "PNG 小图进入内嵌模式");
        Check(png.PreviewBitmap != null && png.PreviewBitmap.Width <= 1400, "PNG 预览缩略图生成");

        PreparedImage bmp = Prepare(Path.Combine(assets, "大图测试.bmp"));
        Check(bmp.Width == 1920 && bmp.Height == 1080 && bmp.WorkingExtension == ".bmp", "BMP 尺寸与格式正确");
        Check(!bmp.IsEmbedded && bmp.WorkingSize > ImageLimits.EmbeddedLimit, "6 MB BMP 进入大图模式");

        PreparedImage webp = Prepare(Path.Combine(assets, "gradient.webp"));
        Check(webp.WasConverted && webp.WorkingFormat == "JPG" && webp.WorkingExtension == ".jpg", "不透明 WebP 自动转 JPG");
        Check(webp.Width == 320 && webp.Height == 180 && File.Exists(webp.WorkingPath), "WebP 转码结果可读");
        using (Image check = Image.FromFile(webp.WorkingPath))
            Check(check.RawFormat.Guid == ImageFormat.Jpeg.Guid, "WebP→JPG 文件格式正确");

        PreparedImage alpha = Prepare(Path.Combine(assets, "透明图形.webp"));
        Check(alpha.WorkingFormat == "PNG" && alpha.WorkingExtension == ".png", "带透明通道 WebP 自动转 PNG");
        Check(alpha.Width == 480 && alpha.Height == 300 && alpha.PreviewBitmap != null, "透明 WebP 预览成功");

        // 内容为 PNG、扩展名为 .jpg 时，应以实际内容为准并改成 .png 工作扩展名。
        string mislabeled = Path.Combine(work, "mislabeled.jpg");
        File.Copy(Path.Combine(assets, "中文 文件名.png"), mislabeled, true);
        PreparedImage fixedImage = Prepare(mislabeled);
        Check(fixedImage.WorkingExtension == ".png" && fixedImage.WorkingFormat == "PNG", "扩展名与内容不一致时修正为实际格式");
    }

    private static void TestValidation()
    {
        string wrongExt = Path.Combine(work, "x.gif");
        File.WriteAllBytes(wrongExt, new byte[] { 1, 2, 3 });
        CheckThrows<ImageValidationException>(delegate { Prepare(wrongExt); }, "拒绝不支持的扩展名", "仅支持");

        string empty = Path.Combine(work, "empty.png");
        File.WriteAllBytes(empty, new byte[0]);
        CheckThrows<ImageValidationException>(delegate { Prepare(empty); }, "拒绝空文件", "空的");

        string corrupt = Path.Combine(work, "corrupt.jpg");
        File.WriteAllText(corrupt, "this is definitely not a jpeg image");
        CheckThrows<ImageValidationException>(delegate { Prepare(corrupt); }, "拒绝损坏的 JPG", "无法");

        string corruptWebp = Path.Combine(work, "corrupt.webp");
        File.WriteAllText(corruptWebp, "RIFFxxxxWEBPnot-a-real-image");
        CheckThrows<ImageValidationException>(delegate { Prepare(corruptWebp); }, "拒绝损坏的 WebP", "");

        string huge = Path.Combine(work, "over-100mb.jpg");
        using (FileStream fs = new FileStream(huge, FileMode.Create, FileAccess.Write))
            fs.SetLength(ImageLimits.MaxUploadBytes + 1);
        CheckThrows<ImageValidationException>(delegate { Prepare(huge); }, "拒绝超过 100 MB 的文件", "100 MB");
        File.Delete(huge);

        CheckThrows<ImageValidationException>(delegate { Prepare(Path.Combine(work, "missing.png")); }, "拒绝不存在的文件", "找不到");
    }

    private static void TestCompression()
    {
        PreparedImage bmp = Prepare(Path.Combine(assets, "大图测试.bmp"));
        string cdir = Path.Combine(work, "compress-" + Guid.NewGuid().ToString("N"));
        CompressedImage c = ImageService.CompressToFit(bmp, cdir);
        Check(c.Size > 0 && c.Size <= ImageLimits.EmbeddedLimit, "压缩结果不超过 5 MB", c.Size.ToString());
        Check(c.Path.EndsWith(".jpg") && File.Exists(c.Path), "压缩输出 JPG 文件");
        Check(c.Width == 1920 && c.Height == 1080, "简单大图压缩保留原分辨率");
        using (Image check = Image.FromFile(c.Path))
        {
            Check(check.RawFormat.Guid == ImageFormat.Jpeg.Guid, "压缩输出可被 GDI+ 解码");
            Check((int)check.Width == c.Width && (int)check.Height == c.Height, "压缩输出尺寸与返回信息一致");
        }

        // 随机噪声 BMP：对质量/分辨率下降路径做压力测试，确保最终仍 ≤ 5 MB。
        string noisePath = Path.Combine(work, "noise.bmp");
        using (Bitmap noise = new Bitmap(2600, 2000, PixelFormat.Format24bppRgb))
        {
            BitmapData data = noise.LockBits(new Rectangle(0, 0, noise.Width, noise.Height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            byte[] row = new byte[data.Stride];
            Random rng = new Random(20261226);
            for (int y = 0; y < noise.Height; y++)
            {
                rng.NextBytes(row);
                Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), row.Length);
            }
            noise.UnlockBits(data);
            noise.Save(noisePath, ImageFormat.Bmp);
        }
        PreparedImage noisePrepared = Prepare(noisePath);
        Check(!noisePrepared.IsEmbedded, "噪声 BMP 超过 5 MB");
        string ndir = Path.Combine(work, "noise-compress");
        CompressedImage nc = ImageService.CompressToFit(noisePrepared, ndir);
        Check(nc.Size <= ImageLimits.EmbeddedLimit && nc.Width <= 2600 && nc.Height <= 2000, "高熵大图压缩仍控制在 5 MB 内", nc.Size + " " + nc.Width + "x" + nc.Height);
        Check(nc.Width >= 640 && nc.Height >= 480, "高熵大图压缩未过度缩小");
        noisePrepared.PreviewBitmap.Dispose();
        File.Delete(noisePath);

        Check(ImageService.FormatBytes(5 * 1024 * 1024) == "5.0 MB", "大小格式化 MB");
        Check(ImageService.FormatBytes(1024) == "1 KB", "大小格式化 KB");
    }

    private static string FindBatForSmall(byte[] image, string ext = ".png", DisplayScope scope = DisplayScope.PrimaryOnly)
    {
        return Encoding.GetEncoding(936).GetString(BatGenerator.BuildScript(image, ext, WallpaperMode.Embedded, scope));
    }

    private static void CheckForbidden(string script, string label)
    {
        string lower = script.ToLowerInvariant();
        Check(!lower.Contains("powershell -enc") && !lower.Contains("powershell.exe -enc"), label + " 不含 powershell -enc");
        Check(!lower.Contains("bitsadmin") && !lower.Contains("certutil -urlcache"), label + " 不含 bitsadmin/certutil 下载");
        Check(!lower.Contains("http://") && !lower.Contains("https://") && !lower.Contains("invoke-webrequest"), label + " 不含网络地址或网络命令");
        Check(!lower.Contains("schtasks") && !lower.Contains("currentversion\\run") && !lower.Contains("new-service"), label + " 不写启动项/服务/计划任务");
        Check(!script.Contains("@@"), label + " 不含未替换占位符");
    }

    private static void TestScripts()
    {
        byte[] pngBytes = File.ReadAllBytes(Path.Combine(assets, "中文 文件名.png"));
        string small = FindBatForSmall(pngBytes);
        Check(small.Contains("certutil -decode") && small.Contains("Base64"), "小图脚本使用 certutil -decode 解码内嵌图片");
        Check(small.Contains("SystemParametersInfo") && small.Contains("SPI_SETDESKWALLPAPER"), "脚本调用 SystemParametersInfo");
        Check(small.Contains("HKCU\\Control Panel\\Desktop") && small.Contains("WallpaperStyle") && small.Contains("TileWallpaper"), "脚本仅写壁纸相关 HKCU 键值");
        Check(small.Contains("Start-Process -FilePath $env:QW_SELF -Verb RunAs"), "脚本包含 UAC 自动提权与失败降级");
        Check(small.Contains("IDesktopWallpaper") && small.Contains("GetMonitorRECT"), "脚本包含按显示器设置壁纸的逻辑");
        Check(small.Contains("QuickWallpapersComposite"), "脚本包含 Win7 多显示器合成回退");
        Check(small.Contains("--restore") && small.Contains("恢复 Windows 默认壁纸"), "脚本包含恢复默认壁纸选项");
        Check(small.Contains("检测到系统还原") && small.Contains("DFServ"), "脚本包含还原软件检测与提示");
        CheckForbidden(small, "小图脚本");

        Check(small.Contains("findstr /R /B /E \"[A-Za-z0-9+/=][A-Za-z0-9+/=]*\" \"%~f0\""), "小图脚本使用 findstr 整行匹配提取 Base64");
        string[] lines = small.Split(new string[] { "\r\n" }, StringSplitOptions.None);
        Regex dataLine = new Regex("^[A-Za-z0-9+/=][A-Za-z0-9+/=]*$");
        // 模拟 findstr /R /B /E 的实际输出：收集所有整行仅含 Base64 字符的行。
        string base64 = string.Concat(lines.Where(delegate(string l) { return dataLine.IsMatch(l); }));
        byte[] decoded;
        try { decoded = Convert.FromBase64String(base64); }
        catch { decoded = new byte[0]; }
        Check(decoded.SequenceEqual(pngBytes), "内嵌 Base64 可无损还原原始图片", "payload=" + decoded.Length + " expected=" + pngBytes.Length);
        string[] dataLines = lines.Where(delegate(string l) { return dataLine.IsMatch(l); }).ToArray();
        Check(dataLines.Length > 0 && dataLines[0].StartsWith("iVBORw0KGgo"), "匹配到的第一行是 PNG 的 Base64 数据");
        Check(!lines.Take(40).Any(delegate(string l) { return dataLine.IsMatch(l); }), "BAT 命令与提示文本不会被 findstr 误收集");

        string large = Encoding.GetEncoding(936).GetString(BatGenerator.BuildScript(new byte[0], ".bmp", WallpaperMode.External, DisplayScope.AllDisplays));
        Check(!large.Contains("certutil -decode") && !large.Contains("findstr /R /B /E"), "大图脚本不内嵌 Base64");
        Check(large.Contains("QuickWallpaper.bmp") && large.Contains("copy /y /b") && large.Contains("QuickWallpaper"), "大图脚本复制同目录图片到本地");
        Check(large.Contains("全部屏幕") && large.Contains("QW_SCOPE=all"), "显示范围写入脚本");
        Check(small.Contains("set \"QW_SCOPE=primary\"") && small.Contains("仅主屏幕"), "小图脚本默认仅主屏幕");
        CheckForbidden(large, "大图脚本");

        CheckThrows<ArgumentException>(delegate { BatGenerator.BuildScript(new byte[ImageLimits.EmbeddedLimit + 1], ".png", WallpaperMode.Embedded, DisplayScope.PrimaryOnly); }, "超过 5 MB 时拒绝内嵌模式", "");
        CheckThrows<ArgumentException>(delegate { BatGenerator.BuildScript(new byte[0], ".png", WallpaperMode.Embedded, DisplayScope.PrimaryOnly); }, "内嵌模式拒绝空图片", "");
        CheckThrows<ArgumentException>(delegate { BatGenerator.BuildScript(pngBytes, ".webp", WallpaperMode.Embedded, DisplayScope.PrimaryOnly); }, "BAT 只接受转换后的 JPG/PNG/BMP", "");
    }

    private static void TestGenerateOutputs()
    {
        string outRoot = Path.Combine(work, "outputs");
        string png = Path.Combine(assets, "中文 文件名.png");
        GenerationRequest smallReq = new GenerationRequest();
        smallReq.WorkingImagePath = png;
        smallReq.Extension = ".png";
        smallReq.Mode = WallpaperMode.Embedded;
        smallReq.Scope = DisplayScope.PrimaryOnly;
        smallReq.OutputRoot = outRoot;
        GenerationResult small = BatGenerator.Generate(smallReq);
        Check(small.Files.Count == 1 && small.Files[0].Name == "QuickWallpaper.bat", "小图输出仅一个 BAT");
        Check(Directory.GetFiles(small.FolderPath).Length == 1 && File.Exists(small.BatPath), "小图输出目录没有多余文件");
        Check(small.Files[0].Size > 1000 && new FileInfo(small.BatPath).Length == small.Files[0].Size, "小图 BAT 文件大小正确");
        GenerationResult small2 = BatGenerator.Generate(smallReq);
        Check(small2.FolderPath != small.FolderPath && Directory.Exists(small2.FolderPath), "重复生成使用唯一时间戳目录");

        GenerationRequest largeReq = new GenerationRequest();
        largeReq.WorkingImagePath = Path.Combine(assets, "大图测试.bmp");
        largeReq.Extension = ".bmp";
        largeReq.Mode = WallpaperMode.External;
        largeReq.Scope = DisplayScope.AllDisplays;
        largeReq.OutputRoot = outRoot;
        GenerationResult large = BatGenerator.Generate(largeReq);
        Check(large.Files.Count == 2 && File.Exists(Path.Combine(large.FolderPath, "QuickWallpaper.bmp")), "大图输出 BAT + 配套图片");
        Check(new FileInfo(Path.Combine(large.FolderPath, "QuickWallpaper.bmp")).Length == new FileInfo(largeReq.WorkingImagePath).Length, "大图外部图片完整复制");
        string largeScript = File.ReadAllText(large.BatPath, Encoding.GetEncoding(936));
        Check(largeScript.Contains("QW_SRC=%~dp0QuickWallpaper.bmp"), "大图 BAT 通过脚本相对路径查找图片");

        GenerationRequest badReq = new GenerationRequest();
        badReq.WorkingImagePath = png;
        badReq.Extension = ".png";
        badReq.Mode = WallpaperMode.Embedded;
        badReq.Scope = DisplayScope.PrimaryOnly;
        badReq.OutputRoot = Path.Combine(assets, "中文 文件名.png"); // 同名文件，不能作为目录
        CheckThrows<IOException>(delegate { BatGenerator.Generate(badReq); }, "保存位置无效时给出 IO 异常", "");

        GenerationRequest mismatch = new GenerationRequest();
        mismatch.WorkingImagePath = Path.Combine(assets, "大图测试.bmp");
        mismatch.Extension = ".bmp";
        mismatch.Mode = WallpaperMode.Embedded;
        mismatch.Scope = DisplayScope.PrimaryOnly;
        mismatch.OutputRoot = outRoot;
        CheckThrows<InvalidOperationException>(delegate { BatGenerator.Generate(mismatch); }, "图片 >5 MB 时生成器拒绝内嵌", "");
    }
}
