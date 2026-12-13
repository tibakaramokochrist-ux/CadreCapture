# Fabrique CadreCapture.exe avec le compilateur deja present dans Windows.
param([string]$TestsOut)
$ErrorActionPreference = 'Stop'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$root = $PSScriptRoot
$icon = Join-Path $root 'CadreCapture.ico'

if (-not (Test-Path $icon)) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object Drawing.Bitmap 256, 256
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    foreach ($a in @(0, 0, 180), @(176, 0, 270), @(176, 176, 0), @(0, 176, 90)) { $path.AddArc($a[0], $a[1], 79, 79, $a[2], 90) }
    $path.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(24, 26, 31))), $path)
    $pen = New-Object Drawing.Pen ([Drawing.Color]::White), 20
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    foreach ($c in @(52, 52, 1, 1), @(204, 52, -1, 1), @(52, 204, 1, -1), @(204, 204, -1, -1)) {
        $pts = [Drawing.Point[]]@((New-Object Drawing.Point ($c[0] + 44 * $c[2]), $c[1]), (New-Object Drawing.Point $c[0], $c[1]), (New-Object Drawing.Point $c[0], ($c[1] + 44 * $c[3])))
        $g.DrawLines($pen, $pts)
    }
    $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 69, 74))), 92, 92, 72, 72)
    $ms = New-Object IO.MemoryStream
    $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
    $png = $ms.ToArray()
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($icon))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1)
    $w.Write([byte[]](0, 0, 0, 0)); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$png.Length); $w.Write([uint32]22); $w.Write($png)
    $w.Close()
}

$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Xaml.dll', 'Microsoft.VisualBasic.dll',
    'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll' | ForEach-Object { "/r:$net\$_" }
$common = @('/nologo', '/optimize+', '/platform:x64', '/codepage:65001', "/win32manifest:$root\app.manifest") + $refs
$src = Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName

& "$net\csc.exe" @common /target:winexe "/win32icon:$icon" "/out:$root\CadreCapture.exe" @src
if ($LASTEXITCODE) { exit 1 }
if ($TestsOut) {
    & "$net\csc.exe" @common /target:exe "/out:$TestsOut" @($src | Where-Object { $_ -notlike '*\App.cs' }) "$root\tests\Tests.cs"
    if ($LASTEXITCODE) { exit 1 }
}
"OK : $root\CadreCapture.exe"
