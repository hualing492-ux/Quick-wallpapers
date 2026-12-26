param(
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$SourceRoot = Join-Path $Root 'src\QuickWallpapers'
$LibDir = Join-Path $Root 'third_party\lib'
$BuildDir = Join-Path $Root 'build'
$OutDir = Join-Path $Root 'dist'
$OutExe = Join-Path $OutDir 'Quick-wallpapers.exe'

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) {
    throw '未找到 .NET Framework 4.x 的 csc.exe。请在 Windows 上安装 .NET Framework 4.7.2 或更高版本后重试。'
}
$fxDir = Split-Path -Parent $csc

if ($Clean -and (Test-Path -LiteralPath $BuildDir)) {
    $resolvedBuild = (Resolve-Path -LiteralPath $BuildDir).Path
    if ($resolvedBuild -eq (Join-Path $Root 'build')) { Remove-Item -LiteralPath $resolvedBuild -Recurse -Force }
}
New-Item -ItemType Directory -Force -Path $BuildDir, (Join-Path $BuildDir 'gzip'), $OutDir | Out-Null

# 1) 将 WebP 解码 DLL 压缩为资源，运行时在内存中解压并从嵌入资源解析程序集。
$resourceArgs = New-Object System.Collections.Generic.List[string]
foreach ($lib in Get-ChildItem -LiteralPath $LibDir -Filter '*.dll') {
    $gzPath = Join-Path (Join-Path $BuildDir 'gzip') ($lib.Name + '.gz')
    $in = [IO.File]::OpenRead($lib.FullName)
    try {
        $out = [IO.File]::Create($gzPath)
        try {
            $gzip = New-Object IO.Compression.GZipStream($out, [IO.Compression.CompressionMode]::Compress)
            try { $in.CopyTo($gzip) } finally { $gzip.Dispose() }
        } finally { $out.Dispose() }
    } finally { $in.Dispose() }
    $resourceArgs.Add("/resource:$gzPath,QuickWallpapers.Libs.$($lib.Name).gz")
}

$batTemplate = Join-Path $SourceRoot 'Resources\BatTemplate.txt'
$ps1Template = Join-Path $SourceRoot 'Resources\ApplyWallpaper.ps1'
$iconFile = Join-Path $Root 'assets\app.ico'
if (-not (Test-Path -LiteralPath $iconFile)) { throw "缺少应用图标: $iconFile" }
$resourceArgs.Add("/resource:$batTemplate,QuickWallpapers.Resources.BatTemplate.txt")
$resourceArgs.Add("/resource:$ps1Template,QuickWallpapers.Resources.ApplyWallpaper.ps1")
$resourceArgs.Add("/resource:$iconFile,QuickWallpapers.Resources.app.ico")

# 2) 所有 C# 源文件与引用。
$sources = Get-ChildItem -LiteralPath $SourceRoot -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName }
$refs = @(
    (Join-Path $fxDir 'System.dll'),
    (Join-Path $fxDir 'System.Core.dll'),
    (Join-Path $fxDir 'System.Drawing.dll'),
    (Join-Path $fxDir 'System.Windows.Forms.dll')
)
foreach ($lib in Get-ChildItem -LiteralPath $LibDir -Filter '*.dll') { $refs += $lib.FullName }

$rsp = Join-Path $BuildDir 'build.rsp'
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('/nologo')
$lines.Add('/target:winexe')
$lines.Add('/platform:anycpu')
$lines.Add('/optimize+')
$lines.Add('/debug-')
$lines.Add('/langversion:5')
$lines.Add('/codepage:65001')
$lines.Add('/warn:4')
$lines.Add("/win32manifest:$(Join-Path $SourceRoot 'app.manifest')")
$lines.Add("/win32icon:$iconFile")
$lines.Add("/out:$OutExe")
foreach ($r in $refs) { $lines.Add("/r:`"$r`"") }
foreach ($r in $resourceArgs) { $lines.Add($r) }
foreach ($s in $sources) { $lines.Add("`"$s`"") }
[IO.File]::WriteAllLines($rsp, $lines, (New-Object Text.UTF8Encoding($true)))

Write-Host "使用编译器: $csc"
Write-Host "源文件: $($sources.Count) 个；嵌入库: $((Get-ChildItem -LiteralPath $LibDir -Filter '*.dll').Count) 个"
& $csc "@$rsp"
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
if (-not (Test-Path -LiteralPath $OutExe)) { throw '编译结束但未找到输出文件。' }

$file = Get-Item -LiteralPath $OutExe
$sha = Get-FileHash -LiteralPath $OutExe -Algorithm SHA256
Write-Host ("构建成功: {0} ({1:N0} bytes)" -f $file.FullName, $file.Length)
Write-Host ("SHA-256: {0}" -f $sha.Hash.ToLowerInvariant())
