# Shared WCAG 2.1 relative-luminance / contrast helpers.
# Dot-source this: . "$PSScriptRoot\contrast-lib.ps1"

function ConvertTo-Linear([double] $channel) {
    $c = $channel / 255.0
    if ($c -le 0.03928) { return $c / 12.92 }
    return [Math]::Pow((($c + 0.055) / 1.055), 2.4)
}

function Get-Luminance([string] $hex) {
    $h = $hex.TrimStart('#')
    $r = [Convert]::ToInt32($h.Substring(0, 2), 16)
    $g = [Convert]::ToInt32($h.Substring(2, 2), 16)
    $b = [Convert]::ToInt32($h.Substring(4, 2), 16)
    return 0.2126 * (ConvertTo-Linear $r) + 0.7152 * (ConvertTo-Linear $g) + 0.0722 * (ConvertTo-Linear $b)
}

function Get-Contrast([string] $fg, [string] $bg) {
    $l1 = Get-Luminance $fg
    $l2 = Get-Luminance $bg
    $lighter = [Math]::Max($l1, $l2)
    $darker  = [Math]::Min($l1, $l2)
    return ($lighter + 0.05) / ($darker + 0.05)
}
