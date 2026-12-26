# 测试说明

测试都位于本目录，不会进入发布 EXE。测试需要在 Windows 上运行。

## 1. 核心测试 + UI 集成测试（不会修改当前壁纸）

先构建发布版，然后在本目录编译并运行：

```powershell
cd Quick-wallpapers
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\tests\run-core-ui.ps1
```

`run-core-ui.ps1` 会把最新 EXE 与第三方 DLL 复制到 `tests/bin/`，用 .NET Framework 的 `csc.exe` 编译
`QWCoreTests.exe`、`UiHarness.exe`、`BatHarness.exe`，依次运行前两者，输出若干行 `PASS`/`FAIL` 和最终
`RESULT passed=… failed=…`。截图保存在 `tests/bin/ui-*/screens/`，生成文件在 `tests/bin/ui-*/outputs/`。

- 核心测试（`QWCoreTests.cs`）：66 项断言，包括 2600×2000 随机噪声 BMP 压缩压力测试（约数秒）。
- UI 集成（`UiHarness.cs`）：50 项断言，在真实 WinForms 消息循环中驱动实际 `MainForm`，约 18 秒；包含 4 项焦点环状态断言，不会写入真实壁纸设置。

## 2. 真实 BAT 运行时测试（会临时修改当前用户壁纸）

请在一台**可以临时更换壁纸的测试机**上，用普通（非沙箱）的 PowerShell / 终端运行；脚本内部会记录并在
`finally` 中恢复原 `Wallpaper/WallpaperStyle/TileWallpaper`、AppData 副本和测试产生的临时文件。

依赖：Python 3、Pillow（仅测试脚本用；运行软件本身不需要 Python）。`BatHarness.exe` 由 `run-core-ui.ps1` 编译。

```powershell
cd Quick-wallpapers
python .\tests\run_bat_tests.py
```

断言 29 项：中文+空格路径、小图内嵌、大图 + 图片、全部屏幕、真实设置壁纸、注册表、AppData 副本哈希、恢复默认、
重复运行、损坏 BAT、漏拷图片、TEMP 清理。脚本最后打印 `RESULT passed=… failed=…`。

注意：

- 不要在机房公用电脑上随意运行会修改壁纸的测试；测试的 `finally` 恢复逻辑假设运行期间没有其他人同时改壁纸。
- 测试需要当前进程能直接运行 `fltmc`（通常是管理员终端）；否则生成的 BAT 会尝试 UAC 提权并等待确认。
- 若测试意外中断，可按本目录脚本的 `finally` 逻辑手动恢复，或运行生成的 BAT 的 `--restore --no-pause`。

### 近 5 MB 上限冒烟（可选）

为控制仓库体积，交付包不附带 4.8 MB 的噪声素材；可自行用 Pillow/numpy 生成一张 4,835,558 字节左右的高熵 JPEG
（例如 2300×1500 RGB 随机数组、无子采样、JPEG quality 80），保存为 `tests/assets/near5mb-noise.jpg`。
用 `BatHarness.exe` 生成 `small` 模式的 BAT 后，在正常用户令牌下运行 `QuickWallpaper.bat --no-pause`，
确认退出码 0、AppData `wallpaper.jpg` 哈希一致、TEMP 无残留。最终验证用时约 13 秒。

## 文件说明

| 文件 | 说明 |
| --- | --- |
| `QWCoreTests.cs` | 核心库断言 |
| `UiHarness.cs` | WinForms UI 集成测试与截图 |
| `BatHarness.cs` | 调用发布版 `BatGenerator` 生成测试 BAT 的命令行小工具 |
| `run_bat_tests.py` | 真实 Windows 壁纸运行时测试 + 恢复逻辑 |
| `capture_window.py` | 开发时视觉检查辅助：只截取指定 Quick-wallpapers 窗口的屏幕矩形（CUA 截图在此主机 150% DPI 下失败时的回退） |
| `assets/` | 中文文件名 PNG、6 MB BMP、不透明/透明 WebP 等测试素材 |
| `run-core-ui.ps1` | 编译并运行核心与 UI 测试的一键脚本（英文消息，纯 ASCII） |
| `bin/`、`out/` | 运行产物；已在 .gitignore 中忽略 |

真实 BAT 测试中的错误路径样本会被复制到 `tests/bin/runtime-*/` 下，方便查看生成的日志与脚本。
