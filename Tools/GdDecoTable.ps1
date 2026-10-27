# Sinh bảng trang trí Geometry Dash (Assets/_Project/Scripts/Core/Import/GdDecoTable.cs) từ object.json của OpenGD.
# Tải: https://raw.githubusercontent.com/Open-GD/OpenGD/main/Content/Custom/object.json
# Xem phân loại:  pwsh Tools/GdDecoTable.ps1 -Json object.json -Report
# Ghi dữ liệu:    pwsh Tools/GdDecoTable.ps1 -Json object.json -Out deco.txt   (dán vào hằng Data của GdDecoTable)
param([string]$Json, [string]$Out, [switch]$Report)
$d = Get-Content $Json -Raw | ConvertFrom-Json -AsHashtable

# Thứ tự quan trọng: luật đầu tiên khớp thắng. '' = bỏ (không đoán được hình/vị trí).
$rules = @(
    @('', 'outline|edge|persp|corner|gridline|emptyframe|pixelart|gjhand|gj_|skull|sign|qmark|exmark|keyhole|potion|heart|flower|grass|cloud|smoke|fire|lava|water|explosion|lightning|anim|eparticle|paint|rainbow|img|match|edit|art_|_art|spikeart|grassart|^d_b_|detail|part_|_part|piece|puzzle|wavebg|cross|none|staranim|pole|rod_'),
    @('G', 'light|glow|gradient|shine'),
    @('R', 'ring|pickupcircle'),
    @('W', 'cogwheel|cartwheel|spikewheel|wheel|saw|gear|spiral|swirve|looped|rotating'),
    @('A', 'arrow'),
    @('B', 'slope_square|triangle_._square'),
    @('L', 'slope'),
    @('T', 'triangle|thorn|fakespike|spike|pit_|zag'),
    @('C', 'ball|circle|bubble|drops'),
    @('V', 'chain|link|pillar|d_bar_'),
    @('I', 'smallbar|line|plank'),
    @('S', 'whiteblock|largesquare|bgcolor|_color|color_'),
    @('B', 'block|square|brick|tile|base')
)

$rows = @()
foreach ($e in $d.GetEnumerator()) {
    $v = $e.Value
    if ($v.object_type -ne 7) { continue }
    $t = $v.texture_name.ToLower()
    $kind = $null
    foreach ($r in $rules) { if ($t -match $r[1]) { $kind = $r[0]; break } }
    if ($null -eq $kind) { $kind = '?' }
    $rows += [pscustomobject]@{ Id = [int]$e.Key; Kind = $kind; Tex = $t; Z = $v.default_z_layer; Ch = $v.default_primary_channel }
}

if ($Report) {
    $rows | Group-Object Kind | Sort-Object Count -Desc | % {
        "== $($_.Name) $($_.Count)"
        ($_.Group | Sort-Object Id | Select-Object -First 45 | % { "$($_.Id):$($_.Tex -replace '_001\.png$','')" }) -join '  '
    }
}

if ($Out) {
    $sb = [System.Text.StringBuilder]::new()
    $line = '            "'
    foreach ($r in ($rows | ? { $_.Kind -ne '' -and $_.Kind -ne '?' } | Sort-Object Id)) {
        $item = "$($r.Id):$($r.Kind):$($r.Z):$($r.Ch);"
        if ($line.Length + $item.Length -gt 118) { [void]$sb.AppendLine($line + '" +'); $line = '            "' }
        $line += $item
    }
    [void]$sb.AppendLine($line + '";')
    Set-Content -Path $Out -Value $sb.ToString() -NoNewline -Encoding utf8
    "kept: $(@($rows | ? { $_.Kind -ne '' -and $_.Kind -ne '?' }).Count) / $($rows.Count)"
}
