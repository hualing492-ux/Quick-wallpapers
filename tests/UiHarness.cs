using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using QuickWallpapers;

/// <summary>
/// UI 集成测试：在真实 WinForms 消息循环中驱动 MainForm 的异步主流程，
/// 覆盖上传校验、预览、模式切换、压缩、生成、错误处理与状态截图。
/// 通过反射访问私有字段，仅用于测试，不会进入发布 EXE。
/// </summary>
internal static class UiHarness
{
    private static MainForm form;
    private static Type formType;
    private static string root;
    private static string work;
    private static string shots;
    private static string cleanupWorkspace;
    private static int passed;
    private static int failed;
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
        {
            try
            {
                string candidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, new AssemblyName(e.Name).Name + ".dll");
                if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
            }
            catch { }
            return null;
        };
        root = args.Length > 0 ? args[0] : Environment.CurrentDirectory;
        // 可选第二个参数：把测试运行目录放到虚拟盘（例如 X:\QuickWallpapers-Demo），
        // 这样用于文档的界面截图不会包含真实用户名或本机工作目录。
        work = args.Length > 1 ? args[1] : Path.Combine(root, "tests", "bin", "ui-" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        shots = Path.Combine(work, "screens");
        Directory.CreateDirectory(shots);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        formType = typeof(MainForm);
        string workspace = Path.Combine(work, "workspace");
        Directory.CreateDirectory(workspace);
        form = new MainForm(workspace);
        formType = form.GetType();
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(20, 20);
        form.ShowInTaskbar = false;
        form.Shown += async delegate
        {
            try
            {
                await RunAll();
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine("UNCAUGHT " + ex);
            }
            finally
            {
                try { form.Close(); } catch { }
            }
        };
        Application.Run(form);
        if (!string.IsNullOrEmpty(cleanupWorkspace))
            Check(!Directory.Exists(cleanupWorkspace), "关闭窗口后清理临时工作目录");
        Console.WriteLine("RESULT passed=" + passed + " failed=" + failed + " work=" + work);
        return failed == 0 ? 0 : 1;
    }

    private static async Task RunAll()
    {
        string assets = Path.Combine(root, "tests", "assets");
        string small = Path.Combine(assets, "中文 文件名.png");
        string large = Path.Combine(assets, "大图测试.bmp");
        string webp = Path.Combine(assets, "透明图形.webp");
        string outputRoot = Path.Combine(work, "outputs");
        Directory.CreateDirectory(outputRoot);
        form.Activate();
        await Task.Delay(250);
        Application.DoEvents();

        Check(PageName() == "Landing", "初始页面为上传首页");
        Check(Get<UploadZone>("uploadZone").Visible, "首页只显示上传入口");
        Check(!Get<M3Button>("btnStart").Visible && !Get<ModeCard>("modeCard").Visible, "首页不显示制作控件");
        Snapshot("01-landing.png");
        SetField("outputRoot", outputRoot);

        // 非支持格式的文件被拖入：给出错误提示并停留在首页。
        string gif = Path.Combine(work, "animated.gif");
        File.WriteAllBytes(gif, new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 });
        Invoke("UploadZone_FilesDropped", new object[] { new object(), new string[] { gif } });
        await Task.Delay(80);
        M3Snackbar snack = Get<M3Snackbar>("snackbar");
        Check(snack.Visible && snack.Kind == SnackbarKind.Error && snack.Message.Contains("仅支持"), "拖入 GIF 时显示明确错误提示");
        Check(PageName() == "Landing", "拒绝 GIF 后仍停留在首页");
        snack.Dismiss();
        await WaitUntil(delegate { return !snack.Visible; }, 1500);

        // 1) 小图：读取→预览→显示范围切换→保存位置非法→失败→重试→成功。
        Invoke("LoadImageAsync", new object[] { small });
        Check(await WaitUntil(delegate { return PageName() == "Preview" && !GetField<bool>("processing"); }, 15000), "小图读取后进入预览页");
        PreparedImage prepared = GetField<PreparedImage>("prepared");
        Check(prepared != null && prepared.OriginalFileName == "中文 文件名.png", "预览页保留原始中文文件名");
        Check(prepared != null && prepared.Width == 960 && prepared.Height == 540, "预览页显示正确像素信息");
        ModeCard mode = Get<ModeCard>("modeCard");
        Check(mode.Visible && mode.AllowCompression == false && mode.EffectiveEmbedded, "小图模式卡片显示单文件内嵌模式");
        Check(Get<M3Button>("btnStart").Enabled && Get<M3Button>("btnStart").Visible, "预览后开始制作按钮可用");
        Check(Get<M3Button>("btnScopePrimary").Selected && !Get<M3Button>("btnScopeAll").Selected, "默认显示范围为仅主屏幕");
        await Task.Delay(120);
        Snapshot("02-preview-small.png");

        // v1.0.1 回归：按钮获得键盘焦点时，焦点环必须完整画在按钮内部，不能出现被裁剪的椭圆弧残片。
        M3Button btnReselect = Get<M3Button>("btnReselect");
        btnReselect.Focus();
        await Task.Delay(180);
        Check(btnReselect.Focused, "重新选择按钮可获得焦点（Outlined 焦点环）");
        Snapshot("09-focus-outlined.png");
        M3Button btnStartFocus = Get<M3Button>("btnStart");
        btnStartFocus.Focus();
        await Task.Delay(180);
        Check(btnStartFocus.Focused, "开始制作按钮可获得焦点（Filled 焦点环）");
        Snapshot("10-focus-filled.png");
        M3Button btnScopeAllFocus = Get<M3Button>("btnScopeAll");
        btnScopeAllFocus.Focus();
        await Task.Delay(180);
        Check(btnScopeAllFocus.Focused, "分段按钮可获得焦点（分段焦点环）");
        Snapshot("11-focus-segment.png");
        btnStartFocus.Focus();
        await Task.Delay(100);

        Get<M3Button>("btnScopeAll").PerformClick();
        await Task.Delay(80);
        Check(GetField<DisplayScope>("scope") == DisplayScope.AllDisplays && Get<M3Button>("btnScopeAll").Selected && !Get<M3Button>("btnScopePrimary").Selected, "可切换到全部屏幕");
        Get<M3Button>("btnScopePrimary").PerformClick();
        await Task.Delay(80);
        Check(GetField<DisplayScope>("scope") == DisplayScope.PrimaryOnly, "可切回仅主屏幕");

        string blocked = Path.Combine(work, "blocked-output");
        File.WriteAllText(blocked, "not a directory");
        SetField("outputRoot", blocked);
        Get<M3Button>("btnStart").PerformClick();
        Check(await WaitUntil(delegate { return !GetField<bool>("processing") && PageName() == "Preview" && Get<M3Snackbar>("snackbar").Visible; }, 8000), "保存位置不可写时返回预览并提示");
        Check(PageName() == "Preview" && Get<M3Snackbar>("snackbar").Kind == SnackbarKind.Error, "保存失败给出错误 Snackbar 且不跳转结果页");
        string failMessage = Get<M3Snackbar>("snackbar").Message;
        Check(failMessage.Contains("没有权限") || failMessage.Contains("无法写入") || failMessage.Contains("保存位置"), "保存失败提示可理解", failMessage);
        Get<M3Snackbar>("snackbar").Dismiss();
        await WaitUntil(delegate { return !Get<M3Snackbar>("snackbar").Visible; }, 1500);
        SetField("outputRoot", outputRoot);
        Get<M3Button>("btnStart").PerformClick();
        Check(await WaitUntil(delegate { return PageName() == "Result" && !GetField<bool>("processing"); }, 20000), "重试后小图生成成功并进入完成页");
        GenerationResult smallResult = GetField<GenerationResult>("lastResult");
        Check(smallResult != null && smallResult.Mode == WallpaperMode.Embedded && smallResult.Scope == DisplayScope.PrimaryOnly, "小图生成结果状态正确");
        Check(smallResult != null && smallResult.Files.Count == 1 && File.Exists(smallResult.BatPath), "小图仅生成一个 BAT 文件");
        Check(Get<M3Button>("btnOpenFolder").Visible && Get<M3Button>("btnAgain").Visible, "完成页显示打开文件夹与继续制作");
        await Task.Delay(150);
        Snapshot("03-result-small.png");

        Get<M3Button>("btnAgain").PerformClick();
        await Task.Delay(150);
        Check(PageName() == "Landing" && GetField<PreparedImage>("prepared") == null, "继续制作返回首页并清理预览");

        // 2) 大图：压缩开关 → 成功压缩 → 小图内嵌结果 → 全部屏幕。
        Invoke("LoadImageAsync", new object[] { large });
        Check(await WaitUntil(delegate { return PageName() == "Preview" && !GetField<bool>("processing"); }, 20000), "大图读取后进入预览页");
        mode = Get<ModeCard>("modeCard");
        Check(mode.AllowCompression && !mode.Checked && !mode.EffectiveEmbedded, "超过 5 MB 时显示大图模式和压缩开关");
        Check(Get<M3Button>("btnStart").Enabled, "大图未压缩时可直接按大图模式制作");
        await Task.Delay(150);
        Snapshot("04-preview-large.png");

        // 模式卡片在点击后也会获得焦点；确认其焦点环内缩、完整，不被外边界裁剪。
        mode.Focus();
        await Task.Delay(180);
        Check(mode.Focused, "压缩模式卡片可获得焦点（模式卡片焦点环）");
        Snapshot("12-focus-mode-card.png");
        Get<M3Button>("btnStart").Focus();
        await Task.Delay(100);

        // 最小窗口尺寸下仍应保持完整布局：所有控件不出界，压缩卡片与底部主按钮之间留出保存位置说明。
        Size originalSize = form.Size;
        form.Size = new Size(900, 570);
        await Task.Delay(220);
        bool inside = true;
        foreach (Control c in form.Controls)
        {
            if (!c.Visible) continue;
            if (c.Left < 0 || c.Top < 0 || c.Right > form.ClientSize.Width + 1 || c.Bottom > form.ClientSize.Height + 1) inside = false;
        }
        Check(inside, "最小窗口尺寸下预览页控件不越界");
        Check(mode.Bottom + 53 <= Get<M3Button>("btnStart").Top, "紧凑布局下模式卡片、保存位置与主按钮互不重叠", "modeBottom=" + mode.Bottom + " btnTop=" + Get<M3Button>("btnStart").Top);
        await Task.Delay(100);
        Snapshot("04b-preview-compact.png");
        form.Size = originalSize;
        await Task.Delay(220);

        ClickModeCard();
        Check(await WaitUntil(delegate { return !mode.Busy && mode.Checked && GetField<CompressedImage>("compressed") != null; }, 30000), "压缩开关后台任务完成");
        CompressedImage compressed = GetField<CompressedImage>("compressed");
        Check(compressed != null && compressed.Size <= ImageLimits.EmbeddedLimit, "压缩结果不超过 5 MB", compressed == null ? "null" : compressed.Size.ToString());
        Check(mode.CompressedFits && mode.EffectiveEmbedded && mode.CompressionSummary.Length > 0, "压缩成功后卡片切换为单文件模式");
        Check(Get<M3Button>("btnStart").Enabled, "压缩完成后开始制作按钮恢复可用");
        await Task.Delay(150);
        Snapshot("05-preview-large-compressed.png");

        // 关闭再打开：应直接复用压缩结果。
        ClickModeCard();
        await Task.Delay(300);
        Check(!mode.Checked && !mode.EffectiveEmbedded && !mode.Busy, "关闭压缩后回到大图模式");
        ClickModeCard();
        await Task.Delay(350);
        Check(mode.Checked && mode.EffectiveEmbedded && !mode.Busy, "重新打开压缩时复用已有结果而不重新编码");

        Get<M3Button>("btnScopeAll").PerformClick();
        Get<M3Button>("btnStart").PerformClick();
        Check(await WaitUntil(delegate { return PageName() == "Result" && !GetField<bool>("processing"); }, 25000), "压缩后的小图生成成功");
        GenerationResult compressedResult = GetField<GenerationResult>("lastResult");
        Check(compressedResult != null && compressedResult.Mode == WallpaperMode.Embedded && compressedResult.Scope == DisplayScope.AllDisplays, "压缩大图以单文件内嵌+全部屏幕生成");
        Check(compressedResult != null && compressedResult.Files.Count == 1 && File.Exists(compressedResult.BatPath), "压缩后仅输出 BAT");
        if (compressedResult != null)
        {
            string bat = File.ReadAllText(compressedResult.BatPath, Encoding.GetEncoding(936));
            Check(bat.Contains("set \"QW_SCOPE=all\"") && bat.Contains("findstr /R /B /E"), "压缩结果的 BAT 含全部屏幕与内嵌数据");
        }
        await Task.Delay(150);
        Snapshot("06-result-compressed.png");

        Get<M3Button>("btnAgain").PerformClick();
        await Task.Delay(150);

        // 3) 大图不压缩：BAT + 图片文件。
        Invoke("LoadImageAsync", new object[] { large });
        Check(await WaitUntil(delegate { return PageName() == "Preview" && !GetField<bool>("processing"); }, 20000), "再次选择大图成功");
        mode = Get<ModeCard>("modeCard");
        Check(mode.AllowCompression && !mode.Checked, "重新选择大图时压缩开关默认关闭");
        SetField("outputRoot", outputRoot);
        Get<M3Button>("btnStart").PerformClick();
        Check(await WaitUntil(delegate { return PageName() == "Result" && !GetField<bool>("processing"); }, 25000), "大图模式生成成功");
        GenerationResult largeResult = GetField<GenerationResult>("lastResult");
        Check(largeResult != null && largeResult.Mode == WallpaperMode.External && largeResult.Files.Count == 2, "大图结果包含 BAT 和配套图片");
        Check(largeResult != null && File.Exists(Path.Combine(largeResult.FolderPath, "QuickWallpaper.bmp")), "配套图片写在 BAT 同目录");
        await Task.Delay(150);
        Snapshot("07-result-large.png");

        Get<M3Button>("btnAgain").PerformClick();
        await Task.Delay(150);

        // 4) WebP（含透明通道）读取与转码。
        Invoke("LoadImageAsync", new object[] { webp });
        Check(await WaitUntil(delegate { return PageName() == "Preview" && !GetField<bool>("processing"); }, 20000), "透明 WebP 读取后进入预览页");
        PreparedImage webpImage = GetField<PreparedImage>("prepared");
        Check(webpImage != null && webpImage.WasConverted && webpImage.WorkingFormat == "PNG" && webpImage.WorkingExtension == ".png", "透明 WebP 自动转成 PNG 工作文件");
        Check(webpImage != null && webpImage.IsEmbedded && !Get<ModeCard>("modeCard").AllowCompression, "转码后的 WebP 按实际大小进入小图模式");
        await Task.Delay(150);
        Snapshot("08-preview-webp.png");

        Get<M3Button>("btnReselect").PerformClick();
        await Task.Delay(200);
        Check(PageName() == "Landing", "重新选择返回上传首页");

        // 5) 记录工作目录，RunAll 返回后由 Shown 处理器关闭窗口；消息循环退出后再检查清理。
        cleanupWorkspace = GetField<string>("workspaceDir");
    }

    private static void ClickModeCard()
    {
        ModeCard card = Get<ModeCard>("modeCard");
        MethodInfo onClick = typeof(ModeCard).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
        onClick.Invoke(card, new object[] { EventArgs.Empty });
    }

    private static string PageName()
    {
        return GetField<object>("page").ToString();
    }

    private static T Get<T>(string field) where T : class
    {
        return (T)formType.GetField(field, Flags).GetValue(form);
    }

    private static T GetField<T>(string field)
    {
        return (T)formType.GetField(field, Flags).GetValue(form);
    }

    private static void SetField(string field, object value)
    {
        formType.GetField(field, Flags).SetValue(form, value);
    }

    private static void Invoke(string method, object[] args)
    {
        formType.GetMethod(method, Flags).Invoke(form, args);
    }

    private static async Task<bool> WaitUntil(Func<bool> condition, int timeoutMs)
    {
        DateTime start = DateTime.UtcNow;
        while (!condition())
        {
            if ((DateTime.UtcNow - start).TotalMilliseconds > timeoutMs) return false;
            await Task.Delay(40);
        }
        return true;
    }

    private static void Check(bool condition, string name, string detail = "")
    {
        if (condition) { passed++; Console.WriteLine("PASS " + name); }
        else { failed++; Console.WriteLine("FAIL " + name + (detail.Length > 0 ? " :: " + detail : "")); }
    }

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

    private static void Snapshot(string fileName)
    {
        form.Refresh();
        Application.DoEvents();
        string path = Path.Combine(shots, fileName);
        try
        {
            using (Bitmap bmp = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    IntPtr hdc = g.GetHdc();
                    bool ok = PrintWindow(form.Handle, hdc, 2);
                    g.ReleaseHdc(hdc);
                    if (!ok) form.DrawToBitmap(bmp, new Rectangle(0, 0, form.Width, form.Height));
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("SNAPSHOT ERROR " + fileName + ": " + ex.Message);
        }
    }
}
