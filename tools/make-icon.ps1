# Generates Assets\mixdesk.ico (fader motif) and Assets\mixdesk-compact.ico (small screen + two faders)
# with System.Drawing. Usage: powershell -File tools\make-icon.ps1
Add-Type -AssemblyName System.Drawing
$assets = Join-Path $PSScriptRoot '..\src\MixDesk\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-Png([int]$s, [bool]$compact) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $r = [single]($s * 0.2)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $w = [single]($s - 1)
    $path.AddArc(0, 0, $r, $r, 180, 90); $path.AddArc($w - $r, 0, $r, $r, 270, 90)
    $path.AddArc($w - $r, $w - $r, $r, $r, 0, 90); $path.AddArc(0, $w - $r, $r, $r, 90, 90); $path.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.Point]::new(0,0)), ([System.Drawing.Point]::new(0,$s)), ([System.Drawing.Color]::FromArgb(255,52,56,64)), ([System.Drawing.Color]::FromArgb(255,18,20,24))
    $g.FillPath($bg, $path)
    if (-not $compact) {
        $cols = @([System.Drawing.Color]::FromArgb(255,0,200,255), [System.Drawing.Color]::FromArgb(255,255,170,0), [System.Drawing.Color]::FromArgb(255,90,230,120))
        $pos = @(0.62, 0.30, 0.48)
        for ($i = 0; $i -lt 3; $i++) {
            $x = [single]($s * (0.25 + 0.25 * $i))
            $slot = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255,8,8,10)), ([single][Math]::Max(1, $s * 0.05))
            $g.DrawLine($slot, $x, [single]($s * 0.15), $x, [single]($s * 0.85))
            $cy = [single]($s * $pos[$i]); $cw = [single]($s * 0.17); $ch = [single]($s * 0.11)
            $cap = New-Object System.Drawing.SolidBrush $cols[$i]
            $g.FillRectangle($cap, [single]($x - $cw/2), [single]($cy - $ch/2), $cw, $ch)
        }
    } else {
        # compact console: a small touchscreen on top, two faders below
        $scr = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,28,58,92))
        $g.FillRectangle($scr, [single]($s * 0.16), [single]($s * 0.14), [single]($s * 0.68), [single]($s * 0.24))
        $hi = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255,140,196,245))
        $g.FillRectangle($hi, [single]($s * 0.16), [single]($s * 0.14), [single]($s * 0.68), [single][Math]::Max(1, $s * 0.04))
        $cols = @([System.Drawing.Color]::FromArgb(255,0,200,255), [System.Drawing.Color]::FromArgb(255,255,170,0))
        $pos = @(0.70, 0.56)
        for ($i = 0; $i -lt 2; $i++) {
            $x = [single]($s * (0.34 + 0.32 * $i))
            $slot = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255,8,8,10)), ([single][Math]::Max(1, $s * 0.05))
            $g.DrawLine($slot, $x, [single]($s * 0.46), $x, [single]($s * 0.88))
            $cy = [single]($s * $pos[$i]); $cw = [single]($s * 0.19); $ch = [single]($s * 0.11)
            $cap = New-Object System.Drawing.SolidBrush $cols[$i]
            $g.FillRectangle($cap, [single]($x - $cw/2), [single]($cy - $ch/2), $cw, $ch)
        }
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    return ,$ms.ToArray()
}

function Write-Ico([string]$out, [bool]$compact) {
    $sizes = 16, 24, 32, 48, 64, 128, 256
    $pngs = $sizes | ForEach-Object { ,(New-Png $_ $compact) }
    $fs = [System.IO.File]::Create($out); $bw = New-Object System.IO.BinaryWriter $fs
    $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sz = $sizes[$i]; $d = $pngs[$i]
        $bw.Write([byte]($(if ($sz -ge 256) {0} else {$sz}))); $bw.Write([byte]($(if ($sz -ge 256) {0} else {$sz})))
        $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
        $bw.Write([uint32]$d.Length); $bw.Write([uint32]$offset); $offset += $d.Length
    }
    foreach ($d in $pngs) { $bw.Write($d) }
    $bw.Close()
    "icon written: $out"
}

Write-Ico (Join-Path $assets 'mixdesk.ico') $false
Write-Ico (Join-Path $assets 'mixdesk-compact.ico') $true
