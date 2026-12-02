$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

# Stop any running RAM optimization process so the binary can be overwritten cleanly
$running = Get-Process -Name 'RAM optimization' -ErrorAction SilentlyContinue
if ($running) {
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 400
}

$assetsDir = Join-Path $root 'assets'
$icoPath = Join-Path $assetsDir 'ram_optimization.ico'
$fwDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpfDir = Join-Path $fwDir 'WPF'
$csc = Join-Path $fwDir 'csc.exe'
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$outExe = Join-Path $root 'RAM optimization.exe'
$sources = @(
    'AssemblyInfo.cs',
    'NativeMethods.cs',
    'MemoryOptimizer.cs',
    'WpfTheme.cs',
    'TrayIconRenderer.cs',
    'WpfPopupWindow.cs',
    'WpfContextMenuWindow.cs',
    'TrayApplicationContext.cs',
    'Program.cs'
)

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    "/out:$outExe",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Xaml.dll',
    "/r:$wpfDir\WindowsBase.dll",
    "/r:$wpfDir\PresentationCore.dll",
    "/r:$wpfDir\PresentationFramework.dll"
)
if (Test-Path $icoPath) {
    $cscArgs += "/win32icon:$icoPath"
}
$cscArgs += $sources

& $csc @cscArgs

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Output "Built: $outExe ($([Math]::Round((Get-Item $outExe).Length / 1KB, 1)) KB)"
