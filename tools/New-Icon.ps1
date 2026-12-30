# Run with PowerShell 7 on Windows. The launcher and executable use the same drawing.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,PresentationFramework
$panel = Join-Path $PSScriptRoot '../Panel'
$styles = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $panel 'Icon.xaml')))
$sizes = 16,20,24,32,48,64,128,256
$entries = foreach ($size in $sizes) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $context.DrawImage($styles['Sticker'],[Windows.Rect]::new(0,0,$size,$size))
    $context.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    [pscustomobject]@{Size=$size; Data=$stream.ToArray()}
    $stream.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $panel 'Stickers.ico')))
try {
    $writer.Write([byte[]](0,0,1,0,$entries.Count,0))
    $offset = 6 + 16 * $entries.Count
    foreach ($entry in $entries) {
        $d = $entry.Size % 256
        $writer.Write([byte[]]($d,$d,0,0,1,0,32,0))
        $writer.Write([int]$entry.Data.Length)
        $writer.Write([int]$offset)
        $offset += $entry.Data.Length
    }
    foreach ($entry in $entries) { $writer.Write([byte[]]$entry.Data) }
} finally { $writer.Dispose() }


$assets = Join-Path $PSScriptRoot '../skill/chat-stickers/assets'
[IO.File]::WriteAllBytes((Join-Path $assets 'sticker.png'), $entries[-1].Data)
