# Builds dist\Pomo.exe using the C# compiler that ships with Windows (.NET Framework 4.x).
# Usage:  powershell -ExecutionPolicy Bypass -File build.ps1 [-Run]
param([switch]$Run)
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

$ico = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $ico)) { & (Join-Path $root 'tools\make-icon.ps1') }

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
Get-Process Pomo -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300

# WPF reads embedded fonts from the assembly's .g.resources
$fontRes = Join-Path $dist 'Pomo.g.resources'
$writer = New-Object System.Resources.ResourceWriter $fontRes
foreach ($f in Get-ChildItem (Join-Path $root 'assets\fonts\*.ttf')) {
    $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
    $writer.AddResource("fonts/$($f.Name.ToLowerInvariant())", (New-Object System.IO.MemoryStream (,$bytes)))
}
$writer.Generate()
$writer.Close()

$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/warn:3',
    "/out:$dist\Pomo.exe",
    "/win32icon:$ico",
    "/r:$fw\WPF\PresentationCore.dll",
    "/r:$fw\WPF\PresentationFramework.dll",
    "/r:$fw\WPF\WindowsBase.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.dll",
    "/r:$fw\System.Core.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Windows.Forms.dll",
    "/r:$fw\System.Runtime.Serialization.dll",
    "/r:$fw\System.Xml.dll",
    "/resource:$fontRes,Pomo.g.resources",
    "/resource:$root\ui\Theme.xaml,Theme.xaml",
    "/resource:$root\ui\MainWindow.xaml,MainWindow.xaml",
    "/resource:$root\ui\WidgetWindow.xaml,WidgetWindow.xaml",
    "$root\src\*.cs"
)
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)" }
"Built $dist\Pomo.exe ($([math]::Round((Get-Item "$dist\Pomo.exe").Length / 1KB)) KB)"

if ($Run) { Start-Process "$dist\Pomo.exe" }
