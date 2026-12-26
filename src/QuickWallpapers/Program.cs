using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace QuickWallpapers
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Trace("Main enter");
            // 必须先挂载解析器，再让任何代码触碰到 ImageSharp 类型。
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbeddedLibrary;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Trace("ThreadException: " + e.Exception); ShowUnexpected(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                Trace("UnhandledException: " + e.ExceptionObject);
                ShowUnexpected(e.ExceptionObject as Exception);
            };

            string workspace = CreateWorkspace();
            if (workspace == null)
            {
                ShowUnexpected(new IOException("无法创建临时工作目录，请检查用户对临时目录或程序所在目录的写入权限。"));
                return 1;
            }
            try
            {
                Trace("workspace created: " + workspace);
                Trace("before MainForm ctor");
                using (MainForm form = new MainForm(workspace))
                {
                    Trace("before Application.Run");
                    Application.Run(form);
                    Trace("after Application.Run");
                }
                return 0;
            }
            catch (Exception ex)
            {
                Trace("Main catch: " + ex);
                ShowUnexpected(ex);
                return 1;
            }
            finally
            {
                try { if (Directory.Exists(workspace)) Directory.Delete(workspace, true); } catch { }
                UiTheme.DisposeFonts();
            }
        }

        /// <summary>
        /// 选择可写的临时工作目录。极少数教室电脑会限制 %TEMP% 写入，
        /// 此时依次回退到 LocalAppData 和程序同目录，避免软件一启动就失败。
        /// </summary>
        private static string CreateWorkspace()
        {
            string folderName = "Quick-wallpapers-app-" + System.Diagnostics.Process.GetCurrentProcess().Id + "-" + Guid.NewGuid().ToString("N");
            System.Collections.Generic.List<string> candidates = new System.Collections.Generic.List<string>();
            try { candidates.Add(Path.Combine(Path.GetTempPath(), folderName)); } catch { }
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrEmpty(local)) candidates.Add(Path.Combine(local, "Quick-wallpapers", "work", folderName));
            }
            catch { }
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrEmpty(baseDir)) candidates.Add(Path.Combine(baseDir, ".quick-wallpapers-work", folderName));
            }
            catch { }

            foreach (string candidate in candidates)
            {
                try
                {
                    Directory.CreateDirectory(candidate);
                    return candidate;
                }
                catch { }
            }
            return null;
        }

        internal static void Trace(string message)
        {
#if QW_TRACE
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "Quick-wallpapers-trace.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\r\n");
            }
            catch { }
#endif
        }

        /// <summary>
        /// 从嵌入资源加载 WebP 解码所需的纯托管 DLL（gzip 压缩以减小 EXE 体积）。
        /// 不向系统目录或注册表释放 DLL，不联网、不落地到磁盘。
        /// </summary>
        private static Assembly ResolveEmbeddedLibrary(object sender, ResolveEventArgs e)
        {
            try
            {
                string simpleName = new AssemblyName(e.Name).Name;
                string resourceName = "QuickWallpapers.Libs." + simpleName + ".dll.gz";
                using (Stream compressed = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (compressed == null) return null;
                    using (GZipStream gzip = new GZipStream(compressed, CompressionMode.Decompress))
                    using (MemoryStream memory = new MemoryStream())
                    {
                        byte[] buffer = new byte[81920];
                        int read;
                        while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0) memory.Write(buffer, 0, read);
                        return Assembly.Load(memory.ToArray());
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static void ShowUnexpected(Exception ex)
        {
            try
            {
                string log = Path.Combine(Path.GetTempPath(), "Quick-wallpapers-error.log");
                File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + (ex == null ? "(null)" : ex.ToString()) + "\r\n\r\n");
            }
            catch { }
            string message = "软件遇到意外错误，当前操作未完成。请重试；如果问题持续出现，请重新打开 Quick-wallpapers。";
            if (ex != null && !string.IsNullOrEmpty(ex.Message)) message += "\r\n\r\n" + ex.Message;
            try
            {
                MessageBox.Show(message, "Quick-wallpapers", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch { }
        }
    }
}
