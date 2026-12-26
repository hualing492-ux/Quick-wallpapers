# Quick-wallpapers wallpaper applier (plain text, offline helper).
# The generated BAT writes this helper to %TEMP%, runs it, then deletes it.
# It only sets the current user's desktop wallpaper. No network, no startup items.
$ErrorActionPreference = 'Stop'
$action = $env:QW_ACTION
if ([string]::IsNullOrEmpty($action)) { $action = 'apply' }
$img = $env:QW_IMG
$scope = $env:QW_SCOPE
if ([string]::IsNullOrEmpty($scope)) { $scope = 'primary' }
$composite = $env:QW_COMPOSITE

$nativeCode = @'
using System;
using System.Runtime.InteropServices;

public static class QuickWallpapersNative
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SystemParametersInfo(int action, int param, string value, int flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(IntPtr hdc, int index);
    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    // Calls SystemParametersInfo(SPI_SETDESKWALLPAPER) with UPDATEINIFILE + SENDCHANGE.
    public static int Apply(string path)
    {
        bool ok = SystemParametersInfo(20, 0, path, 3);
        if (!ok) { return Marshal.GetLastWin32Error(); }
        return 0;
    }

    public static int ScreenWidth
    {
        get
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            try { return GetDeviceCaps(dc, 8); }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }
    }

    public static int ScreenHeight
    {
        get
        {
            IntPtr dc = GetDC(IntPtr.Zero);
            try { return GetDeviceCaps(dc, 10); }
            finally { ReleaseDC(IntPtr.Zero, dc); }
        }
    }

    public static void MakeDpiAware() { SetProcessDPIAware(); }
}
'@

$desktopCode = @'
using System;
using System.Runtime.InteropServices;

public static class QuickWallpapersDesktop
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    // Windows 8+ per-monitor wallpaper COM interface (shobjidl_core.h).
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorID, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
        [PreserveSig] int GetMonitorDevicePathAt(uint monitorIndex, [MarshalAs(UnmanagedType.LPWStr)] out string monitorID);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID, out RECT displayRect);
        [PreserveSig] int SetBackgroundColor(uint color);
        [PreserveSig] int GetBackgroundColor(out uint color);
        [PreserveSig] int SetPosition(int position);
    }

    [ComImport, Guid("C2CF3110-460E-4fc1-B9D0-8A9C0C9CC4BD")]
    private class DesktopWallpaper { }

    public static bool IsSupported()
    {
        Version v = Environment.OSVersion.Version;
        return v.Major > 6 || (v.Major == 6 && v.Minor >= 2);
    }

    // position 4 = fill. When monitorID is null, SetWallpaper targets every monitor.
    public static int Apply(string path, bool all)
    {
        try
        {
            IDesktopWallpaper dw = (IDesktopWallpaper)new DesktopWallpaper();
            int hr = dw.SetPosition(4);
            if (hr != 0) { return hr; }
            hr = dw.SetBackgroundColor(0);
            if (hr != 0) { return hr; }
            if (all) { return dw.SetWallpaper(null, path); }

            uint count = 0;
            hr = dw.GetMonitorDevicePathCount(out count);
            if (hr != 0) { return hr; }
            if (count == 0) { return -1; }
            if (count == 1) { return dw.SetWallpaper(null, path); }

            string primaryId = null;
            string[] ids = new string[(int)count];
            for (uint i = 0; i < count; i++)
            {
                string id;
                hr = dw.GetMonitorDevicePathAt(i, out id);
                if (hr != 0) { return hr; }
                ids[(int)i] = id;
                RECT r;
                hr = dw.GetMonitorRECT(id, out r);
                if (hr != 0) { return hr; }
                if (r.Left == 0 && r.Top == 0) { primaryId = id; }
            }
            if (primaryId == null) { primaryId = ids[0]; }
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == primaryId) { hr = dw.SetWallpaper(ids[i], path); }
                else { hr = dw.SetWallpaper(ids[i], String.Empty); }
                if (hr != 0) { return hr; }
            }
            return 0;
        }
        catch
        {
            return -1;
        }
    }
}
'@

$compositeCode = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

public static class QuickWallpapersComposite
{
    // Windows 7 has no per-monitor wallpaper API. Build a persistent virtual-screen
    // image with the wallpaper (fill) on the primary monitor and black elsewhere.
    public static int Create(string source, string output)
    {
        Rectangle vs = SystemInformation.VirtualScreen;
        Rectangle pb = Screen.PrimaryScreen.Bounds;
        using (Bitmap bmp = new Bitmap(vs.Width, vs.Height, PixelFormat.Format24bppRgb))
        using (Graphics g = Graphics.FromImage(bmp))
        using (Image src = Image.FromFile(source))
        {
            g.Clear(Color.Black);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float scale = Math.Max((float)pb.Width / (float)src.Width, (float)pb.Height / (float)src.Height);
            float w = (float)src.Width * scale;
            float h = (float)src.Height * scale;
            float x = ((float)pb.Width - w) / 2f + (float)(pb.Left - vs.Left);
            float y = ((float)pb.Height - h) / 2f + (float)(pb.Top - vs.Top);
            g.DrawImage(src, new RectangleF(x, y, w, h));
            bmp.Save(output, ImageFormat.Bmp);
        }
        return 0;
    }
}
'@

if ($action -eq 'restore')
{
    # Restore the stock Windows wallpaper. If it was customised by the PC vendor,
    # the user can still pick another picture in Windows Settings.
    $candidates = @(
        (Join-Path $env:WINDIR 'Web\Wallpaper\Windows\img0.jpg'),
        (Join-Path $env:WINDIR 'Web\Wallpaper\Windows\img0.png'),
        (Join-Path $env:WINDIR 'Web\Wallpaper\Theme1\img1.jpg')
    )
    $found = $null
    foreach ($candidate in $candidates)
    {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $found = $candidate; break }
    }
    if ($null -eq $found)
    {
        [Console]::Error.WriteLine('Quick-wallpapers: stock Windows wallpaper was not found.')
        exit 3
    }
    $img = $found
    $scope = 'all'
}

if ([string]::IsNullOrEmpty($img) -or -not (Test-Path -LiteralPath $img -PathType Leaf))
{
    [Console]::Error.WriteLine('Quick-wallpapers: wallpaper file was not found.')
    exit 2
}

try
{
    Add-Type -TypeDefinition $nativeCode

    # Apply immediately through SystemParametersInfo. This is the documented API
    # and also writes the HKCU wallpaper value via SPIF_UPDATEINIFILE.
    $err = [QuickWallpapersNative]::Apply($img)
    if ($err -ne 0)
    {
        [Console]::Error.WriteLine('Quick-wallpapers: SystemParametersInfo failed: ' + $err)
        exit 4
    }

    $all = ($scope -eq 'all')
    $desktopApplied = $false
    if ($all)
    {
        # Prefer the per-monitor API so a previous "primary only" run is cleared.
        # If it is unavailable, the SPI call above has already applied all screens.
        try
        {
            Add-Type -TypeDefinition $desktopCode
            if ([QuickWallpapersDesktop]::IsSupported())
            {
                $hr = [QuickWallpapersDesktop]::Apply($img, $true)
                if ($hr -eq 0) { $desktopApplied = $true }
            }
        }
        catch { }
        exit 0
    }

    # Primary-screen-only mode on Windows 8+.
    try
    {
        Add-Type -TypeDefinition $desktopCode
        if ([QuickWallpapersDesktop]::IsSupported())
        {
            $hr = [QuickWallpapersDesktop]::Apply($img, $false)
            if ($hr -eq 0) { $desktopApplied = $true }
        }
    }
    catch { }

    if (-not $desktopApplied)
    {
        # Windows 7 fallback: compose a virtual-screen image only when needed.
        [QuickWallpapersNative]::MakeDpiAware()
        Add-Type -AssemblyName System.Drawing
        Add-Type -AssemblyName System.Windows.Forms
        $screens = [System.Windows.Forms.Screen]::AllScreens
        if ($screens.Count -gt 1)
        {
            if ([string]::IsNullOrEmpty($composite))
            {
                [Console]::Error.WriteLine('Quick-wallpapers: composite output path is missing.')
                exit 7
            }
            Add-Type -TypeDefinition $compositeCode -ReferencedAssemblies @('System.Drawing', 'System.Windows.Forms')
            [QuickWallpapersComposite]::Create($img, $composite) | Out-Null
            $err = [QuickWallpapersNative]::Apply($composite)
            if ($err -ne 0)
            {
                [Console]::Error.WriteLine('Quick-wallpapers: SystemParametersInfo failed: ' + $err)
                exit 4
            }
        }
    }
    exit 0
}
catch
{
    [Console]::Error.WriteLine('Quick-wallpapers: ' + $_.Exception.Message)
    exit 5
}
