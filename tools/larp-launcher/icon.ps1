param([string]$Out)
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$pngs = @()
foreach ($size in 256, 64, 48, 32, 16) {
    $xaml = "<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Width='$size' Height='$size' CornerRadius='$([math]::Round($size*0.24))'><Border.Background><LinearGradientBrush StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#5FA8FF' Offset='0'/><GradientStop Color='#1F5FE0' Offset='1'/></LinearGradientBrush></Border.Background><TextBlock Text='L' FontFamily='Bahnschrift' FontWeight='Bold' FontSize='$([math]::Round($size*0.6))' Foreground='White' HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>"
    $el = [Windows.Markup.XamlReader]::Parse($xaml)
    $el.Measure([Windows.Size]::new($size, $size)); $el.Arrange([Windows.Rect]::new(0, 0, $size, $size)); $el.UpdateLayout()
    $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($el)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object IO.MemoryStream; $enc.Save($ms)
    $pngs += , @($size, $ms.ToArray())
}
$fs = [IO.File]::Create($Out); $w = New-Object IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count)
$off = 6 + 16 * $pngs.Count
foreach ($p in $pngs) { $s = $p[0]; $b = $p[1]
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$b.Length); $w.Write([uint32]$off); $off += $b.Length }
foreach ($p in $pngs) { $w.Write($p[1]) }
$w.Close()
