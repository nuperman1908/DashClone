# Vẽ tay toàn bộ sprite của game bằng GDI+ (vector -> PNG), thay cho việc sinh pixel theo công thức.
# Chạy:  powershell -ExecutionPolicy Bypass -File Tools\DrawSprites.ps1
# Quy ước màu giữ nguyên như SpriteFactory cũ: trắng = màu tô bởi SpriteRenderer.color,
# người chơi: trắng = màu chính, xám 0.55 = màu phụ, đen = viền. Mỗi sprite rộng 1 unit (PPU = width).
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$OutDir = Join-Path $PSScriptRoot '..\Assets\_Project\Resources\Sprites'
New-Item -ItemType Directory -Force $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

$script:bmp = $null; $script:g = $null; $script:cw = 0; $script:ch = 0

function Begin($w, $h) {
    $script:cw = $w; $script:ch = $h
    $script:bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $script:g = [System.Drawing.Graphics]::FromImage($script:bmp)
    $script:g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $script:g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $script:g.Clear([System.Drawing.Color]::Transparent)
}
function End($name) {
    $script:g.Dispose()
    $script:bmp.Save((Join-Path $OutDir "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $script:bmp.Dispose()
    "  $name.png"
}
# u,v chuẩn hóa [0,1], gốc dưới-trái, theo bề rộng/cao canvas.
function PX($u) { [single]($u * $script:cw) }
function PY($v) { [single]((1 - $v) * $script:ch) }
function Col($r, $gg, $b, $a = 255) { [System.Drawing.Color]::FromArgb([int]$a, [int]($r * 255), [int]($gg * 255), [int]($b * 255)) }
function Gry($v, $a = 255) { Col $v $v $v $a }
function Br($c) { New-Object System.Drawing.SolidBrush($c) }
function Pn($c, $wu) {
    $p = New-Object System.Drawing.Pen($c, [single]($wu * $script:cw))
    $p.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $p.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $p.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $p
}
function Pts($uv) {
    $l = New-Object 'System.Collections.Generic.List[System.Drawing.PointF]'
    for ($i = 0; $i -lt $uv.Count; $i += 2) { $l.Add((New-Object System.Drawing.PointF((PX $uv[$i]), (PY $uv[$i + 1])))) }
    , $l.ToArray()
}
function Poly($uv, $brush, $pen) {
    $p = Pts $uv
    if ($brush) { $script:g.FillPolygon($brush, $p) }
    if ($pen) { $script:g.DrawPolygon($pen, $p) }
}
function Line($uv, $pen) { $script:g.DrawLines($pen, (Pts $uv)) }
function RectF($u0, $v0, $u1, $v1) {
    New-Object System.Drawing.RectangleF((PX $u0), (PY $v1), [single](($u1 - $u0) * $script:cw), [single](($v1 - $v0) * $script:ch))
}
function Ell($u0, $v0, $u1, $v1, $brush, $pen) {
    $r = RectF $u0 $v0 $u1 $v1
    if ($brush) { $script:g.FillEllipse($brush, $r) }
    if ($pen) { $script:g.DrawEllipse($pen, $r) }
}
function Disc($cu, $cv, $r, $brush, $pen) { Ell ($cu - $r) ($cv - $r) ($cu + $r) ($cv + $r) $brush $pen }
function RRPath($u0, $v0, $u1, $v1, $ru) {
    $r = RectF $u0 $v0 $u1 $v1
    $gp = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [single](2 * $ru * $script:cw)
    if ($d -le 0) { $gp.AddRectangle($r); return $gp }
    $gp.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $gp.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $gp.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $gp.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $gp.CloseFigure()
    $gp
}
function Rect($u0, $v0, $u1, $v1, $ru, $brush, $pen) {
    $gp = RRPath $u0 $v0 $u1 $v1 $ru
    if ($brush) { $script:g.FillPath($brush, $gp) }
    if ($pen) { $script:g.DrawPath($pen, $gp) }
    $gp.Dispose()
}
function VGrad($u0, $v0, $u1, $v1, $top, $bot) {
    New-Object System.Drawing.Drawing2D.LinearGradientBrush((RectF $u0 $v0 $u1 $v1), $top, $bot, [single]90)
}
function Cut($cu, $cv, $r) {
    $script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $b = Br ([System.Drawing.Color]::Transparent)
    Disc $cu $cv $r $b $null
    $script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
}

$WHITE = Gry 1
$BLACK = Gry 0
$SEC = Gry 0.55
$DK1 = Col 0.085 0.085 0.11
$DK2 = Col 0.17 0.17 0.22

Write-Host "Vẽ sprite vào $OutDir"

# ---------- White ----------
Begin 16 16
$script:g.Clear($WHITE)
End 'White'

# ---------- Block: viền trắng, ruột tối chuyển sắc, vát cạnh trong, bu-lông 4 góc ----------
Begin 256 256
Rect 0 0 1 1 0 (Br $WHITE) $null
Rect 0.07 0.07 0.93 0.93 0 (VGrad 0.07 0.07 0.93 0.93 $DK2 $DK1) $null
Rect 0.13 0.13 0.87 0.87 0.02 $null (Pn (Gry 0.5 140) 0.012)
Poly @(0.07, 0.93, 0.07, 0.6, 0.4, 0.93) (Br (Gry 1 22)) $null
Poly @(0.93, 0.07, 0.93, 0.32, 0.68, 0.07) (Br (Gry 0 40)) $null
foreach ($p in @(@(0.1, 0.1), @(0.9, 0.1), @(0.1, 0.9), @(0.9, 0.9))) { Disc $p[0] $p[1] 0.016 (Br (Gry 0.8)) $null }
End 'Block'

# ---------- Spike: gai tam giác, viền trắng, nửa trái sáng, gân giữa ----------
Begin 256 256
Poly @(0, 0, 1, 0, 0.5, 1) (Br $WHITE) $null
Poly @(0.105, 0.07, 0.895, 0.07, 0.5, 0.86) (VGrad 0.105 0.07 0.895 0.86 $DK1 $DK2) $null
Poly @(0.105, 0.07, 0.5, 0.07, 0.5, 0.86) (Br (Gry 1 26)) $null
Line @(0.5, 0.12, 0.5, 0.74) (Pn (Gry 0.6 120) 0.01)
Poly @(0.2, 0.14, 0.8, 0.14, 0.5, 0.64) $null (Pn (Gry 0.5 90) 0.008)
End 'Spike'

# ---------- Slope: tam giác vuông ----------
Begin 256 256
Poly @(0, 0, 1, 0, 1, 1) (Br $WHITE) $null
Poly @(0.169, 0.07, 0.93, 0.07, 0.93, 0.831) (VGrad 0.169 0.07 0.93 0.831 $DK2 $DK1) $null
Line @(0.3, 0.14, 0.86, 0.14, 0.86, 0.7) (Pn (Gry 0.5 110) 0.012)
Poly @(0.169, 0.07, 0.5, 0.07, 0.93, 0.5, 0.93, 0.831) (Br (Gry 1 18)) $null
End 'Slope'

# ---------- Saw: 12 răng nhọn, đĩa tối, vành, nan hoa, trục có lỗ ----------
Begin 512 512
$teeth = @()
for ($i = 0; $i -lt 24; $i++) {
    $a = $i * [Math]::PI / 12
    $r = if ($i % 2 -eq 0) { 0.49 } else { 0.39 }
    $teeth += (0.5 + $r * [Math]::Cos($a))
    $teeth += (0.5 + $r * [Math]::Sin($a))
}
Poly $teeth (Br $WHITE) $null
Disc 0.5 0.5 0.355 (VGrad 0.145 0.145 0.855 0.855 $DK2 $DK1) $null
Disc 0.5 0.5 0.305 $null (Pn (Gry 0.85) 0.025)
$spoke = Pn (Gry 0.8) 0.03
for ($i = 0; $i -lt 6; $i++) {
    $a = $i * [Math]::PI / 3 + 0.2
    Line @((0.5 + 0.1 * [Math]::Cos($a)), (0.5 + 0.1 * [Math]::Sin($a)), (0.5 + 0.29 * [Math]::Cos($a)), (0.5 + 0.29 * [Math]::Sin($a))) $spoke
}
Disc 0.5 0.5 0.14 (Br $WHITE) $null
Disc 0.5 0.5 0.1 (Br $DK1) $null
Disc 0.5 0.5 0.05 (Br $WHITE) $null
Cut 0.5 0.5 0.022
End 'Saw'

# ---------- Circle / Ring ----------
Begin 256 256
Ell 0.01 0.01 0.99 0.99 (Br $WHITE) $null
End 'Circle'

Begin 256 256
Ell 0.06 0.06 0.94 0.94 $null (Pn $WHITE 0.12)
End 'Ring'

# ---------- Portal: elip đứng, viền trắng, lõi phát sáng, chevron ----------
Begin 192 576
Ell 0.01 0.005 0.99 0.995 (Br $WHITE) $null
$gp = New-Object System.Drawing.Drawing2D.GraphicsPath
$gp.AddEllipse((RectF 0.19 0.05 0.81 0.95))
$pg = New-Object System.Drawing.Drawing2D.PathGradientBrush($gp)
$pg.CenterColor = Gry 1 120
$pg.SurroundColors = [System.Drawing.Color[]]@((Gry 1 28))
$script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
$script:g.FillPath((Br ([System.Drawing.Color]::Transparent)), $gp)
$script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
$script:g.FillPath($pg, $gp)
Ell 0.19 0.05 0.81 0.95 $null (Pn (Gry 0.7 200) 0.02)
$portalChevron = Pn (Gry 1 170) 0.03
foreach ($vv in @(0.3, 0.5, 0.7)) { Line @(0.34, ($vv - 0.07), 0.62, $vv, 0.34, ($vv + 0.07)) $portalChevron }
End 'Portal'

# ---------- Pad: nửa elip, lõi sáng, chevron ----------
Begin 256 64
$script:g.SetClip((RectF 0 0 1 1))
Ell 0 -1 1 1 (Br $WHITE) $null
Ell 0.1 -0.78 0.9 0.78 (VGrad 0.1 0 0.9 0.78 (Gry 0.98) (Gry 0.7)) $null
$padChevron = Pn (Gry 0.35) 0.035
Line @(0.38, 0.12, 0.5, 0.5, 0.62, 0.12) $padChevron
End 'Pad'

# ---------- Arrow ----------
Begin 256 256
Disc 0.5 0.5 0.49 (Br (Gry 1 80)) (Pn (Gry 1 200) 0.025)
Rect 0.2 0.42 0.6 0.58 0.03 (Br $WHITE) $null
Poly @(0.55, 0.78, 0.55, 0.22, 0.86, 0.5) (Br $WHITE) (Pn $WHITE 0.025)
End 'Arrow'

# ---------- Glow ----------
Begin 256 256
$gp = New-Object System.Drawing.Drawing2D.GraphicsPath
$gp.AddEllipse((RectF 0 0 1 1))
$pg = New-Object System.Drawing.Drawing2D.PathGradientBrush($gp)
$cb = New-Object System.Drawing.Drawing2D.ColorBlend(4)
$cb.Colors = [System.Drawing.Color[]]@((Gry 1 0), (Gry 1 64), (Gry 1 143), (Gry 1 255))
$cb.Positions = [single[]]@(0, 0.5, 0.75, 1)
$pg.InterpolationColors = $cb
$script:g.FillEllipse($pg, (RectF 0 0 1 1))
End 'Glow'

# ================= TRANG TRÍ KIỂU GEOMETRY DASH (ObjectType 110..132) =================
# Mỗi sprite vẽ đúng tỉ lệ thật (rộng 1 unit, cao = h/w), thân trắng để SpriteRenderer.color nhuộm màu;
# chi tiết là lớp đen/trắng trong suốt chồng lên nên vẫn ăn màu. Size trong ObjectVisuals = (rộng, rộng).

# Hình tròn đúng tỉ lệ trên canvas không vuông (r tính theo bề rộng).
function DiscA($cu, $cv, $r, $brush, $pen) {
    $rv = $r * $script:cw / $script:ch
    Ell ($cu - $r) ($cv - $rv) ($cu + $r) ($cv + $rv) $brush $pen
}
# Khoét lỗ trong suốt.
function Hole($u0, $v0, $u1, $v1, $ru) {
    $script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $gp = RRPath $u0 $v0 $u1 $v1 $ru
    $script:g.FillPath((Br ([System.Drawing.Color]::Transparent)), $gp)
    $gp.Dispose()
    $script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
}
function DecoSpike($name, $w, $h) {
    & Begin $w $h
    Poly @(0, 0, 1, 0, 0.5, 1) (Br $WHITE) $null
    Poly @(0.5, 0, 1, 0, 0.5, 1) (Br (Gry 0 46)) $null
    Line @(0.5, 0.1, 0.5, 0.78) (Pn (Gry 0 80) 0.014)
    & End $name
}
function DecoGear($name, $px, $n, $holes) {
    & Begin $px $px
    $step = 2 * [Math]::PI / $n
    $pts = @()
    for ($i = 0; $i -lt $n; $i++) {
        foreach ($t in @(@(0.38, -0.3), @(0.48, -0.19), @(0.48, 0.19), @(0.38, 0.3))) {
            $a = ($i + $t[1]) * $step
            $pts += (0.5 + $t[0] * [Math]::Cos($a))
            $pts += (0.5 + $t[0] * [Math]::Sin($a))
        }
    }
    Poly $pts (Br $WHITE) $null
    Disc 0.5 0.5 0.32 $null (Pn (Gry 0 70) 0.012)
    Disc 0.5 0.5 0.15 $null (Pn (Gry 0 70) 0.012)
    for ($k = 0; $k -lt $holes; $k++) {
        $a = $k * 2 * [Math]::PI / $holes + 0.3
        Cut (0.5 + 0.235 * [Math]::Cos($a)) (0.5 + 0.235 * [Math]::Sin($a)) 0.05
    }
    Cut 0.5 0.5 0.09
    & End $name
}
function DecoBlock($name, $px, $detail) {
    & Begin $px $px
    Rect 0 0 1 1 0 (Br $WHITE) $null
    Rect 0.07 0.07 0.93 0.93 0 (Br (Gry 0 90)) $null
    Poly @(0.07, 0.93, 0.07, 0.6, 0.4, 0.93) (Br (Gry 1 40)) $null
    if ($detail) {
        $l = Pn (Gry 1 90) 0.012
        Line @(0.5, 0.13, 0.5, 0.87) $l
        Line @(0.13, 0.5, 0.87, 0.5) $l
        Rect 0.13 0.13 0.87 0.87 0.02 $null $l
        foreach ($p in @(@(0.1, 0.1), @(0.9, 0.1), @(0.1, 0.9), @(0.9, 0.9))) { Disc $p[0] $p[1] 0.016 (Br $WHITE) $null }
    }
    & End $name
}

# ---------- Tấm dày 1x0.5 ----------
Begin 256 128
Rect 0 0 1 1 0 (Br $WHITE) $null
Rect 0 0 1 0.16 0 (Br (Gry 0 40)) $null
Rect 0.05 0.24 0.95 0.84 0 $null (Pn (Gry 0 70) 0.01)
Line @(0.05, 0.54, 0.95, 0.54) (Pn (Gry 0 45) 0.008)
End 'DecoSlab'

# ---------- Dốc rộng 2x1 / dốc nhỏ 0.5 ----------
Begin 512 256
Poly @(0, 0, 1, 0, 1, 1) (Br $WHITE) $null
Poly @(0.2, 0.08, 0.93, 0.08, 0.93, 0.81) $null (Pn (Gry 0 70) 0.006)
Poly @(0.4, 0.04, 0.96, 0.04, 0.96, 0.6) (Br (Gry 0 30)) $null
End 'DecoSlopeWide'

Begin 128 128
Poly @(0, 0, 1, 0, 1, 1) (Br $WHITE) $null
Poly @(0.25, 0.1, 0.9, 0.1, 0.9, 0.75) $null (Pn (Gry 0 70) 0.03)
End 'DecoSlopeSmall'

# ---------- Cột 0.5x1 và cột cao 0.5x3: thân + hai mũ cột, rãnh dọc ----------
Begin 128 256
Rect 0.12 0 0.88 1 0 (Br $WHITE) $null
Rect 0 0.92 1 1 0 (Br $WHITE) $null
Rect 0 0 1 0.08 0 (Br $WHITE) $null
Rect 0.12 0.08 0.88 0.92 0 (Br (Gry 0 30)) $null
Line @(0.12, 0.915, 0.88, 0.915) (Pn (Gry 0 90) 0.02)
Line @(0.12, 0.085, 0.88, 0.085) (Pn (Gry 0 90) 0.02)
$fl = Pn (Gry 0 60) 0.03
Line @(0.38, 0.14, 0.38, 0.86) $fl
Line @(0.62, 0.14, 0.62, 0.86) $fl
End 'DecoPillar'

Begin 128 768
Rect 0.12 0 0.88 1 0 (Br $WHITE) $null
Rect 0 0.975 1 1 0 (Br $WHITE) $null
Rect 0 0 1 0.025 0 (Br $WHITE) $null
Rect 0.12 0.025 0.88 0.975 0 (Br (Gry 0 30)) $null
foreach ($vv in @(0.025, 0.34, 0.66, 0.975)) { Line @(0.12, $vv, 0.88, $vv) (Pn (Gry 0 90) 0.02) }
$fl = Pn (Gry 0 60) 0.03
Line @(0.38, 0.04, 0.38, 0.96) $fl
Line @(0.62, 0.04, 0.62, 0.96) $fl
End 'DecoPillarTall'

# ---------- Thanh dài 3x0.125 và dầm 2x0.25 ----------
Begin 768 32
Rect 0 0 1 1 0 (Br $WHITE) $null
Line @(0.01, 0.5, 0.99, 0.5) (Pn (Gry 0 70) 0.003)
Rect 0 0 1 0.3 0 (Br (Gry 0 35)) $null
End 'DecoBar'

Begin 512 64
Rect 0 0 1 1 0 (Br $WHITE) $null
Rect 0 0 1 0.22 0 (Br (Gry 0 40)) $null
Rect 0.02 0.28 0.98 0.78 0 $null (Pn (Gry 0 70) 0.005)
for ($k = 0; $k -lt 9; $k++) { DiscA (0.1 + $k * 0.1) 0.53 0.011 (Br (Gry 0 80)) $null }
End 'DecoBeam'

# ---------- Mắt xích 0.35x0.6: một mắt hình thoi tròn có lỗ ----------
Begin 112 192
Rect 0.04 0.02 0.96 0.98 0.4 (Br $WHITE) $null
Rect 0.1 0.07 0.9 0.93 0.35 $null (Pn (Gry 0 60) 0.014)
Hole 0.3 0.26 0.7 0.74 0.2
End 'DecoChain'

# ---------- Gai li ti 0.4 / thấp 1x0.5 / dài 0.6x1.5 ----------
DecoSpike 'DecoSpikeTiny' 128 128
DecoSpike 'DecoSpikeLow' 256 128
DecoSpike 'DecoSpikeTall' 192 480

# ---------- Chấm nhỏ 0.25 ----------
Begin 64 64
Ell 0.02 0.02 0.98 0.98 (Br $WHITE) $null
Disc 0.5 0.5 0.28 (Br (Gry 0 34)) $null
End 'DecoDot'

# ---------- Tròn lớn 2x2: đĩa có các vòng đồng tâm ----------
Begin 512 512
Ell 0.01 0.01 0.99 0.99 (Br $WHITE) $null
Disc 0.5 0.5 0.4 $null (Pn (Gry 0 70) 0.012)
Disc 0.5 0.5 0.27 (Br (Gry 0 26)) (Pn (Gry 0 70) 0.012)
Disc 0.5 0.5 0.13 $null (Pn (Gry 0 70) 0.012)
Disc 0.5 0.5 0.04 (Br (Gry 0 70)) $null
End 'DecoCircleBig'

# ---------- Vòng lớn 2x2: vành dày, vòng mảnh bên trong, vạch chia ----------
Begin 512 512
Ell 0.05 0.05 0.95 0.95 $null (Pn $WHITE 0.08)
Ell 0.2 0.2 0.8 0.8 $null (Pn (Gry 1 210) 0.012)
$tick = Pn (Gry 1 210) 0.012
for ($k = 0; $k -lt 24; $k++) {
    $a = $k * [Math]::PI / 12
    Line @((0.5 + 0.3 * [Math]::Cos($a)), (0.5 + 0.3 * [Math]::Sin($a)), (0.5 + 0.36 * [Math]::Cos($a)), (0.5 + 0.36 * [Math]::Sin($a))) $tick
}
Ell 0.09 0.09 0.91 0.91 $null (Pn (Gry 0 60) 0.008)
End 'DecoRingBig'

# ---------- Quầng sáng 3x3: tỏa mềm, hai vành mờ ----------
Begin 512 512
$gp = New-Object System.Drawing.Drawing2D.GraphicsPath
$gp.AddEllipse((RectF 0 0 1 1))
$pg = New-Object System.Drawing.Drawing2D.PathGradientBrush($gp)
$cb = New-Object System.Drawing.Drawing2D.ColorBlend(4)
$cb.Colors = [System.Drawing.Color[]]@((Gry 1 0), (Gry 1 24), (Gry 1 80), (Gry 1 170))
$cb.Positions = [single[]]@(0, 0.35, 0.7, 1)
$pg.InterpolationColors = $cb
$script:g.FillEllipse($pg, (RectF 0 0 1 1))
Disc 0.5 0.5 0.42 $null (Pn (Gry 1 60) 0.01)
Disc 0.5 0.5 0.3 $null (Pn (Gry 1 40) 0.008)
End 'DecoHalo'

# ---------- Đốm sáng nhỏ 0.6: lõi sáng + sao 4 cánh ----------
Begin 128 128
$gp = New-Object System.Drawing.Drawing2D.GraphicsPath
$gp.AddEllipse((RectF 0 0 1 1))
$pg = New-Object System.Drawing.Drawing2D.PathGradientBrush($gp)
$cb = New-Object System.Drawing.Drawing2D.ColorBlend(3)
$cb.Colors = [System.Drawing.Color[]]@((Gry 1 0), (Gry 1 70), (Gry 1 200))
$cb.Positions = [single[]]@(0, 0.55, 1)
$pg.InterpolationColors = $cb
$script:g.FillEllipse($pg, (RectF 0 0 1 1))
Poly @(0.5, 0.02, 0.58, 0.42, 0.98, 0.5, 0.58, 0.58, 0.5, 0.98, 0.42, 0.58, 0.02, 0.5, 0.42, 0.42) (Br (Gry 1 235)) $null
Disc 0.5 0.5 0.1 (Br $WHITE) $null
End 'DecoGlowSmall'

# ---------- Bánh răng lớn 2x2 (12 răng, 4 lỗ) / nhỏ 0.5 (8 răng, 3 lỗ) ----------
DecoGear 'DecoGearBig' 512 12 4
DecoGear 'DecoGearSmall' 256 8 3

# ---------- Khối lớn 2x2 (chia ô, bu-lông) / khối mini 0.5 ----------
DecoBlock 'DecoBlockBig' 512 $true
DecoBlock 'DecoBlockMini' 128 $false

# ---------- Ô vuông lớn 2x2: khung rỗng có hai đường chéo ----------
Begin 512 512
Rect 0 0 1 1 0 (Br $WHITE) $null
Hole 0.14 0.14 0.86 0.86 0
$dg = Pn $WHITE 0.035
Line @(0.14, 0.14, 0.86, 0.86) $dg
Line @(0.14, 0.86, 0.86, 0.14) $dg
Rect 0.06 0.06 0.94 0.94 0 $null (Pn (Gry 0 60) 0.008)
Disc 0.5 0.5 0.06 (Br $WHITE) $null
End 'DecoSquareBig'

# ---------- Mũi tên dài 1.5x0.75 ----------
Begin 384 192
Poly @(0, 0.66, 0.66, 0.66, 0.66, 0.95, 1, 0.5, 0.66, 0.05, 0.66, 0.34, 0, 0.34, 0.1, 0.5) (Br $WHITE) $null
Poly @(0.66, 0.5, 1, 0.5, 0.66, 0.05) (Br (Gry 0 40)) $null
Line @(0.16, 0.5, 0.6, 0.5) (Pn (Gry 0 80) 0.008)
End 'DecoArrowLong'

# ---------- Tam giác lớn 2x2 ----------
Begin 512 512
Poly @(0, 0, 1, 0, 0.5, 1) (Br $WHITE) $null
Poly @(0.145, 0.07, 0.855, 0.07, 0.5, 0.78) (Br (Gry 0 80)) $null
Poly @(0.5, 0.07, 0.855, 0.07, 0.5, 0.78) (Br (Gry 0 40)) $null
Poly @(0.145, 0.07, 0.855, 0.07, 0.5, 0.78) $null (Pn (Gry 1 130) 0.01)
End 'DecoTriangleBig'

# ================= ICON NGƯỜI CHƠI =================

# ---------- Cube: khối bo góc, khung tối, mặt có mắt và miệng ----------
Begin 256 256
Rect 0.03 0.03 0.97 0.97 0.07 (Br $BLACK) $null
Rect 0.08 0.08 0.92 0.92 0.04 (Br $WHITE) $null
Rect 0.25 0.25 0.75 0.75 0.02 (Br $BLACK) $null
Rect 0.3 0.3 0.7 0.7 0.01 (Br $SEC) $null
Rect 0.36 0.5 0.45 0.62 0.01 (Br $BLACK) $null
Rect 0.55 0.5 0.64 0.62 0.01 (Br $BLACK) $null
Rect 0.37 0.36 0.63 0.43 0.01 (Br $BLACK) $null
foreach ($p in @(@(0.15, 0.15), @(0.85, 0.15), @(0.15, 0.85), @(0.85, 0.85))) { Disc $p[0] $p[1] 0.022 (Br $SEC) $null }
End 'Cube'

# ---------- Ship: tàu hình nêm, buồng lái kính, mũi xám, cánh đuôi ----------
Begin 256 256
$ol = Pn $BLACK 0.035
Ell 0.2 0.42 0.58 0.9 (Br $BLACK) $null
Ell 0.245 0.46 0.535 0.84 (Br (Col 0.55 0.8 0.9)) $null
Ell 0.29 0.64 0.38 0.76 (Br (Gry 1 200)) $null
Poly @(0.04, 0.04, 0.2, 0.2, 0.04, 0.42) (Br $SEC) $ol
Poly @(0.04, 0.14, 0.04, 0.56, 0.97, 0.41, 0.97, 0.3) (Br $WHITE) $ol
Poly @(0.6, 0.464, 0.97, 0.41, 0.97, 0.3, 0.6, 0.236) (Br $SEC) $ol
Line @(0.12, 0.35, 0.5, 0.35) (Pn (Gry 0.45) 0.015)
End 'Ship'

# ---------- Ball: bánh xe 8 múi trắng/xám, trục giữa ----------
Begin 256 256
Disc 0.5 0.5 0.48 (Br $BLACK) $null
$r = RectF 0.07 0.07 0.93 0.93
for ($i = 0; $i -lt 8; $i++) {
    $b = if ($i % 2 -eq 0) { Br $WHITE } else { Br $SEC }
    $script:g.FillPie($b, [int]$r.X, [int]$r.Y, [int]$r.Width, [int]$r.Height, ($i * 45), 45)
}
Disc 0.5 0.5 0.15 (Br $BLACK) $null
Disc 0.5 0.5 0.08 (Br $WHITE) $null
End 'Ball'

# ---------- Ufo: đĩa bay có vòm kính, đèn viền, chân đế ----------
Begin 256 256
Rect 0.3 0.12 0.7 0.3 0.04 (Br $SEC) (Pn $BLACK 0.025)
$dome = RectF 0.28 0.0 0.72 0.8
$script:g.FillPie((Br (Col 0.75 0.93 1 230)), [int]$dome.X, [int]$dome.Y, [int]$dome.Width, [int]$dome.Height, 180, 180)
$script:g.DrawPie((Pn $BLACK 0.03), [int]$dome.X, [int]$dome.Y, [int]$dome.Width, [int]$dome.Height, 180, 180)
Ell 0.36 0.52 0.46 0.62 (Br (Gry 1 190)) $null
Ell 0.01 0.22 0.99 0.58 (Br $WHITE) (Pn $BLACK 0.03)
foreach ($u in @(0.22, 0.5, 0.78)) { Disc $u 0.4 0.045 (Br $SEC) (Pn $BLACK 0.015) }
End 'Ufo'

# ---------- Wave: mũi phi tiêu hướng phải ----------
Begin 256 256
Poly @(0.04, 0.93, 0.04, 0.07, 1.0, 0.5) (Br $BLACK) $null
Poly @(0.13, 0.78, 0.13, 0.22, 0.8, 0.5) (Br $WHITE) $null
Poly @(0.45, 0.64, 0.45, 0.36, 0.8, 0.5) (Br $SEC) $null
Line @(0.13, 0.5, 0.45, 0.5) (Pn (Gry 0.45) 0.02)
End 'Wave'

# ---------- Robot: đầu có kính ngắm, ăng-ten, hai chân ----------
Begin 256 256
Line @(0.5, 0.88, 0.5, 0.97) (Pn $BLACK 0.03)
Disc 0.5 0.965 0.035 (Br $SEC) (Pn $BLACK 0.015)
Rect 0.24 0.04 0.4 0.4 0.02 (Br $SEC) (Pn $BLACK 0.025)
Rect 0.6 0.04 0.76 0.4 0.02 (Br $SEC) (Pn $BLACK 0.025)
Rect 0.2 0.36 0.8 0.88 0.05 (Br $BLACK) $null
Rect 0.25 0.41 0.75 0.83 0.03 (Br $WHITE) $null
Rect 0.48 0.56 0.74 0.76 0.02 (Br $BLACK) $null
Rect 0.64 0.62 0.71 0.7 0.01 (Br $SEC) $null
Disc 0.31 0.77 0.022 (Br $SEC) $null
Disc 0.31 0.47 0.022 (Br $SEC) $null
End 'Robot'

# ---------- Spider: thân tròn, mắt to, bốn chân khớp ----------
Begin 256 256
$legOut = Pn $BLACK 0.07
$legIn = Pn $SEC 0.035
foreach ($s in @(1, -1)) {
    foreach ($leg in @(@(0.36, 0.34, 0.14, 0.52, 0.1, 0.07), @(0.42, 0.22, 0.27, 0.3, 0.25, 0.05))) {
        $uv = @()
        for ($k = 0; $k -lt 6; $k += 2) {
            $uv += $(if ($s -eq 1) { $leg[$k] } else { 1 - $leg[$k] })
            $uv += $leg[$k + 1]
        }
        Line $uv $legOut
        Line $uv $legIn
    }
}
Disc 0.5 0.4 0.28 (Br $BLACK) $null
Disc 0.5 0.4 0.23 (Br $WHITE) $null
Ell 0.5 0.36 0.7 0.52 (Br $BLACK) $null
Disc 0.62 0.44 0.035 (Br $SEC) $null
End 'Spider'

# ---------- Swing: thân tròn kẹp giữa hai cánh ----------
Begin 256 256
Line @(0.5, 0.78, 0.5, 0.86) (Pn $BLACK 0.04)
Line @(0.5, 0.22, 0.5, 0.14) (Pn $BLACK 0.04)
Rect 0.15 0.84 0.85 0.96 0.05 (Br $SEC) (Pn $BLACK 0.025)
Rect 0.15 0.04 0.85 0.16 0.05 (Br $SEC) (Pn $BLACK 0.025)
Disc 0.5 0.5 0.31 (Br $BLACK) $null
Disc 0.5 0.5 0.26 (Br $WHITE) $null
Disc 0.5 0.5 0.13 (Br $BLACK) $null
Disc 0.5 0.5 0.085 (Br $SEC) $null
End 'Swing'

# ---------- .meta: import dạng Sprite, PPU = bề rộng (1 block = 1 unit), không mipmap ----------
foreach ($f in Get-ChildItem $OutDir -Filter *.png) {
    $meta = "$($f.FullName).meta"
    if (Test-Path $meta) { continue }
    $img = [System.Drawing.Image]::FromFile($f.FullName)
    $ppu = $img.Width
    $img.Dispose()
    $guid = [guid]::NewGuid().ToString('N')
    @"
fileFormatVersion: 2
guid: $guid
TextureImporter:
  serializedVersion: 12
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
  alphaIsTransparency: 1
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  spriteMode: 1
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {x: 0.5, y: 0.5}
  spritePixelsToUnits: $ppu
  spriteGenerateFallbackPhysicsShape: 0
  textureType: 8
  textureShape: 1
  maxTextureSize: 2048
  userData:
"@ | Set-Content -Path $meta -Encoding utf8
}

Write-Host 'Xong.'
