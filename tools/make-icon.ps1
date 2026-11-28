# Draws src\hallow.ico (the app / tray icon): two stacked windows with a switch arrow in fuchsia on the Hallow dark tile. Run once; the .ico is committed.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($s in $sizes) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $r = [single]($s * 0.22); $p = New-Object Drawing.Drawing2D.GraphicsPath
    $w = [single]($s - 1)
    $p.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90); $p.AddArc($w - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90); $p.AddArc($w - 2 * $r, $w - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc(0, $w - 2 * $r, 2 * $r, 2 * $r, 90, 90); $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A))), $p)
    $acc = [Drawing.Color]::FromArgb(0xE8, 0x79, 0xF9); $dim = [Drawing.Color]::FromArgb(0x8A, 0x5A, 0x9A)
    $pw = [single][Math]::Max(1.2, $s * 0.075)
    # back window (dim), front window (accent, filled title bar)
    $g.DrawRectangle((New-Object Drawing.Pen $dim, $pw), [single]($s * 0.30), [single]($s * 0.20), [single]($s * 0.50), [single]($s * 0.40))
    $fx = [single]($s * 0.18); $fy = [single]($s * 0.38); $fw = [single]($s * 0.50); $fh = [single]($s * 0.40)
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x21, 0x1B, 0x2A))), $fx, $fy, $fw, $fh)
    $g.DrawRectangle((New-Object Drawing.Pen $acc, $pw), $fx, $fy, $fw, $fh)
    $g.FillRectangle((New-Object Drawing.SolidBrush $acc), $fx, $fy, $fw, [single][Math]::Max(1.5, $s * 0.09))
    $g.Dispose(); $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$out = New-Object IO.MemoryStream; $bw = New-Object IO.BinaryWriter $out
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256)); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$pngs[$i].Length); $bw.Write([uint32]$off); $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\hallow.ico'), $out.ToArray())
"Wrote src\hallow.ico"
