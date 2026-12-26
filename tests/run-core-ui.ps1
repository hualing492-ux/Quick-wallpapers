# Builds the test harnesses against the release EXE and runs core + UI tests.
# This script is ASCII-only so it works in Windows PowerShell 5.1 without a BOM.
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Out = Join-Path $PSScriptRoot 'bin'
$Exe = Join-Path $Root 'dist\Quick-wallpapers.exe'
if (-not (Test-Path -LiteralPath $Exe)) {
    throw 'dist\Quick-wallpapers.exe not found. Run build.ps1 first.'
}
New-Item -ItemType Directory -Force -Path $Out | Out-Null
Copy-Item -LiteralPath $Exe -Destination (Join-Path $Out 'Quick-wallpapers.exe') -Force
Copy-Item -Path (Join-Path $Root 'third_party\lib\*.dll') -Destination $Out -Force

$cscCandidates = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $cscCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $csc) { throw 'csc.exe (.NET Framework 4.x) not found.' }
$fx = Split-Path -Parent $csc

& $csc /nologo /target:exe /platform:anycpu /optimize+ /langversion:5 /codepage:65001 `
    "/out:$Out\QWCoreTests.exe" "/r:$fx\System.dll" "/r:$fx\System.Core.dll" "/r:$fx\System.Drawing.dll" `
    "/r:$Out\Quick-wallpapers.exe" (Join-Path $PSScriptRoot 'QWCoreTests.cs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $csc /nologo /target:exe /platform:anycpu /optimize+ /langversion:5 /codepage:65001 `
    "/out:$Out\UiHarness.exe" "/r:$fx\System.dll" "/r:$fx\System.Core.dll" "/r:$fx\System.Drawing.dll" `
    "/r:$fx\System.Windows.Forms.dll" "/r:$Out\Quick-wallpapers.exe" (Join-Path $PSScriptRoot 'UiHarness.cs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $csc /nologo /target:exe /platform:anycpu /optimize+ /langversion:5 /codepage:65001 `
    "/out:$Out\BatHarness.exe" "/r:$fx\System.dll" "/r:$Out\Quick-wallpapers.exe" (Join-Path $PSScriptRoot 'BatHarness.cs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host '=== Core tests ==='
& (Join-Path $Out 'QWCoreTests.exe') $Root
$coreCode = $LASTEXITCODE
Write-Host "core exit=$coreCode"
if ($coreCode -ne 0) { exit $coreCode }

Write-Host '=== UI integration tests ==='
& (Join-Path $Out 'UiHarness.exe') $Root
$uiCode = $LASTEXITCODE
Write-Host "ui exit=$uiCode"
exit $uiCode
