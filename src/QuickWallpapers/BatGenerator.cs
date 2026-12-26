using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace QuickWallpapers
{
    /// <summary>
    /// 生成可独立运行的壁纸 BAT。脚本采用 ANSI/GBK 编码以兼容中文 Windows 7 的 cmd，
    /// 运行路径与用户名全部由 cmd 变量在目标电脑上展开，不写死在脚本里。
    /// </summary>
    public static class BatGenerator
    {
        private const string TemplateResource = "QuickWallpapers.Resources.BatTemplate.txt";
        private const string Ps1Resource = "QuickWallpapers.Resources.ApplyWallpaper.ps1";
        private const int Base64LineLength = 76;

        public static GenerationResult Generate(GenerationRequest request)
        {
            if (request == null) throw new ArgumentNullException("request");
            if (string.IsNullOrEmpty(request.WorkingImagePath) || !File.Exists(request.WorkingImagePath))
                throw new FileNotFoundException("找不到待生成的工作图片。", request.WorkingImagePath);
            if (string.IsNullOrEmpty(request.OutputRoot))
                throw new ArgumentException("请选择保存位置。");

            string extension = NormalizeExtension(request.Extension);
            long imageSize = new FileInfo(request.WorkingImagePath).Length;
            if (imageSize <= 0) throw new InvalidDataException("工作图片为空。");
            if (request.Mode == WallpaperMode.Embedded && imageSize > ImageLimits.EmbeddedLimit)
                throw new InvalidOperationException("图片超过 5 MB，不能使用单文件内嵌模式。");

            byte[] scriptBytes;
            if (request.Mode == WallpaperMode.Embedded)
            {
                scriptBytes = BuildScript(File.ReadAllBytes(request.WorkingImagePath), extension, request.Mode, request.Scope);
            }
            else
            {
                scriptBytes = BuildScript(new byte[0], extension, request.Mode, request.Scope);
            }

            Directory.CreateDirectory(request.OutputRoot);
            string folder = CreateUniqueFolder(request.OutputRoot);
            string batPath = Path.Combine(folder, "QuickWallpaper.bat");
            string extImageName = "QuickWallpaper" + extension;
            string extImagePath = Path.Combine(folder, extImageName);
            string tempBat = batPath + ".tmp";
            string tempImage = extImagePath + ".tmp";
            bool movedBat = false;
            try
            {
                // 先写临时文件，确认写完后再改名，避免中断时留下半个脚本。
                File.WriteAllBytes(tempBat, scriptBytes);
                if (request.Mode == WallpaperMode.External)
                {
                    File.Copy(request.WorkingImagePath, tempImage, true);
                    File.Move(tempImage, extImagePath);
                }
                File.Move(tempBat, batPath);
                movedBat = true;
            }
            catch
            {
                SafeDelete(tempBat);
                SafeDelete(tempImage);
                if (movedBat) SafeDelete(batPath);
                if (request.Mode == WallpaperMode.External) SafeDelete(extImagePath);
                SafeDeleteEmptyFolder(folder);
                throw;
            }

            GenerationResult result = new GenerationResult();
            result.FolderPath = folder;
            result.BatPath = batPath;
            result.Mode = request.Mode;
            result.Scope = request.Scope;
            result.Files.Add(new GeneratedFile
            {
                Name = "QuickWallpaper.bat",
                FullPath = batPath,
                Size = scriptBytes.LongLength,
                Role = request.Mode == WallpaperMode.Embedded ? "单文件壁纸脚本（内嵌图片）" : "壁纸脚本（读取同目录图片）"
            });
            if (request.Mode == WallpaperMode.External)
            {
                result.Files.Add(new GeneratedFile
                {
                    Name = extImageName,
                    FullPath = extImagePath,
                    Size = imageSize,
                    Role = "配套壁纸图片（必须与 BAT 放在同一文件夹）"
                });
            }
            return result;
        }

        /// <summary>构建 BAT 的 GBK 字节内容，供生成流程与自动化测试共用。</summary>
        public static byte[] BuildScript(byte[] imageBytes, string extension, WallpaperMode mode, DisplayScope scope)
        {
            extension = NormalizeExtension(extension);
            if (mode == WallpaperMode.Embedded)
            {
                if (imageBytes == null || imageBytes.LongLength == 0) throw new ArgumentException("缺少内嵌图片数据。", "imageBytes");
                if (imageBytes.LongLength > ImageLimits.EmbeddedLimit) throw new ArgumentException("内嵌图片不能超过 5 MB。", "imageBytes");
            }

            string modeLabel = mode == WallpaperMode.Embedded
                ? "小图模式（单文件内嵌）"
                : "大图模式（BAT + 同目录图片）";
            string scopeLabel = scope == DisplayScope.AllDisplays ? "全部屏幕" : "仅主屏幕";
            string scopeValue = scope == DisplayScope.AllDisplays ? "all" : "primary";
            string imageFile = "QuickWallpaper" + extension;

            string template = ReadUtf8Resource(TemplateResource);
            template = template.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] templateLines = template.Split('\n');

            List<string> prepareLines = BuildPrepareLines(mode, extension, imageFile);
            string[] psEchoLines = BuildPowerShellEchoLines();
            List<string> lines = new List<string>();
            bool foundPayload = false;

            foreach (string raw in templateLines)
            {
                string line = raw;
                if (line == "@@IMAGE_PREPARE@@")
                {
                    lines.AddRange(prepareLines);
                    continue;
                }
                if (line == "@@WRITE_PS1@@")
                {
                    lines.AddRange(psEchoLines);
                    continue;
                }
                if (line == "@@PAYLOAD@@")
                {
                    foundPayload = true;
                    break;
                }
                if (line == "@@PAYLOAD@@" + "\r") { foundPayload = true; break; }
                line = ReplaceCommonTokens(line, modeLabel, scopeLabel, scopeValue, extension, imageFile);
                lines.Add(line);
            }
            if (!foundPayload) throw new InvalidDataException("BAT 模板缺少图片数据占位符。");

            if (mode == WallpaperMode.Embedded)
            {
                lines.AddRange(BuildBase64Lines(imageBytes));
            }

            string text = string.Join("\r\n", lines.ToArray()) + "\r\n";
            // 使用严格 GBK：如果以后新增了无法编码的字符，测试会立即暴露，而不是悄悄变成问号。
            Encoding gbk = Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            return gbk.GetBytes(text);
        }

        /// <summary>生成后读取说明：返回内嵌图片首行在 BAT 中的行号（仅测试使用）。</summary>
        public static string GetPowerShellPreviewLine()
        {
            return EscapeForBatchEcho(ReadUtf8Resource(Ps1Resource).Replace("\r\n", "\n").Replace("\r", "\n").Split('\n')[0]);
        }

        private static List<string> BuildPrepareLines(WallpaperMode mode, string extension, string imageFile)
        {
            List<string> p = new List<string>();
            if (mode == WallpaperMode.Embedded)
            {
                p.Add(":: 以下 Base64 块只包含壁纸图片数据，不包含可执行代码。");
                p.Add(":: 用系统自带 certutil -decode 解码仅为兼容批处理，不会下载任何内容。");
                p.Add("set \"QW_B64=%TEMP%\\Quick-wallpapers_%RANDOM%_%RANDOM%.b64\"");
                // 用 findstr /B /E 只提取“整行仅含 Base64 字符”的数据块。
                // 不能使用 more +N：实测的数据超过约 5 MB 时它会停在 -- More (77%) -- 等待按键。
                p.Add("findstr /R /B /E \"[A-Za-z0-9+/=][A-Za-z0-9+/=]*\" \"%~f0\" > \"%QW_B64%\" 2>nul");
                p.Add("if errorlevel 1 goto :qw_decode_fail");
                p.Add("certutil -decode \"%QW_B64%\" \"%QW_TMP%\" >nul 2>&1");
                p.Add("if errorlevel 1 goto :qw_decode_fail");
                p.Add("if not exist \"%QW_TMP%\" goto :qw_decode_fail");
                p.Add("for %%A in (\"%QW_TMP%\") do if %%~zA LSS 1 goto :qw_decode_fail");
                p.Add("move /y \"%QW_TMP%\" \"%QW_LOCAL_IMAGE%\" >nul");
                p.Add("if errorlevel 1 goto :qw_save_fail");
                p.Add("if not exist \"%QW_LOCAL_IMAGE%\" goto :qw_save_fail");
            }
            else
            {
                p.Add("set \"QW_SRC=%~dp0" + imageFile + "\"");
                p.Add("if not exist \"%QW_SRC%\" goto :qw_source_missing");
                p.Add(":: 从 U 盘复制到当前用户本地硬盘，之后壁纸不再依赖 U 盘。");
                p.Add("copy /y /b \"%QW_SRC%\" \"%QW_TMP%\" >nul");
                p.Add("if errorlevel 1 goto :qw_copy_fail");
                p.Add("if not exist \"%QW_TMP%\" goto :qw_copy_fail");
                p.Add("set \"QW_SRC_SIZE=0\"");
                p.Add("set \"QW_TMP_SIZE=0\"");
                p.Add("for %%A in (\"%QW_SRC%\") do set \"QW_SRC_SIZE=%%~zA\"");
                p.Add("for %%A in (\"%QW_TMP%\") do set \"QW_TMP_SIZE=%%~zA\"");
                p.Add("if not \"%QW_SRC_SIZE%\"==\"%QW_TMP_SIZE%\" goto :qw_copy_fail");
                p.Add("move /y \"%QW_TMP%\" \"%QW_LOCAL_IMAGE%\" >nul");
                p.Add("if errorlevel 1 goto :qw_save_fail");
                p.Add("if not exist \"%QW_LOCAL_IMAGE%\" goto :qw_save_fail");
            }
            return p;
        }

        private static List<string> BuildBase64Lines(byte[] imageBytes)
        {
            string base64 = Convert.ToBase64String(imageBytes);
            List<string> lines = new List<string>();
            for (int i = 0; i < base64.Length; i += Base64LineLength)
            {
                lines.Add(base64.Substring(i, Math.Min(Base64LineLength, base64.Length - i)));
            }
            return lines;
        }

        /// <summary>
        /// 把明文 PowerShell 辅助脚本逐行 echo 到 %TEMP%。cmd 会解释 &amp; | &lt; &gt; % ^，
        /// 所以这里做最小化的透明转义；脚本本身仍然完全可读，不含编码或混淆。
        /// </summary>
        private static string[] BuildPowerShellEchoLines()
        {
            string source = ReadUtf8Resource(Ps1Resource);
            string[] raw = source.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n');
            List<string> rawLines = new List<string>(raw);
            while (rawLines.Count > 0 && rawLines[rawLines.Count - 1].Length == 0) rawLines.RemoveAt(rawLines.Count - 1);
            string[] result = new string[rawLines.Count];
            for (int i = 0; i < rawLines.Count; i++)
            {
                string prefix = i == 0 ? "> \"%QW_PS1%\" echo(" : ">> \"%QW_PS1%\" echo(";
                result[i] = prefix + EscapeForBatchEcho(rawLines[i]);
            }
            return result;
        }

        private static string EscapeForBatchEcho(string line)
        {
            StringBuilder sb = new StringBuilder(line.Length + 16);
            foreach (char c in line)
            {
                switch (c)
                {
                    case '^': sb.Append("^^"); break;
                    case '&': sb.Append("^&"); break;
                    case '|': sb.Append("^|"); break;
                    case '<': sb.Append("^<"); break;
                    case '>': sb.Append("^>"); break;
                    case '%': sb.Append("%%"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string ReplaceCommonTokens(string line, string modeLabel, string scopeLabel, string scopeValue, string extension, string imageFile)
        {
            line = line.Replace("@@MODE_LABEL@@", modeLabel);
            line = line.Replace("@@SCOPE_LABEL@@", scopeLabel);
            line = line.Replace("@@SCOPE@@", scopeValue);
            line = line.Replace("@@EXT@@", extension.TrimStart('.'));
            line = line.Replace("@@IMAGE_FILE@@", imageFile);
            return line;
        }

        private static string NormalizeExtension(string extension)
        {
            if (string.IsNullOrEmpty(extension)) throw new ArgumentException("缺少图片扩展名。", "extension");
            extension = extension.Trim().ToLowerInvariant();
            if (!extension.StartsWith(".")) extension = "." + extension;
            if (extension == ".jpeg") extension = ".jpg";
            if (extension != ".jpg" && extension != ".png" && extension != ".bmp")
                throw new ArgumentException("BAT 只接受 JPG、PNG 或 BMP 工作图片。", "extension");
            return extension;
        }

        private static string ReadUtf8Resource(string name)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(name))
            {
                if (stream == null) throw new InvalidOperationException("缺少内嵌资源: " + name);
                using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false), true))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private static string CreateUniqueFolder(string root)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string baseName = "QuickWallpapers_" + stamp;
            string candidate = Path.Combine(root, baseName);
            int suffix = 2;
            while (Directory.Exists(candidate) || File.Exists(candidate))
            {
                candidate = Path.Combine(root, baseName + "_" + suffix.ToString(CultureInfo.InvariantCulture));
                suffix++;
            }
            Directory.CreateDirectory(candidate);
            return candidate;
        }

        private static void SafeDelete(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); }
            catch { }
        }

        private static void SafeDeleteEmptyFolder(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path) && Directory.GetFileSystemEntries(path).Length == 0)
                    Directory.Delete(path, false);
            }
            catch { }
        }
    }
}
