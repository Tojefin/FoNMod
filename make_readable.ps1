$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent   # game dir
$src  = Join-Path $PSScriptRoot 'decompiled\DX11\ForceOfNatureDX11'
$dst  = Join-Path $PSScriptRoot 'decompiled\DX11_readable'
$mapFile = Join-Path $root 'Mods\strings_ForceOfNatureDX11.json'

$prefix = '#=qKXjJehHtIxkzaHwbdi$HA9Tsmq8meuKHCBAOV7eRNyI='
$method = '#=qDz2H7zS3DeTse80Jxxugwg=='
$pattern = [regex]::Escape($prefix) + '\.' + [regex]::Escape($method) + '\((\d+)\)'
$re = [regex]$pattern

# load key -> string map
$json = Get-Content $mapFile -Raw | ConvertFrom-Json
$map = @{}
foreach ($p in $json.strings.PSObject.Properties) { $map[$p.Name] = [string]$p.Value }
Write-Host "Loaded $($map.Count) strings"

function Esc([string]$s) {
    $sb = New-Object System.Text.StringBuilder
    foreach ($ch in $s.ToCharArray()) {
        switch ($ch) {
            '"'  { [void]$sb.Append('\"') }
            '\'  { [void]$sb.Append('\\') }
            "`n" { [void]$sb.Append('\n') }
            "`r" { [void]$sb.Append('\r') }
            "`t" { [void]$sb.Append('\t') }
            default {
                $code = [int]$ch
                if ($code -lt 32 -or $code -eq 127) { [void]$sb.Append('\u' + $code.ToString('x4')) }
                else { [void]$sb.Append($ch) }
            }
        }
    }
    return $sb.ToString()
}

if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
New-Item -ItemType Directory -Force -Path $dst | Out-Null

$evaluator = [System.Text.RegularExpressions.MatchEvaluator]{
    param($m)
    $key = $m.Groups[1].Value
    if ($map.ContainsKey($key)) { return '"' + (Esc $map[$key]) + '"' }
    return $m.Value
}

$files = Get-ChildItem $src -Filter *.cs
$count = 0; $repl = 0
foreach ($f in $files) {
    $text = [System.IO.File]::ReadAllText($f.FullName)
    $new = $re.Replace($text, $evaluator)
    if ($new -ne $text) { $repl += ([regex]::Matches($text, $pattern)).Count }
    [System.IO.File]::WriteAllText((Join-Path $dst $f.Name), $new, (New-Object System.Text.UTF8Encoding($false)))
    $count++
}
Write-Host "Processed $count files, $repl decryptor calls replaced -> $dst"
