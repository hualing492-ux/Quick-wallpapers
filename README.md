# Quick-wallpapers

> 轻量、离线、开源的 Windows 快捷壁纸更换工具 —— 上传图片、生成脚本、U 盘双击运行，三步完成。

![Quick-wallpapers 首页](docs/images/landing.png)

Quick-wallpapers 面向学生和教室多媒体电脑场景：在任意 Windows 电脑上选一张图片，生成可独立运行的
`QuickWallpaper.bat`；把它（大图模式还要带上同目录的图片）拷到 U 盘，到目标电脑上双击，就能把桌面壁纸
换成自定义图片。壁纸会复制到目标电脑的本地硬盘并写入当前用户设置，**拔掉 U 盘、注销或重启后仍然生效**。

## 直接下载

- **绿色版应用本体（推荐）**：[点击下载 Quick-wallpapers.exe](https://github.com/hualing492-ux/Quick-wallpapers/releases/download/v1.0.1/Quick-wallpapers.exe)
- **完整离线包（源码 + EXE + 文档 + 测试）**：[点击下载 Quick-wallpapers-v1.0.1-win.zip](https://github.com/hualing492-ux/Quick-wallpapers/releases/download/v1.0.1/Quick-wallpapers-v1.0.1-win.zip)
- **所有版本与更新记录**：[GitHub Releases](https://github.com/hualing492-ux/Quick-wallpapers/releases)
- **校验文件**：[SHA256SUMS.txt](https://github.com/hualing492-ux/Quick-wallpapers/releases/download/v1.0.1/SHA256SUMS.txt)，下载后可核对 EXE 的 SHA-256。

> GitHub 仓库页面右侧的 **Releases** 区域也列出了这些文件，其中 `Quick-wallpapers.exe` 即应用本体，不需要下载源代码或自行编译。

## 功能亮点

- **极简三步**：上传图片 → 预览并点击“开始制作” → 拷贝到 U 盘运行。
- **严格 MD3 视觉**：Material Design 3 基线浅色配色、圆角、状态层、涟漪、Snackbar、分段按钮、Switch、柔和阴影。
- **格式完整**：JPG、PNG、BMP、WebP；WebP 在 Windows 7/8 或没有系统 WebP 解码器的 Win10 上也能用（内嵌纯托管解码器）。
- **智能双模式**：≤ 5 MB 生成单个内嵌 Base64 的 BAT；> 5 MB 生成 BAT + 配套图片。
- **可选压缩**：大图可在界面中一键压到 5 MB 以内，变成单文件 BAT；自动搜索 JPEG 质量并必要时下采样。
- **多显示器**：默认仅主屏幕，可切换全部屏幕；Win8+ 使用 `IDesktopWallpaper`，Win7 双屏使用合成图像回退。
- **编码兼容**：BAT 使用 ANSI/GBK（936 代码页），兼容中文路径、中文用户名与 Win7 cmd。
- **安全透明**：无在线请求、无启动项、无服务、无驻留、无混淆/加密；只写壁纸相关的 HKCU 项。
- **可选恢复**：BAT 完成后按 `Y` 即可恢复 Windows 默认壁纸，也可用 `--restore` 非交互调用。
- **还原软件提示**：检测到冰点还原、影子系统等常见还原软件/服务时给出明确提醒，不阻止正常设置。
- **单文件绿色版**：主程序 `Quick-wallpapers.exe` 约 1.4 MB，无需安装；生成的 BAT 不需要额外运行库。

## 快速开始

1. 在 Windows 10/11（已自带 .NET Framework 4.8）上直接双击下载好的 `Quick-wallpapers.exe`（或完整包中的 `dist/Quick-wallpapers.exe`）。
   - Windows 7 SP1 请先安装 .NET Framework 4.8（或至少 4.7.2）；Windows 8/8.1 请安装 .NET Framework 4.8。
   - 主程序为 AnyCPU，不区分 32/64 位；主程序本身以标准用户权限运行。
2. 点击或拖拽一张图片到首页的上传区域。
3. 在预览页确认图片、显示范围和模式，点击 **开始制作**。默认保存到 `桌面\Quick-wallpapers\`，可在“保存位置”旁点击“更改”直接选择 U 盘。
4. 在完成页点击 **打开文件夹**。小图模式只需复制 `QuickWallpaper.bat`；大图模式必须同时复制 `QuickWallpaper.bat` 和 `QuickWallpaper.<图片扩展名>`。
5. 到目标 Windows 电脑上双击 `QuickWallpaper.bat`。看到 `[完成]` 后即可拔出 U 盘。

> 如果 BAT 提示需要管理员权限，请按提示允许；取消或提权不可用时，脚本会打印提示并自动降级为当前用户设置。
> 详细图文步骤、参数和常见问题见 [docs/使用说明.md](docs/使用说明.md)。

## 两种生成模式

| 模式 | 图片大小（按 Windows 的 MB = MiB 计算） | 生成内容 | 拷贝提示 |
| --- | --- | --- | --- |
| 小图模式 | ≤ 5 MB（≤ 5,242,880 字节） | 仅 `QuickWallpaper.bat`，图片 Base64 内嵌 | 只复制 BAT |
| 大图模式 | > 5 MB 且 ≤ 100 MB | `QuickWallpaper.bat` + `QuickWallpaper.jpg/.png/.bmp` | **两个文件必须一起复制到同一文件夹** |

在 > 5 MB 的预览页会显示“压缩到 5 MB 以内（推荐）”开关。开启后，程序会先尝试保持原分辨率、
自动寻找能压到 5 MB 以内的最高 JPEG 质量；仍超出时才逐步缩小分辨率。压缩成功后界面会切换为
“小图模式 · 单文件 BAT”，并显示实际压缩后的大小与分辨率。

![大图预览与压缩开关](docs/images/preview-large.png)
![大图压缩后切换为单文件模式](docs/images/preview-compressed.png)

## 生成文件的工作方式

生成的 `QuickWallpaper.bat` 是**明文 GBK 文本**，可直接用记事本打开审阅。它只做下面几件事：

1. 通过 `fltmc` 检测是否管理员；不是则用明文 PowerShell `Start-Process -Verb RunAs` 请求一次 UAC。
2. 小图模式用 `findstr` 提取文件中仅含 Base64 字符的图片块，再用系统自带 `certutil -decode` 解码；
   大图模式把同目录的 `QuickWallpaper.<ext>` 用 `copy /y /b` 复制到 `%APPDATA%\Quick-wallpapers\`。
3. 只修改 `HKCU\Control Panel\Desktop` 下的 `Wallpaper`、`WallpaperStyle=10`、`TileWallpaper=0`。
4. 生成临时明文 PowerShell 辅助脚本，调用 `SystemParametersInfo(SPI_SETDESKWALLPAPER, …, SPIF_UPDATEINIFILE|SPIF_SENDCHANGE)`；
   Win8+ 再用 `IDesktopWallpaper` 精确处理“仅主屏幕/全部屏幕”，Win7 双屏用合成图像回退。
5. 显示每一步的中文进度与 `[完成]`；30 秒内可按 `Y` 恢复默认壁纸，按 `N` 退出。
6. 删除自己的临时脚本/解码文件，不留常驻进程。

所有图片数据都来自本地文件；BAT **没有任何网络命令**（`http/https`、`bitsadmin`、`certutil -urlcache` 均不存在），
不含 `powershell -enc`、不写启动项、不创建服务/计划任务。完整安全边界与白名单步骤见
[docs/杀毒软件白名单说明.md](docs/杀毒软件白名单说明.md)。

### 命令行参数（给生成出来的 BAT）

| 命令 | 作用 |
| --- | --- |
| `QuickWallpaper.bat` | 正常交互运行：显示进度，结束后等待 30 秒让用户选择是否恢复默认 |
| `QuickWallpaper.bat --no-pause` | 非交互运行：完成后直接退出，`0` 成功、非 `0` 失败，适合自动化 |
| `QuickWallpaper.bat --restore` | 恢复 Windows 默认壁纸；可加 `--no-pause` |

示例：`QuickWallpaper.bat --restore --no-pause`。

## 持久化与恢复

- 壁纸副本：`%APPDATA%\Quick-wallpapers\wallpaper.<jpg|png|bmp>`（Windows 7 同样存在 `%APPDATA%`）。
- 注册表：仅 `HKCU\Control Panel\Desktop` 的 `Wallpaper`、`WallpaperStyle`、`TileWallpaper`。
- 不引用 U 盘路径：复制成功后，壁纸显示与 U 盘是否插入无关；系统重启后由 HKCU 的本地路径恢复。
- “恢复默认”使用 `%WINDIR%\Web\Wallpaper\Windows\img0.jpg`；若被厂商替换/移除则提示用户在 Windows 设置中手动选择。
- 检测还原软件只读取已知服务和卸载注册表项，**不会**尝试关闭、卸载或绕过还原卡；如果机房启用了冰点还原等，
  重启后可能被还原，这是还原策略本身的行为，需要联系机房管理员。

## 截图

| 小图预览 | 透明 WebP 自动转 PNG |
| --- | --- |
| ![小图预览](docs/images/preview-small.png) | ![透明 WebP 预览](docs/images/preview-webp.png) |

| 小图生成完成 | 大图生成完成 |
| --- | --- |
| ![小图生成完成](docs/images/result-small.png) | ![大图生成完成](docs/images/result-large.png) |

## 兼容性

| 项目 | 状态 |
| --- | --- |
| Windows 10 Pro 19045 x64 + .NET Framework 4.8 | **已实机验证**：界面、压缩、两种 BAT、中文路径、实际设壁纸、恢复、错误路径 |
| 高 DPI（150%）与最小窗口 | 已验证 150% 实际桌面截图；96 DPI 下覆盖 1000×632 与 900×570 紧凑布局 |
| Windows 11 | 按同一 .NET Framework 4.7.2+ / Win32 API 设计；未在本次环境实机运行 |
| Windows 7 SP1 / 8 / 8.1 | 提供 Win7 多屏合成回退与 ANSI/GBK、PowerShell 2.0 兼容写法；本次未在对应系统实机运行 |
| 32 位 / 64 位 | 主程序与生成脚本均为 AnyCPU/与位数无关；本次在 x64 上验证 |
| 物理多显示器 | 实现 Win8+ `IDesktopWallpaper` 主屏/全屏逻辑及 Win7 回退；本次环境只有单屏，未做真实双屏目视验证 |
| 实际重启/注销后的持久化 | API 调用带 `SPIF_UPDATEINIFILE`，副本在 AppData、设置在 HKCU；本次未真实重启电脑验证 |

更细的验证记录和未覆盖项见 [docs/测试报告.md](docs/测试报告.md)。

## 从源码构建

环境：Windows + .NET Framework 4.7.2 或更高版本的 `csc.exe`（Windows 10/11 自带 .NET Framework 4.8 即可），
无需安装 Visual Studio、.NET SDK 或任何 NuGet 包（依赖 DLL 已放在 `third_party/lib/`）。

```powershell
cd Quick-wallpapers
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Clean
```

输出：`dist\Quick-wallpapers.exe`（单文件，内嵌 WebP 解码库、BAT/PS1 模板、BAT 模板和图标）。
构建脚本会打印文件大小与 SHA-256。

项目结构：

```text
Quick-wallpapers/
├─ dist/Quick-wallpapers.exe        编译好的绿色版
├─ src/QuickWallpapers/              C# 源码（C# 5 / WinForms 自绘 MD3）
│  ├─ Resources/BatTemplate.txt      BAT 明文模板（运行期写入 GBK）
│  ├─ Resources/ApplyWallpaper.ps1   临时 PowerShell 辅助脚本模板（明文）
│  ├─ Controls/                      MD3 按钮、上传区、模式卡片、Snackbar、遮罩
│  ├─ BatGenerator.cs                两种模式脚本生成与原子写出
│  ├─ ImageService.cs / WebPCodec.cs 图片校验、预览、WebP 转码、压缩
│  └─ MainForm.cs                    状态机、异步流程与全部页面绘制
├─ third_party/                      内嵌 DLL、许可与来源说明
├─ tests/                            核心/UI/真实 BAT 自动化测试与测试素材
├─ docs/                             图文使用说明、白名单说明、测试报告、截图
├─ build.ps1                         一键构建
├─ LICENSE                           MIT
└─ README.md
```

关键逻辑均有中文注释。代码不依赖 WinForms 设计器文件，全部界面由 GDI+ 自绘以保证 Win7–Win11 外观一致。

## 测试

交付前已运行三类自动化测试，最终版本汇总见 [docs/测试报告.md](docs/测试报告.md)：

- **66 项核心测试**：四类图片读取/WebP 透明通道/错误校验、压缩、BAT 静态安全扫描、Base64 原文还原、输出文件。
- **50 项 UI 集成测试**：真实 `MainForm` 消息循环内的上传、预览、范围切换、压缩、错误重试、两种生成模式、焦点环状态与清理。
- **29 项真实 Windows BAT 运行时测试**：小图/大图实跑、中文目录、注册表与本地副本、恢复默认、损坏/缺图错误路径；
  另验证了 4.8 MB 噪声 JPEG 内嵌到 6.6 MB BAT 时仍可正确设置（约 13 秒，结束后恢复测试前壁纸）。

测试脚本在 `tests/`。其中真实 BAT 测试会临时修改当前用户的壁纸并在 `finally` 中恢复，建议只在测试机运行；
运行方法见 [tests/README.md](tests/README.md)。

## 开源与许可

- 本项目：MIT License，见 [LICENSE](LICENSE)。
- 第三方组件与许可：见 [third_party/NOTICE.md](third_party/NOTICE.md) 及 `third_party/licenses/`。
- GitHub 仓库：<https://github.com/hualing492-ux/Quick-wallpapers>（公开仓库，MIT License）。
- 没有代码签名证书：主程序与生成的 BAT 均未签名，SmartScreen 可能提示“未知发布者”；处理方式及正式发布建议见白名单说明。
