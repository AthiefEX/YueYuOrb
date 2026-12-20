# Run in Windows PowerShell with -STA. The WPF drawing is the source of both the vector and ICO.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$app = Join-Path $PSScriptRoot '..\src\FloatDesk.App'
[xml]$resources = Get-Content -Raw -Encoding UTF8 (Join-Path $app 'Resources\SettingsWindowResources.xaml')
$namespaces = [Xml.XmlNamespaceManager]::new($resources.NameTable)
$namespaces.AddNamespace('wpf', 'http://schemas.microsoft.com/winfx/2006/xaml/presentation')
$namespaces.AddNamespace('x', 'http://schemas.microsoft.com/winfx/2006/xaml')
$logo = $resources.SelectSingleNode('//wpf:DrawingImage[@x:Key="BrandLogoDrawingImage"]', $namespaces)
if ($null -eq $logo) { throw 'BrandLogoDrawingImage was not found.' }
$logo.RemoveAttribute('Key', 'http://schemas.microsoft.com/winfx/2006/xaml')
$image = [Windows.Markup.XamlReader]::Parse($logo.OuterXml)

function Render-IconFrame([int]$size) {
    $largeSize = $size * 4
    $visual = [Windows.Media.DrawingVisual]::new()
    $drawing = $visual.RenderOpen()
    $drawing.DrawImage($image, [Windows.Rect]::new(0, 0, $largeSize, $largeSize))
    $drawing.Close()
    $format = [Windows.Media.PixelFormats]::Pbgra32
    $large = [Windows.Media.Imaging.RenderTargetBitmap]::new($largeSize, $largeSize, 96, 96, $format)
    $large.Render($visual)

    [Windows.Media.RenderOptions]::SetBitmapScalingMode($visual, [Windows.Media.BitmapScalingMode]::HighQuality)
    $drawing = $visual.RenderOpen()
    $drawing.DrawImage($large, [Windows.Rect]::new(0, 0, $size, $size))
    $drawing.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, $format)
    $bitmap.Render($visual)

    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    try {
        $encoder.Save($stream)
        return ,$stream.ToArray()
    }
    finally { $stream.Dispose() }
}

$sizes = 16, 24, 32, 48, 64, 256
$frames = foreach ($size in $sizes) { Render-IconFrame $size }
$assets = Join-Path $app 'Assets'
[void][IO.Directory]::CreateDirectory($assets)
$file = Join-Path $assets 'YueYuOrb.ico'
$writer = [IO.BinaryWriter]::new([IO.File]::Create($file))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $edge = [byte]($sizes[$i] % 256)
        $writer.Write($edge)
        $writer.Write($edge)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
}
finally { $writer.Dispose() }
