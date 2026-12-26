using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QuickWallpapers
{
    /// <summary>
    /// 主窗口：上传 → 预览/选项 → 制作 → 完成，四个状态的轻量级单页应用。
    /// 主流程采用 async/await 在后台处理图片和文件，不阻塞 UI 线程；所有异常都转为界面提示。
    /// </summary>
    public sealed class MainForm : Form
    {
        private enum Page
        {
            Landing,
            Preview,
            Result
        }

        private const float DesignWidth = 1000f;
        private const float DesignHeight = 632f;

        private readonly string workspaceDir;
        private float dpiScale = 1f;
        private Page page = Page.Landing;
        private PreparedImage prepared;
        private CompressedImage compressed;
        private GenerationResult lastResult;
        private string outputRoot;
        private DisplayScope scope = DisplayScope.PrimaryOnly;
        private bool processing;
        private bool cleanedUp;

        private UploadZone uploadZone;
        private M3Button btnScopePrimary;
        private M3Button btnScopeAll;
        private ModeCard modeCard;
        private M3Button btnStart;
        private M3Button btnReselect;
        private M3Button btnChangeFolder;
        private M3Button btnOpenFolder;
        private M3Button btnAgain;
        private BusyOverlay busyOverlay;
        private M3Snackbar snackbar;

        public MainForm(string workspaceDir)
        {
            this.workspaceDir = workspaceDir;
            outputRoot = GetDefaultOutputRoot();
            InitializeForm();
            CreateControls();
            page = Page.Landing;
            UpdateControlStates();
        }

        private void InitializeForm()
        {
            Text = "Quick-wallpapers";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UiTheme.Surface;
            ForeColor = UiTheme.OnSurface;
            DoubleBuffered = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            ShowIcon = true;
            ClientSize = new Size((int)DesignWidth, (int)DesignHeight);
            MinimumSize = new Size(900, 560);
            try
            {
                using (Stream iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("QuickWallpapers.Resources.app.ico"))
                {
                    if (iconStream != null) Icon = new Icon(iconStream);
                }
            }
            catch { }

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AllowDrop = false;
        }

        private void CreateControls()
        {
            uploadZone = new UploadZone();
            uploadZone.TabIndex = 0;
            uploadZone.Click += delegate { BeginBrowse(); };
            uploadZone.FilesDropped += UploadZone_FilesDropped;
            Controls.Add(uploadZone);

            btnScopePrimary = new M3Button();
            btnScopePrimary.Segment = SegmentPosition.Left;
            btnScopePrimary.Text = "仅主屏幕";
            btnScopePrimary.Icon = UiIcon.Monitor;
            btnScopePrimary.HasIcon = true;
            btnScopePrimary.Selected = true;
            btnScopePrimary.TabIndex = 0;
            btnScopePrimary.AccessibleName = "仅主屏幕";
            btnScopePrimary.AccessibleDescription = "只在主显示器显示壁纸。已选中。";
            btnScopePrimary.Click += ScopeButton_Click;
            Controls.Add(btnScopePrimary);

            btnScopeAll = new M3Button();
            btnScopeAll.Segment = SegmentPosition.Right;
            btnScopeAll.Text = "全部屏幕";
            btnScopeAll.Icon = UiIcon.Monitors;
            btnScopeAll.HasIcon = true;
            btnScopeAll.Selected = false;
            btnScopeAll.TabIndex = 1;
            btnScopeAll.AccessibleName = "全部屏幕";
            btnScopeAll.AccessibleDescription = "在所有显示器上显示壁纸。未选中。";
            btnScopeAll.Click += ScopeButton_Click;
            Controls.Add(btnScopeAll);

            modeCard = new ModeCard();
            modeCard.TabIndex = 2;
            modeCard.CheckedChanged += ModeCard_CheckedChanged;
            Controls.Add(modeCard);

            btnStart = new M3Button();
            btnStart.Variant = ButtonVariant.Filled;
            btnStart.Text = "开始制作";
            btnStart.Icon = UiIcon.Sparkle;
            btnStart.HasIcon = true;
            btnStart.TabIndex = 3;
            btnStart.Click += BtnStart_Click;
            Controls.Add(btnStart);

            btnReselect = new M3Button();
            btnReselect.Variant = ButtonVariant.Outlined;
            btnReselect.Text = "重新选择";
            btnReselect.Icon = UiIcon.ArrowBack;
            btnReselect.HasIcon = true;
            btnReselect.TabIndex = 4;
            btnReselect.Click += BtnReselect_Click;
            Controls.Add(btnReselect);

            btnChangeFolder = new M3Button();
            btnChangeFolder.Variant = ButtonVariant.Text;
            btnChangeFolder.Text = "更改";
            btnChangeFolder.HasIcon = false;
            btnChangeFolder.TabIndex = 5;
            btnChangeFolder.AccessibleName = "更改保存位置";
            btnChangeFolder.Click += BtnChangeFolder_Click;
            Controls.Add(btnChangeFolder);

            btnOpenFolder = new M3Button();
            btnOpenFolder.Variant = ButtonVariant.Filled;
            btnOpenFolder.Text = "打开文件夹";
            btnOpenFolder.Icon = UiIcon.Folder;
            btnOpenFolder.HasIcon = true;
            btnOpenFolder.TabIndex = 0;
            btnOpenFolder.Click += BtnOpenFolder_Click;
            Controls.Add(btnOpenFolder);

            btnAgain = new M3Button();
            btnAgain.Variant = ButtonVariant.Tonal;
            btnAgain.Text = "继续制作";
            btnAgain.Icon = UiIcon.Restore;
            btnAgain.HasIcon = true;
            btnAgain.TabIndex = 1;
            btnAgain.Click += BtnAgain_Click;
            Controls.Add(btnAgain);

            snackbar = new M3Snackbar();
            Controls.Add(snackbar);

            busyOverlay = new BusyOverlay();
            busyOverlay.Dock = DockStyle.Fill;
            Controls.Add(busyOverlay);
            busyOverlay.BringToFront();
        }

        private string GetDefaultOutputRoot()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop) || !Directory.Exists(desktop))
                desktop = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(desktop)) desktop = Environment.CurrentDirectory;
            return Path.Combine(desktop, "Quick-wallpapers");
        }

        protected override void OnLoad(EventArgs e)
        {
            Program.Trace("MainForm.OnLoad enter");
            base.OnLoad(e);
            dpiScale = GetCurrentDpiScale();
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int targetW = (int)Math.Round(DesignWidth * dpiScale);
            int targetH = (int)Math.Round(DesignHeight * dpiScale);
            // 在 1366×768 等教室常见分辨率上确保初始窗口完整落在工作区内。
            int maxW = Math.Max(640, area.Width - 32);
            int maxH = Math.Max(480, area.Height - 44);
            targetW = Math.Min(targetW, maxW);
            targetH = Math.Min(targetH, maxH);
            ClientSize = new Size(targetW, targetH);
            int minW = Math.Min((int)Math.Round(900 * dpiScale), area.Width - 20);
            int minH = Math.Min((int)Math.Round(570 * dpiScale), area.Height - 30);
            MinimumSize = new Size(Math.Max(640, minW), Math.Max(480, minH));
            LayoutControls();
            Invalidate();
            Program.Trace("MainForm.OnLoad exit");
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            uploadZone.Focus();
        }

        protected override void OnResize(EventArgs e)
        {
            Program.Trace("OnResize enter " + ClientSize);
            base.OnResize(e);
            if (uploadZone != null) LayoutControls();
            Invalidate();
            Program.Trace("OnResize exit");
        }

        private float GetCurrentDpiScale()
        {
            using (Graphics g = CreateGraphics()) return Math.Max(1f, g.DpiX / 96f);
        }

        private int Px(float logical)
        {
            return (int)Math.Round(logical * dpiScale);
        }

        private Rectangle ToPx(float x, float y, float w, float h)
        {
            return new Rectangle(Px(x), Px(y), Math.Max(1, Px(w)), Math.Max(1, Px(h)));
        }

        private void LayoutControls()
        {
            if (uploadZone == null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            Program.Trace("LayoutControls enter " + ClientSize + " page=" + page);
            float s = dpiScale;
            float cw = ClientSize.Width / s;
            float ch = ClientSize.Height / s;

            uploadZone.Visible = page == Page.Landing;
            btnScopePrimary.Visible = page == Page.Preview;
            btnScopeAll.Visible = page == Page.Preview;
            modeCard.Visible = page == Page.Preview;
            btnStart.Visible = page == Page.Preview;
            btnReselect.Visible = page == Page.Preview;
            btnChangeFolder.Visible = page == Page.Preview;
            btnOpenFolder.Visible = page == Page.Result;
            btnAgain.Visible = page == Page.Result;

            if (page == Page.Landing)
            {
                float zoneW = Math.Min(580f, cw - 32f);
                float zoneH = Math.Min(412f, Math.Max(316f, ch - 102f));
                float x = (cw - zoneW) / 2f;
                float top = 68f + Math.Max(8f, (ch - 68f - 44f - zoneH) / 2f);
                uploadZone.Bounds = ToPx(x, top, zoneW, zoneH);
            }
            else if (page == Page.Preview)
            {
                float margin = cw >= 960f ? 40f : 24f;
                float leftW = Math.Max(420f, Math.Min(540f, cw * 0.53f));
                float gap = 26f;
                float rightX = margin + leftW + gap;
                float rightW = cw - rightX - margin;
                if (rightW < 320f) { rightW = 320f; leftW = cw - margin * 2 - gap - rightW; }
                float btnY = ch - 18f - 46f;
                float btnH = 46f;
                float segW = rightW;
                float half = segW / 2f;
                float overlineTop = ch >= 590f ? 78f : 68f;
                float nameTop = overlineTop + 16f;
                float nameH = ch >= 590f ? 46f : 38f;
                float metaTop = nameTop + nameH;
                float dividerY = metaTop + 24f;
                float labelTop = dividerY + 11f;
                float segTop = labelTop + 21f;
                float segH = 43f;
                float modeH = modeCard.AllowCompression ? 138f : 100f;
                float modeTop = segTop + segH + 12f;
                float pathY = modeTop + modeH + 14f;

                btnScopePrimary.Bounds = ToPx(rightX, segTop, half, segH);
                btnScopeAll.Bounds = ToPx(rightX + half, segTop, segW - half, segH);
                modeCard.Bounds = ToPx(rightX, modeTop, rightW, modeH);
                float startW = Math.Min(196f, rightW * 0.54f);
                float gapW = 10f;
                btnStart.Bounds = ToPx(rightX, btnY, startW, btnH);
                btnReselect.Bounds = ToPx(rightX + startW + gapW, btnY, rightW - startW - gapW, btnH);
                btnChangeFolder.Bounds = ToPx(rightX + rightW - 64f, pathY + 4f, 64f, 34f);
            }
            else if (page == Page.Result)
            {
                ResultLayout layout = ComputeResultLayout(cw, ch);
                btnOpenFolder.Bounds = ToPx(layout.OpenButton.X, layout.OpenButton.Y, layout.OpenButton.Width, layout.OpenButton.Height);
                btnAgain.Bounds = ToPx(layout.AgainButton.X, layout.AgainButton.Y, layout.AgainButton.Width, layout.AgainButton.Height);
            }

            if (snackbar != null)
            {
                snackbar.SetBottomInset(18f);
                if (snackbar.Visible) snackbar.Relayout();
            }
            busyOverlay.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            Program.Trace("LayoutControls exit");
        }

        private sealed class ResultLayout
        {
            public RectangleF Circle;
            public RectangleF Title;
            public RectangleF Description;
            public RectangleF Card;
            public RectangleF OpenButton;
            public RectangleF AgainButton;
            public RectangleF Hint;
            public bool Compact;
            public float CardWidth;
            public int FileCount;
        }

        private ResultLayout ComputeResultLayout(float cw, float ch)
        {
            ResultLayout r = new ResultLayout();
            bool compact = ch < 590f;
            r.Compact = compact;
            r.FileCount = lastResult == null ? 0 : lastResult.Files.Count;
            float circle = compact ? 64f : 76f;
            float circleTitleGap = compact ? 10f : 12f;
            float titleH = compact ? 34f : 38f;
            float titleDescGap = compact ? 2f : 4f;
            float descH = compact ? 24f : 28f;
            float descCardGap = compact ? 14f : 18f;
            float cardW = Math.Min(620f, cw - 72f);
            float cardH = 72f + r.FileCount * 28f;
            float cardBtnGap = compact ? 16f : 22f;
            float btnH = compact ? 44f : 46f;
            float btnHintGap = compact ? 10f : 14f;
            float hintH = 22f;
            float stackH = circle + circleTitleGap + titleH + titleDescGap + descH + descCardGap + cardH + cardBtnGap + btnH + btnHintGap + hintH;
            float top = 68f + Math.Max(2f, (ch - 68f - stackH) / 2f);
            r.Circle = new RectangleF((cw - circle) / 2f, top, circle, circle);
            float y = r.Circle.Bottom + circleTitleGap;
            r.Title = new RectangleF(40f, y, cw - 80f, titleH);
            y = r.Title.Bottom + titleDescGap;
            r.Description = new RectangleF(40f, y, cw - 80f, descH);
            y = r.Description.Bottom + descCardGap;
            r.Card = new RectangleF((cw - cardW) / 2f, y, cardW, cardH);
            r.CardWidth = cardW;
            y = r.Card.Bottom + cardBtnGap;
            float openW = compact ? 166f : 178f;
            float againW = compact ? 132f : 142f;
            float gap = 12f;
            float totalW = openW + gap + againW;
            float bx = (cw - totalW) / 2f;
            r.OpenButton = new RectangleF(bx, y, openW, btnH);
            r.AgainButton = new RectangleF(bx + openW + gap, y, againW, btnH);
            y += btnH + btnHintGap;
            r.Hint = new RectangleF(40f, y, cw - 80f, hintH);
            return r;
        }

        private void UpdateControlStates()
        {
            if (uploadZone == null) return;
            bool compressing = modeCard.Busy;
            bool anyBusy = processing || compressing;
            uploadZone.Enabled = !processing;
            btnScopePrimary.Enabled = !anyBusy;
            btnScopeAll.Enabled = !anyBusy;
            modeCard.Enabled = !processing;
            btnStart.Enabled = page == Page.Preview && prepared != null && !anyBusy;
            btnReselect.Enabled = !anyBusy;
            btnChangeFolder.Enabled = !anyBusy;
            btnOpenFolder.Enabled = !processing;
            btnAgain.Enabled = !processing;
            btnScopePrimary.Selected = scope == DisplayScope.PrimaryOnly;
            btnScopeAll.Selected = scope == DisplayScope.AllDisplays;
            btnScopePrimary.AccessibleDescription = "只在主显示器显示壁纸。" + (btnScopePrimary.Selected ? "已选中。" : "未选中。");
            btnScopeAll.AccessibleDescription = "在所有显示器上显示壁纸。" + (btnScopeAll.Selected ? "已选中。" : "未选中。");
            if (modeCard != null) modeCard.TabStop = page == Page.Preview && modeCard.AllowCompression && !anyBusy;
        }

        // ---------------------------------------------------------------
        // 上传与读取
        // ---------------------------------------------------------------
        private void BeginBrowse()
        {
            if (processing || page != Page.Landing) return;
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "选择壁纸图片";
                dialog.Filter = "支持的图片|*.jpg;*.jpeg;*.png;*.bmp;*.webp|JPEG 图片|*.jpg;*.jpeg|PNG 图片|*.png|BMP 图片|*.bmp|WebP 图片|*.webp|所有文件|*.*";
                dialog.CheckFileExists = true;
                dialog.Multiselect = false;
                dialog.RestoreDirectory = true;
                dialog.AutoUpgradeEnabled = true;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    LoadImageAsync(dialog.FileName);
                }
            }
        }

        private void UploadZone_FilesDropped(object sender, string[] files)
        {
            if (processing || page != Page.Landing || files == null || files.Length == 0) return;
            string chosen = null;
            foreach (string file in files)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (Array.IndexOf(ImageLimits.AllowedExtensions, ext) >= 0) { chosen = file; break; }
            }
            if (chosen == null)
            {
                ShowSnackbar("仅支持 JPG、PNG、BMP、WebP 格式的图片。", SnackbarKind.Error, 5000);
                return;
            }
            LoadImageAsync(chosen);
        }

        private async void LoadImageAsync(string path)
        {
            if (processing) return;
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (Array.IndexOf(ImageLimits.AllowedExtensions, ext) < 0)
                {
                    ShowSnackbar("仅支持 JPG、PNG、BMP、WebP 格式的图片。", SnackbarKind.Error, 5000);
                    return;
                }
                FileInfo info = new FileInfo(path);
                if (!info.Exists)
                {
                    ShowSnackbar("找不到所选文件，它可能已被移动或删除。", SnackbarKind.Error, 5000);
                    return;
                }
                if (info.Length <= 0)
                {
                    ShowSnackbar("这个文件是空的，无法作为图片使用。", SnackbarKind.Error, 5000);
                    return;
                }
                if (info.Length > ImageLimits.MaxUploadBytes)
                {
                    ShowSnackbar("图片超过 100 MB 的大小限制，请压缩或换一张图片。", SnackbarKind.Error, 6000);
                    return;
                }

                TryClearWorkspaceFiles();
                ShowOverlay("正在读取图片…", "正在检查文件格式并生成预览");
                PreparedImage loaded = await Task.Run(() => ImageService.Prepare(path, workspaceDir));
                prepared = loaded;
                compressed = null;
                lastResult = null;
                scope = DisplayScope.PrimaryOnly;
                modeCard.AllowCompression = !prepared.IsEmbedded;
                modeCard.Busy = false;
                modeCard.CompressedFits = false;
                modeCard.CompressionSummary = string.Empty;
                modeCard.Checked = false;
                page = Page.Preview;
                UpdateControlStates();
                HideOverlay();
                LayoutControls();
                Invalidate();
                btnStart.Focus();
            }
            catch (ImageValidationException ex)
            {
                HideOverlay();
                ShowSnackbar(ex.Message, SnackbarKind.Error, 6500);
            }
            catch (Exception)
            {
                HideOverlay();
                ShowSnackbar("读取图片失败，请确认文件是有效的图片后重试。", SnackbarKind.Error, 6000);
            }
            finally
            {
                // 如果读取失败没有任何异常（例如按钮被禁用），也确保遮罩不会遗留。
                if (processing) HideOverlay();
                if (page == Page.Landing) uploadZone.Focus();
            }
        }

        private async void ModeCard_CheckedChanged(object sender, EventArgs e)
        {
            if (prepared == null || page != Page.Preview || processing || modeCard.Busy) return;
            if (!modeCard.Checked)
            {
                // 关闭压缩时保留已经生成的压缩副本，重新开启可直接复用。
                modeCard.CompressedFits = false;
                modeCard.CompressionSummary = string.Empty;
                modeCard.Busy = false;
                UpdateControlStates();
                Invalidate();
                return;
            }
            if (compressed != null)
            {
                ApplyCompressedState(compressed);
                UpdateControlStates();
                Invalidate();
                return;
            }

            modeCard.Busy = true;
            modeCard.CompressedFits = false;
            modeCard.CompressionSummary = string.Empty;
            UpdateControlStates();
            Invalidate();
            try
            {
                CompressedImage result = await Task.Run(() => ImageService.CompressToFit(prepared, workspaceDir));
                if (prepared == null || page != Page.Preview) return;
                compressed = result;
                ApplyCompressedState(result);
                // 压缩成功时卡片自身已经显示大小与单文件模式，无需再用 Snackbar 覆盖底部操作按钮。
                if (result.Size > ImageLimits.EmbeddedLimit)
                    ShowSnackbar("压缩后仍超过 5 MB，将按大图模式生成，请把两份文件一起拷贝。", SnackbarKind.Info, 5200);
            }
            catch (ImageValidationException ex)
            {
                modeCard.Checked = false;
                modeCard.Busy = false;
                modeCard.CompressedFits = false;
                modeCard.CompressionSummary = string.Empty;
                ShowSnackbar(ex.Message, SnackbarKind.Error, 6500);
            }
            catch (Exception)
            {
                modeCard.Checked = false;
                modeCard.Busy = false;
                modeCard.CompressedFits = false;
                modeCard.CompressionSummary = string.Empty;
                ShowSnackbar("压缩图片失败，请关闭压缩开关后按大图模式制作。", SnackbarKind.Error, 6000);
            }
            finally
            {
                modeCard.Busy = false;
                UpdateControlStates();
                LayoutControls();
                Invalidate();
            }
        }

        private void ApplyCompressedState(CompressedImage result)
        {
            modeCard.CompressedFits = result.Size <= ImageLimits.EmbeddedLimit;
            modeCard.CompressionSummary = ImageService.FormatBytes(result.Size) + " · " + result.Width + " × " + result.Height;
        }

        private void ScopeButton_Click(object sender, EventArgs e)
        {
            if (processing || modeCard.Busy) return;
            scope = sender == btnScopeAll ? DisplayScope.AllDisplays : DisplayScope.PrimaryOnly;
            UpdateControlStates();
            Invalidate();
        }

        private async void BtnStart_Click(object sender, EventArgs e)
        {
            if (prepared == null || processing || modeCard.Busy) return;

            string workPath = prepared.WorkingPath;
            string ext = prepared.WorkingExtension;
            WallpaperMode mode = prepared.IsEmbedded ? WallpaperMode.Embedded : WallpaperMode.External;
            if (!prepared.IsEmbedded)
            {
                if (modeCard.Checked && compressed != null)
                {
                    workPath = compressed.Path;
                    ext = ".jpg";
                    mode = compressed.Size <= ImageLimits.EmbeddedLimit ? WallpaperMode.Embedded : WallpaperMode.External;
                }
                else
                {
                    mode = WallpaperMode.External;
                }
            }

            GenerationRequest request = new GenerationRequest();
            request.WorkingImagePath = workPath;
            request.Extension = ext;
            request.Mode = mode;
            request.Scope = scope;
            request.OutputRoot = outputRoot;

            ShowOverlay("正在制作…", "正在生成 BAT 并写入文件");
            try
            {
                GenerationResult result = await Task.Run(() => BatGenerator.Generate(request));
                lastResult = result;
                page = Page.Result;
                UpdateControlStates();
                HideOverlay();
                LayoutControls();
                Invalidate();
                if (result.Mode == WallpaperMode.External)
                    ShowSnackbar("大图模式已生成，请把 BAT 和配套图片一起拷贝。", SnackbarKind.Info, 5200);
                btnOpenFolder.Focus();
            }
            catch (UnauthorizedAccessException)
            {
                HideOverlay();
                ShowSnackbar("没有权限写入所选位置，请点击“更改”换一个文件夹。", SnackbarKind.Error, 6500);
                btnChangeFolder.Focus();
            }
            catch (DirectoryNotFoundException)
            {
                HideOverlay();
                ShowSnackbar("保存位置不存在，请点击“更改”重新选择文件夹。", SnackbarKind.Error, 6000);
            }
            catch (IOException ex)
            {
                HideOverlay();
                ShowSnackbar(FriendlyGenerationError(ex), SnackbarKind.Error, 6500);
            }
            catch (Exception ex)
            {
                HideOverlay();
                ShowSnackbar("生成失败：" + FriendlyGenerationError(ex), SnackbarKind.Error, 6500);
            }
            finally
            {
                if (processing) HideOverlay();
            }
        }

        private static string FriendlyGenerationError(Exception ex)
        {
            string message = ex == null ? string.Empty : (ex.Message ?? string.Empty);
            if (message.IndexOf("space", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("disk", StringComparison.OrdinalIgnoreCase) >= 0)
                return "磁盘空间不足，请清理空间或换一个保存位置。";
            return "无法写入保存位置，请检查磁盘空间和文件夹权限后重试。";
        }

        private void BtnReselect_Click(object sender, EventArgs e)
        {
            if (processing || modeCard.Busy) return;
            ResetToLanding();
        }

        private void BtnAgain_Click(object sender, EventArgs e)
        {
            if (processing) return;
            ResetToLanding();
        }

        private void ResetToLanding()
        {
            ClearPrepared();
            lastResult = null;
            compressed = null;
            modeCard.AllowCompression = false;
            modeCard.Busy = false;
            modeCard.CompressedFits = false;
            modeCard.CompressionSummary = string.Empty;
            modeCard.Checked = false;
            page = Page.Landing;
            TryClearWorkspaceFiles();
            UpdateControlStates();
            LayoutControls();
            Invalidate();
            uploadZone.Focus();
        }

        private void BtnChangeFolder_Click(object sender, EventArgs e)
        {
            if (processing || modeCard.Busy) return;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择保存生成文件的文件夹（可以直接选择 U 盘）";
                dialog.ShowNewFolderButton = true;
                if (!string.IsNullOrEmpty(outputRoot) && Directory.Exists(outputRoot)) dialog.SelectedPath = outputRoot;
                else
                {
                    string existing = outputRoot;
                    while (!string.IsNullOrEmpty(existing) && !Directory.Exists(existing))
                        existing = Path.GetDirectoryName(existing);
                    if (!string.IsNullOrEmpty(existing)) dialog.SelectedPath = existing;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    outputRoot = dialog.SelectedPath;
                    Invalidate();
                }
            }
        }

        private void BtnOpenFolder_Click(object sender, EventArgs e)
        {
            if (lastResult == null || !Directory.Exists(lastResult.FolderPath)) return;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = "explorer.exe";
                info.Arguments = "\"" + lastResult.FolderPath + "\"";
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch
            {
                ShowSnackbar("无法打开文件夹，请手动前往保存位置查看。", SnackbarKind.Error, 5000);
            }
        }

        // ---------------------------------------------------------------
        // 状态、遮罩与清理
        // ---------------------------------------------------------------
        private void ShowOverlay(string title, string detail)
        {
            processing = true;
            UpdateControlStates();
            busyOverlay.ShowBusy(title, detail);
        }

        private void HideOverlay()
        {
            processing = false;
            busyOverlay.HideBusy();
            UpdateControlStates();
            if (uploadZone != null && page == Page.Landing) uploadZone.Focus();
        }

        private void ShowSnackbar(string message, SnackbarKind kind, int milliseconds)
        {
            if (snackbar == null) return;
            snackbar.Present(message, kind, milliseconds);
        }

        private void ClearPrepared()
        {
            if (prepared != null)
            {
                if (prepared.PreviewBitmap != null)
                {
                    try { prepared.PreviewBitmap.Dispose(); } catch { }
                }
                prepared = null;
            }
        }

        private void TryClearWorkspaceFiles()
        {
            try
            {
                if (!Directory.Exists(workspaceDir)) return;
                foreach (string file in Directory.GetFiles(workspaceDir))
                {
                    try { File.Delete(file); } catch { }
                }
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (processing || (modeCard != null && modeCard.Busy))
            {
                e.Cancel = true;
                ShowSnackbar("正在处理图片或生成文件，请稍候再关闭窗口。", SnackbarKind.Info, 2800);
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            Cleanup();
        }

        private void Cleanup()
        {
            if (cleanedUp) return;
            cleanedUp = true;
            ClearPrepared();
            try { if (Directory.Exists(workspaceDir)) Directory.Delete(workspaceDir, true); } catch { }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.O && page == Page.Landing && !processing)
            {
                e.SuppressKeyPress = true;
                BeginBrowse();
            }
            else if (e.KeyCode == Keys.Escape && page == Page.Preview && !processing && !modeCard.Busy)
            {
                e.SuppressKeyPress = true;
                BtnReselect_Click(btnReselect, EventArgs.Empty);
            }
        }

        // ---------------------------------------------------------------
        // 绘制：主背景、顶栏与各页面
        // ---------------------------------------------------------------
        protected override void OnPaint(PaintEventArgs e)
        {
            Program.Trace("OnPaint enter page=" + page);
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float s = dpiScale;
            float cw = ClientSize.Width / s;
            float ch = ClientSize.Height / s;
            g.ScaleTransform(s, s);
            g.Clear(UiTheme.Surface);
            // 装饰色面只放在首页；预览/结果页保持纯 Surface，保证不透明子控件与背景无缝融合。
            if (page == Page.Landing) DrawAmbientBackground(g, cw, ch);
            DrawTopBar(g, cw);
            if (page == Page.Landing) DrawLandingFooter(g, cw, ch);
            else if (page == Page.Preview && prepared != null) DrawPreviewPage(g, cw, ch);
            else if (page == Page.Result && lastResult != null) DrawResultPage(g, cw, ch);
            Program.Trace("OnPaint exit");
        }

        private void DrawAmbientBackground(Graphics g, float cw, float ch)
        {
            // 两块极低对比度的同色系圆形色面，呼应 MD3 的 tonal surface，不抢上传入口的注意力。
            using (SolidBrush topRight = new SolidBrush(UiTheme.Alpha(UiTheme.PrimaryContainer, 64)))
                g.FillEllipse(topRight, cw - 305f, -235f, 520f, 520f);
            using (SolidBrush bottomLeft = new SolidBrush(UiTheme.Alpha(UiTheme.TertiaryContainer, 58)))
                g.FillEllipse(bottomLeft, -195f, ch - 205f, 380f, 380f);
        }

        private void DrawTopBar(Graphics g, float cw)
        {
            float margin = cw >= 960f ? 40f : 24f;
            RectangleF mark = new RectangleF(margin, 15f, 36f, 36f);
            UiDrawing.FillRoundRect(g, mark, 12f, UiTheme.Primary);
            UiDrawing.DrawIcon(g, UiIcon.AddBox, new RectangleF(mark.X + 7f, mark.Y + 7f, 22f, 22f), UiTheme.OnPrimary, 1.9f);

            Font brand = UiTheme.Font(22f, FontStyle.Bold);
            RectangleF brandRect = new RectangleF(margin + 47f, 12f, 360f, 42f);
            UiDrawing.DrawText(g, "Quick-wallpapers", brand, UiTheme.OnSurface, brandRect, TextAnchor.Left, false, false);

            string chipText = "开源 · 完全离线";
            Font chipFont = UiTheme.Font(12f, FontStyle.Bold);
            SizeF chipTextSize;
            using (Graphics tmp = CreateGraphics()) chipTextSize = tmp.MeasureString(chipText, chipFont, 400, StringFormat.GenericTypographic);
            float chipW = 14f + 15f + 6f + chipTextSize.Width + 15f;
            RectangleF chip = new RectangleF(cw - margin - chipW, 18f, chipW, 30f);
            UiDrawing.FillRoundRect(g, chip, 15f, UiTheme.SecondaryContainer);
            UiDrawing.DrawIcon(g, UiIcon.Shield, new RectangleF(chip.X + 13f, chip.Y + 8f, 14f, 14f), UiTheme.OnSecondaryContainer, 2f);
            UiDrawing.DrawText(g, chipText, chipFont, UiTheme.OnSecondaryContainer, new RectangleF(chip.X + 33f, chip.Y, chipTextSize.Width + 4f, chip.Height), TextAnchor.Left, false, false);
        }

        private void DrawLandingFooter(Graphics g, float cw, float ch)
        {
            float margin = cw >= 960f ? 40f : 24f;
            string text = "图片只在本机处理 · 不联网 · 不上传";
            Font font = UiTheme.Font(12.2f, FontStyle.Regular);
            SizeF size;
            using (Graphics tmp = CreateGraphics()) size = tmp.MeasureString(text, font, 600, StringFormat.GenericTypographic);
            float totalW = 16f + 7f + size.Width;
            float x = (cw - totalW) / 2f;
            float y = ch - 36f;
            using (SolidBrush b = new SolidBrush(UiTheme.OnSurfaceVariant))
            {
                UiDrawing.DrawIcon(g, UiIcon.Shield, new RectangleF(x, y + 2f, 15f, 15f), UiTheme.Alpha(UiTheme.OnSurfaceVariant, 220), 2f);
                UiDrawing.DrawText(g, text, font, UiTheme.OnSurfaceVariant, new RectangleF(x + 22f, y, size.Width + 4f, 20f), TextAnchor.Left, false, false);
            }
            string version = "v1.0.0 · MIT";
            Font small = UiTheme.Font(11.5f, FontStyle.Regular);
            UiDrawing.DrawText(g, version, small, UiTheme.Alpha(UiTheme.OnSurfaceVariant, 190), new RectangleF(cw - margin - 100f, ch - 34f, 100f, 18f), TextAnchor.Right, false, false);
        }

        private void DrawPreviewPage(Graphics g, float cw, float ch)
        {
            float margin = cw >= 960f ? 40f : 24f;
            float leftW = Math.Max(420f, Math.Min(540f, cw * 0.53f));
            float gap = 26f;
            float rightX = margin + leftW + gap;
            float rightW = cw - rightX - margin;
            if (rightW < 320f) { rightW = 320f; leftW = cw - margin * 2 - gap - rightW; }
            float btnY = ch - 18f - 46f;
            float cardTop = ch >= 590f ? 78f : 68f;
            float cardBottom = btnY - 10f;

            // 左侧预览画框：深色舞台 + 圆角裁切 + 柔和阴影。
            RectangleF frame = new RectangleF(margin, cardTop, leftW, cardBottom - cardTop);
            UiDrawing.DrawShadow(g, RectangleF.Inflate(frame, -1.5f, -1.5f), 28f, 4, 34);
            UiDrawing.FillRoundRect(g, frame, 28f, Color.FromArgb(0x21, 0x1F, 0x26));
            RectangleF stage = new RectangleF(frame.X + 13f, frame.Y + 13f, frame.Width - 26f, frame.Height - 26f);
            using (GraphicsPath stagePath = UiDrawing.RoundedRect(stage, 20f))
            {
                using (SolidBrush stageBrush = new SolidBrush(Color.FromArgb(0x2B, 0x28, 0x31)))
                    g.FillPath(stageBrush, stagePath);
                DrawPreviewImage(g, stage, stagePath);
            }
            using (Pen innerLine = new Pen(UiTheme.Alpha(Color.White, 20), 1f))
            using (GraphicsPath frameLine = UiDrawing.RoundedRect(frame, 28f))
                g.DrawPath(innerLine, frameLine);

            // 右侧信息区。
            float overlineTop = ch >= 590f ? 78f : 68f;
            float nameTop = overlineTop + 16f;
            float nameH = ch >= 590f ? 46f : 38f;
            float metaTop = nameTop + nameH;
            float dividerY = metaTop + 24f;
            float labelTop = dividerY + 11f;
            float segTop = labelTop + 21f;
            float segH = 43f;
            float modeH = modeCard.AllowCompression ? 138f : 100f;
            float modeTop = segTop + segH + 12f;
            float pathY = modeTop + modeH + 14f;

            UiDrawing.DrawText(g, "已选择图片", UiTheme.Font(11.8f, FontStyle.Bold), UiTheme.Primary,
                new RectangleF(rightX, overlineTop, rightW, 18f), TextAnchor.Left, false, false);
            UiDrawing.DrawText(g, prepared.OriginalFileName, UiTheme.Font(19.5f, FontStyle.Bold), UiTheme.OnSurface,
                new RectangleF(rightX, nameTop, rightW, nameH), TextAnchor.Left, true, true);

            string meta = prepared.Width.ToString() + " × " + prepared.Height.ToString() + "  ·  " +
                ImageService.FormatBytes(prepared.OriginalSize) + "  ·  " +
                (prepared.WasConverted ? "WebP → " + prepared.WorkingFormat : prepared.OriginalFormat);
            UiDrawing.DrawText(g, meta, UiTheme.Font(12.5f, FontStyle.Regular), UiTheme.OnSurfaceVariant,
                new RectangleF(rightX, metaTop, rightW, 20f), TextAnchor.Left, false, true);

            using (Pen divider = new Pen(UiTheme.Alpha(UiTheme.OutlineVariant, 150), 1f))
                g.DrawLine(divider, rightX, dividerY, rightX + rightW, dividerY);

            UiDrawing.DrawText(g, "显示范围", UiTheme.Font(12.5f, FontStyle.Bold), UiTheme.OnSurfaceVariant,
                new RectangleF(rightX, labelTop, rightW, 20f), TextAnchor.Left, false, false);
            // 分段按钮由子控件绘制；这里仅绘制 “保存位置” 标签/路径与少量说明。
            UiDrawing.DrawText(g, "保存位置", UiTheme.Font(11.5f, FontStyle.Bold), UiTheme.OnSurfaceVariant,
                new RectangleF(rightX, pathY, rightW - 68f, 17f), TextAnchor.Left, false, false);
            UiDrawing.DrawText(g, outputRoot, UiTheme.Font(12.2f, FontStyle.Regular), UiTheme.OnSurface,
                new RectangleF(rightX, pathY + 17f, rightW - 68f, 22f), TextAnchor.Left, false, true);
        }

        private void DrawPreviewImage(Graphics g, RectangleF stage, GraphicsPath stagePath)
        {
            if (prepared == null || prepared.PreviewBitmap == null) return;
            // 透明 PNG 在深色棋盘格上更容易辨认；不透明图片也可作为低调的舞台纹理。
            Color c1 = Color.FromArgb(0x34, 0x31, 0x3B);
            Color c2 = Color.FromArgb(0x2B, 0x28, 0x31);
            using (SolidBrush b1 = new SolidBrush(c1)) using (SolidBrush b2 = new SolidBrush(c2))
            {
                const float tile = 18f;
                int rows = (int)Math.Ceiling(stage.Height / tile);
                int cols = (int)Math.Ceiling(stage.Width / tile);
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++)
                        if (((r + c) & 1) == 0)
                            g.FillRectangle(b1, stage.X + c * tile, stage.Y + r * tile, Math.Min(tile, stage.Right - (stage.X + c * tile)), Math.Min(tile, stage.Bottom - (stage.Y + r * tile)));
            }
            Bitmap img = prepared.PreviewBitmap;
            float pad = 14f;
            float availW = stage.Width - pad * 2f;
            float availH = stage.Height - pad * 2f;
            float scale = Math.Min(availW / img.Width, availH / img.Height);
            float dw = img.Width * scale, dh = img.Height * scale;
            RectangleF target = new RectangleF(stage.X + (stage.Width - dw) / 2f, stage.Y + (stage.Height - dh) / 2f, dw, dh);
            GraphicsState state = g.Save();
            try
            {
                g.SetClip(stagePath, CombineMode.Intersect);
                using (ImageAttributes attrs = new ImageAttributes())
                {
                    attrs.SetWrapMode(WrapMode.TileFlipXY);
                    // 给浮在舞台上的图片加一圈低调阴影，避免白底图片与深色背景贴在一起。
                    using (SolidBrush soft = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                    {
                        using (GraphicsPath shadow = UiDrawing.RoundedRect(new RectangleF(target.X - 3f, target.Y + 4f, target.Width + 6f, target.Height + 2f), 13f))
                            g.FillPath(soft, shadow);
                    }
                    using (GraphicsPath imgPath = UiDrawing.RoundedRect(target, 12f))
                    {
                        g.SetClip(imgPath, CombineMode.Intersect);
                        Rectangle destRect = Rectangle.Round(target);
                        g.DrawImage(img, destRect, 0f, 0f, (float)img.Width, (float)img.Height, GraphicsUnit.Pixel, attrs);
                    }
                }
            }
            finally { g.Restore(state); }
            using (Pen border = new Pen(UiTheme.Alpha(Color.White, 26), 1f))
            using (GraphicsPath borderPath = UiDrawing.RoundedRect(target, 12f))
                g.DrawPath(border, borderPath);
        }

        private void DrawResultPage(Graphics g, float cw, float ch)
        {
            ResultLayout r = ComputeResultLayout(cw, ch);

            // 成功徽标：PrimaryContainer 圆形 + 实心勾选图标。
            UiDrawing.FillRoundRect(g, r.Circle, r.Circle.Width / 2f, UiTheme.PrimaryContainer);
            float inner = r.Circle.Width * 0.57f;
            RectangleF checkRect = new RectangleF(r.Circle.X + (r.Circle.Width - inner) / 2f, r.Circle.Y + (r.Circle.Height - inner) / 2f, inner, inner);
            UiDrawing.DrawIcon(g, UiIcon.CheckCircle, checkRect, UiTheme.Primary, 2f);

            UiDrawing.DrawText(g, "制作完成", UiTheme.Font(r.Compact ? 25f : 28f, FontStyle.Bold), UiTheme.OnSurface, r.Title, TextAnchor.Center, false, false);
            string desc = lastResult.Mode == WallpaperMode.Embedded
                ? "已生成单文件 BAT，拷贝到 U 盘即可使用。"
                : "已生成 BAT 和配套图片，请将两者一起拷贝到 U 盘。";
            UiDrawing.DrawText(g, desc, UiTheme.Font(14.2f, FontStyle.Regular), UiTheme.OnSurfaceVariant, r.Description, TextAnchor.Center, false, true);

            // 结果卡片：文件夹信息 + 每个生成文件的大小。
            UiDrawing.DrawShadow(g, RectangleF.Inflate(r.Card, -1f, -1f), 24f, 2, 22);
            UiDrawing.FillRoundRect(g, r.Card, 24f, UiTheme.SurfaceContainerLow);
            UiDrawing.DrawRoundRect(g, RectangleF.Inflate(r.Card, -0.5f, -0.5f), 24f, UiTheme.Alpha(UiTheme.OutlineVariant, 135), 1f);

            RectangleF folderTile = new RectangleF(r.Card.X + 18f, r.Card.Y + 13f, 34f, 34f);
            UiDrawing.FillRoundRect(g, folderTile, 11f, UiTheme.SecondaryContainer);
            UiDrawing.DrawIcon(g, UiIcon.Folder, new RectangleF(folderTile.X + 8f, folderTile.Y + 8f, 18f, 18f), UiTheme.OnSecondaryContainer, 1.9f);
            UiDrawing.DrawText(g, Path.GetFileName(lastResult.FolderPath), UiTheme.Font(13f, FontStyle.Bold), UiTheme.OnSurface,
                new RectangleF(r.Card.X + 62f, r.Card.Y + 9f, r.Card.Width - 80f, 22f), TextAnchor.Left, false, true);
            UiDrawing.DrawText(g, lastResult.FolderPath, UiTheme.Font(11.4f, FontStyle.Regular), UiTheme.OnSurfaceVariant,
                new RectangleF(r.Card.X + 62f, r.Card.Y + 29f, r.Card.Width - 80f, 18f), TextAnchor.Left, false, true);
            using (Pen divider = new Pen(UiTheme.Alpha(UiTheme.OutlineVariant, 150), 1f))
                g.DrawLine(divider, r.Card.X + 18f, r.Card.Y + 55f, r.Card.Right - 18f, r.Card.Y + 55f);

            float rowY = r.Card.Y + 63f;
            Font fileFont = UiTheme.Font(12.5f, FontStyle.Bold);
            Font sizeFont = UiTheme.Font(11.8f, FontStyle.Regular);
            foreach (GeneratedFile file in lastResult.Files)
            {
                UiDrawing.DrawIcon(g, UiIcon.FileCode, new RectangleF(r.Card.X + 19f, rowY + 4f, 18f, 18f), UiTheme.Primary, 1.9f);
                UiDrawing.DrawText(g, file.Name, fileFont, UiTheme.OnSurface,
                    new RectangleF(r.Card.X + 46f, rowY, r.Card.Width - 170f, 28f), TextAnchor.Left, false, true);
                UiDrawing.DrawText(g, ImageService.FormatBytes(file.Size), sizeFont, UiTheme.OnSurfaceVariant,
                    new RectangleF(r.Card.Right - 118f, rowY, 100f, 28f), TextAnchor.Right, false, false);
                rowY += 28f;
            }

            // 底部安全说明。
            string hint = "本地生成  ·  离线运行  ·  无网络请求  ·  无启动项";
            Font hintFont = UiTheme.Font(11.8f, FontStyle.Regular);
            SizeF hintSize;
            using (Graphics tmp = CreateGraphics()) hintSize = tmp.MeasureString(hint, hintFont, 700, StringFormat.GenericTypographic);
            float hintX = (cw - (16f + 7f + hintSize.Width)) / 2f;
            UiDrawing.DrawIcon(g, UiIcon.Shield, new RectangleF(hintX, r.Hint.Y + 3f, 15f, 15f), UiTheme.Alpha(UiTheme.Primary, 200), 2f);
            UiDrawing.DrawText(g, hint, hintFont, UiTheme.OnSurfaceVariant, new RectangleF(hintX + 22f, r.Hint.Y, hintSize.Width + 4f, r.Hint.Height), TextAnchor.Left, false, false);
        }
    }
}
