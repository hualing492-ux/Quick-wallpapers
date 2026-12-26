"""Visual-QA helper: capture only a Quick-wallpapers window owned by this test run.

Usage: python capture_window.py <hwnd> <output.png> [--print]

The default path copies the visible pixels of the window's rectangle from the
desktop (so it shows exactly what the user sees). --print uses PrintWindow for
comparison when the window is occluded.
"""
import ctypes
import ctypes.wintypes as wt
import sys
from PIL import Image, ImageGrab


def main():
    hwnd = int(sys.argv[1])
    output = sys.argv[2]
    use_print = "--print" in sys.argv
    user32 = ctypes.windll.user32
    user32.SetProcessDPIAware()
    rect = wt.RECT()
    if not user32.GetWindowRect(hwnd, ctypes.byref(rect)):
        raise SystemExit("GetWindowRect failed")
    left, top, right, bottom = rect.left, rect.top, rect.right, rect.bottom
    width, height = right - left, bottom - top
    if width <= 0 or height <= 0:
        raise SystemExit("window has invalid bounds: %r" % ((left, top, right, bottom),))
    if not use_print:
        # Capture only this window's rectangle. This is used as a fallback because
        # the provided computer-use screenshot call fails on this host's 150% DPI.
        image = ImageGrab.grab(bbox=(max(0, left), max(0, top), right, bottom), all_screens=True)
        image.save(output)
        print("screen crop", output, image.size, (left, top, right, bottom))
        return

    gdi32 = ctypes.windll.gdi32
    user32.GetWindowDC.restype = ctypes.c_void_p
    hdc = user32.GetWindowDC(hwnd)
    memdc = gdi32.CreateCompatibleDC(hdc)
    bitmap = gdi32.CreateCompatibleBitmap(hdc, width, height)
    gdi32.SelectObject(memdc, bitmap)
    ok = user32.PrintWindow(hwnd, memdc, 2)
    buffer = ctypes.create_string_buffer(width * height * 4)
    header = ctypes.create_string_buffer(40)
    ctypes.cast(header, ctypes.POINTER(wt.DWORD))[0] = 40
    ctypes.cast(ctypes.byref(header, 4), ctypes.POINTER(wt.LONG))[0] = width
    ctypes.cast(ctypes.byref(header, 8), ctypes.POINTER(wt.LONG))[0] = -height
    ctypes.cast(ctypes.byref(header, 12), ctypes.POINTER(wt.WORD))[0] = 1
    ctypes.cast(ctypes.byref(header, 14), ctypes.POINTER(wt.WORD))[0] = 32
    lines = gdi32.GetDIBits(memdc, bitmap, 0, height, buffer, header, 0)
    image = Image.frombuffer("RGBA", (width, height), buffer, "raw", "BGRA", 0, 1).convert("RGB")
    image.save(output)
    gdi32.DeleteObject(bitmap)
    gdi32.DeleteDC(memdc)
    user32.ReleaseDC(hwnd, hdc)
    print("printwindow", ok, lines, output, image.size)


if __name__ == "__main__":
    main()
