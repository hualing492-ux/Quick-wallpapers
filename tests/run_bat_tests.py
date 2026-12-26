"""Real Windows end-to-end tests for generated BAT files.

Run this script with the normal (unsandboxed) user token, because it applies and
restores the desktop wallpaper. It records the original HKCU wallpaper values
and AppData payload and restores both in a finally block.
"""
import ctypes
import hashlib
import os
import shutil
import subprocess
import sys
import time
import winreg


ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "tests", "assets")
BIN = os.path.join(ROOT, "tests", "bin")
HARNESS = os.path.join(BIN, "BatHarness.exe")
TIMESTAMP = time.strftime("%Y%m%d_%H%M%S")
RUN = os.path.join(BIN, "runtime-" + TIMESTAMP)
APPDATA = os.environ["APPDATA"]
APP_DIR = os.path.join(APPDATA, "Quick-wallpapers")
TEMP = os.environ["TEMP"]
DEFAULT_WALLPAPER = os.path.join(os.environ["WINDIR"], "Web", "Wallpaper", "Windows", "img0.jpg")

PASSED = 0
FAILED = 0


def check(condition, name, detail=""):
    global PASSED, FAILED
    if condition:
        PASSED += 1
        print("PASS", name)
    else:
        FAILED += 1
        print("FAIL", name, "::", detail)


def desktop_values():
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Control Panel\Desktop") as key:
        values = {}
        for name in ("Wallpaper", "WallpaperStyle", "TileWallpaper"):
            try:
                values[name] = winreg.QueryValueEx(key, name)[0]
            except FileNotFoundError:
                values[name] = None
        return values


def run_bat(bat, extra=""):
    # 直接传原始命令行给 CreateProcess，避免 subprocess.list2cmdline 用反斜杠转义
    # 内层引号而让 cmd /c 把整段带引号路径当成命令名。/s 会剥掉最外层的一对引号。
    commandline = 'cmd.exe /d /s /c ""' + bat + '" ' + extra + '"'
    proc = subprocess.run(
        commandline,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        timeout=120,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    text = proc.stdout.decode("gb18030", "replace")
    return proc.returncode, text


def make(kind, image, scope):
    out = os.path.join(RUN, "generated-" + kind + "-" + scope)
    os.makedirs(out, exist_ok=True)
    proc = subprocess.run(
        [HARNESS, image, kind, out, scope],
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        timeout=60,
        creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
    )
    if proc.returncode != 0:
        raise RuntimeError("BatHarness failed: " + proc.stdout.decode("utf-8", "replace"))
    lines = proc.stdout.decode("utf-8", "replace").strip().splitlines()
    return lines[0], lines[1]


def copy_to_chinese_usb(source_folder, label):
    base = os.path.join(RUN, "中文 U盘 路径")
    os.makedirs(base, exist_ok=True)
    target = os.path.join(base, label)
    if os.path.exists(target):
        shutil.rmtree(target)
    shutil.copytree(source_folder, target)
    return os.path.join(target, "QuickWallpaper.bat"), target


def hash_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


def temp_leftovers():
    return set(f for f in os.listdir(TEMP) if f.startswith("Quick-wallpapers_"))


def snapshot_local():
    result = {}
    if os.path.isdir(APP_DIR):
        for name in os.listdir(APP_DIR):
            path = os.path.join(APP_DIR, name)
            if os.path.isfile(path):
                result[name] = hash_file(path)
    return result


def main():
    os.makedirs(RUN, exist_ok=True)
    original = desktop_values()
    backup_dir = os.path.join(RUN, "appdata-backup")
    had_app_dir = os.path.isdir(APP_DIR)
    if had_app_dir:
        shutil.copytree(APP_DIR, backup_dir)
    temp_before = temp_leftovers()
    small_src = os.path.join(ASSETS, "中文 文件名.png")
    large_src = os.path.join(ASSETS, "大图测试.bmp")
    generated_before_app = snapshot_local()
    try:
        small_folder, small_bat = make("small", small_src, "primary")
        large_folder, large_bat = make("large", large_src, "all")
        small_bat_cn, small_dir_cn = copy_to_chinese_usb(small_folder, "小图 中文目录")
        large_bat_cn, large_dir_cn = copy_to_chinese_usb(large_folder, "大图 中文目录")

        # 错误路径：缺少外部图片。
        missing_dir = os.path.join(RUN, "缺少图片")
        os.makedirs(missing_dir, exist_ok=True)
        missing_bat = os.path.join(missing_dir, "QuickWallpaper.bat")
        shutil.copyfile(large_bat_cn, missing_bat)
        before_missing = desktop_values()
        code, log = run_bat(missing_bat, "--no-pause")
        check(code != 0, "大图缺少图片时 BAT 返回失败", "exit=%s log=%s" % (code, log[-300:]))
        check("未找到同目录的 QuickWallpaper.bmp" in log, "大图缺少图片时给出明确中文提示", log[-500:])
        check(desktop_values() == before_missing, "大图缺少图片时不改动壁纸设置")

        # 错误路径：损坏的内嵌 Base64。
        corrupt_path = os.path.join(RUN, "损坏的小图.bat")
        raw = open(small_bat_cn, "rb").read().decode("gb18030")
        lines = raw.split("\r\n")
        import re
        # 模拟文件损坏：把所有 Base64 图片数据行替换成非法内容，命令本身仍可解析。
        for i, line in enumerate(lines):
            if len(line) > 20 and re.fullmatch(r"[A-Za-z0-9+/=]+", line):
                lines[i] = "!!!!"
        open(corrupt_path, "wb").write("\r\n".join(lines).encode("gb18030"))
        before_corrupt = desktop_values()
        code, log = run_bat(corrupt_path, "--no-pause")
        check(code != 0, "损坏的小图 BAT 返回失败", "exit=%s log=%s" % (code, log[-300:]))
        check("无法解码内嵌图片" in log, "损坏的小图给出可理解的错误", log[-500:])
        check(desktop_values() == before_corrupt, "损坏的小图不改动壁纸设置")

        # 小图：从中文+空格目录运行，默认仅主屏幕。
        code, log = run_bat(small_bat_cn, "--no-pause")
        check(code == 0, "小图 BAT 退出码为 0", "exit=%s log=%s" % (code, log[-500:]))
        check("一键更换桌面壁纸" in log and "[完成]" in log and "仅主屏幕" in log, "小图控制台中文进度与完成状态正常", log[:700])
        check("\ufffd" not in log and "锟斤拷" not in log, "小图中文输出无乱码", log[:500])
        local_png = os.path.join(APP_DIR, "wallpaper.png")
        vals = desktop_values()
        check(vals["Wallpaper"] == local_png, "小图壁纸注册表指向本地硬盘副本", repr(vals))
        check(vals["WallpaperStyle"] == "10" and vals["TileWallpaper"] == "0", "小图写入填充样式且不平铺", repr(vals))
        check(os.path.isfile(local_png) and hash_file(local_png) == hash_file(small_src), "小图本地副本与原图逐字节一致")
        check(not any(n.endswith((".ps1", ".b64")) for n in os.listdir(APP_DIR)), "小图成功后清理 AppData 临时文件")
        check(temp_leftovers() - temp_before == set(), "小图成功后清理 TEMP 临时文件", str(temp_leftovers() - temp_before))
        check("[注意]" not in log, "无还原软件环境下不误报还原软件")

        # 再次运行以验证覆盖旧副本。
        code2, log2 = run_bat(small_bat_cn, "--no-pause")
        check(code2 == 0 and desktop_values()["Wallpaper"] == local_png, "重复运行 BAT 可覆盖更新已存在壁纸")
        check(temp_leftovers() - temp_before == set(), "重复运行后仍无 TEMP 残留")

        # 恢复默认壁纸。
        code, log = run_bat(small_bat_cn, "--restore --no-pause")
        check(code == 0, "恢复默认壁纸选项退出码为 0", "exit=%s log=%s" % (code, log[-500:]))
        check("已恢复 Windows 默认壁纸" in log, "恢复默认壁纸显示完成状态", log[-500:])
        vals = desktop_values()
        check((vals["Wallpaper"] or "").lower() == DEFAULT_WALLPAPER.lower(), "恢复后注册表指向系统默认壁纸", repr(vals))
        check(not os.path.exists(APP_DIR), "恢复默认壁纸后清理本地壁纸副本")

        # 大图 + 全部屏幕。
        code, log = run_bat(large_bat_cn, "--no-pause")
        check(code == 0, "大图 BAT 退出码为 0", "exit=%s log=%s" % (code, log[-600:]))
        check("[完成]" in log and "全部屏幕" in log, "大图完成状态与显示范围正确", log[:700])
        check("\ufffd" not in log and "锟斤拷" not in log, "大图中文输出无乱码", log[:500])
        local_bmp = os.path.join(APP_DIR, "wallpaper.bmp")
        vals = desktop_values()
        check(vals["Wallpaper"] == local_bmp, "大图壁纸注册表指向本地硬盘副本", repr(vals))
        check(os.path.isfile(local_bmp) and hash_file(local_bmp) == hash_file(large_src), "大图本地副本与原图逐字节一致")
        check(temp_leftovers() - temp_before == set(), "大图成功后清理 TEMP 临时文件", str(temp_leftovers() - temp_before))

        # 从 AppData 删除大图副本不会影响已设置的壁纸直到下次重设；这里测试 --restore。
        code, log = run_bat(large_bat_cn, "--restore --no-pause")
        check(code == 0 and not os.path.exists(APP_DIR), "大图模式也可恢复默认壁纸并清理")

        # 缺图之外，验证只复制 BAT 而不复制图片的典型误操作不会再出现成功状态。
        code, log = run_bat(missing_bat, "--restore --no-pause")
        check(code == 0 and "已恢复 Windows 默认壁纸" in log, "--restore 不需要外部图片文件")
    finally:
        original_wallpaper = original.get("Wallpaper")
        target = original_wallpaper if original_wallpaper and os.path.isfile(original_wallpaper) else DEFAULT_WALLPAPER
        try:
            ctypes.windll.user32.SystemParametersInfoW(20, 0, ctypes.c_wchar_p(target), 3)
        except Exception as ex:
            print("restore wallpaper error:", ex)
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Control Panel\Desktop", 0, winreg.KEY_SET_VALUE) as key:
                for name in ("WallpaperStyle", "TileWallpaper"):
                    if original.get(name) is not None:
                        winreg.SetValueEx(key, name, 0, winreg.REG_SZ, original[name])
        except Exception as ex:
            print("restore registry style error:", ex)
        try:
            if os.path.isdir(APP_DIR):
                shutil.rmtree(APP_DIR)
            if had_app_dir and os.path.isdir(backup_dir):
                shutil.copytree(backup_dir, APP_DIR)
        except Exception as ex:
            print("restore appdata error:", ex)
        # 只清理本测试创建的临时文件。
        for name in temp_leftovers() - temp_before:
            try:
                os.remove(os.path.join(TEMP, name))
            except Exception:
                pass

    print("RESTORED wallpaper:", desktop_values().get("Wallpaper"))
    print("RESULT passed=%d failed=%d" % (PASSED, FAILED))
    return 0 if FAILED == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
