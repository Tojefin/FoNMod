# make_named.ps1 — full "variant C" decompilation pipeline:
#   de4dot (Eazfuscator cleanup + string decrypt) -> decompile -> typemap/membermap -> anchor rename -> decompile named.
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Modding\make_named.ps1
#   powershell ... -SkipDe4dot        # reuse existing Modding\clean\*-cleaned.exe
#   powershell ... -SkipDx9           # DX11 only
#
# Inputs:  ForceOfNatureDX11.exe.bak / ForceOfNature.exe.bak (pristine), Modding\decompiled\DX11_readable (for typemap)
# Outputs: Modding\clean\ForceOfNatureDX11-cleaned.exe / -named.exe / ForceOfNature-cleaned.exe
#          Modding\clean\typemap_dx11.tsv, membermap_dx11.tsv, naming_log.tsv
#          Modding\decompiled\DX11_clean, DX11_named, DX9_clean
# NOTE: cleaned/named assemblies are READING COPIES ONLY — metadata tokens differ from the shipped exe!
#       Mods/patcher must keep using tokens of the ORIGINAL ForceOfNatureDX11.exe (see 20-hookmap-dx11.md).
param(
    [switch]$SkipDe4dot,
    [switch]$SkipDx9
)
$ErrorActionPreference = 'Stop'
$modding = $PSScriptRoot
$root    = Split-Path $modding -Parent
$de4dot  = Join-Path $modding 'tools\de4dot\de4dot.exe'
$dnspy   = Join-Path $modding 'tools\dnSpy\dnSpy.Console.exe'
$namer   = Join-Path $modding 'build\FoNNamer.exe'
$clean   = Join-Path $modding 'clean'
$dec     = Join-Path $modding 'decompiled'
$cecil   = Join-Path $modding 'tools\nuget\cecil\lib\net40\Mono.Cecil.dll'

New-Item -ItemType Directory -Force -Path $clean | Out-Null

# 0. build FoNNamer
Write-Host '=== Building FoNNamer.exe ==='
$csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
& $csc /nologo /warn:0 /out:$namer /r:$cecil "$modding\src\Namer\Namer.cs"
if ($LASTEXITCODE -ne 0) { throw "Namer build failed ($LASTEXITCODE)" }
Copy-Item $cecil (Join-Path $modding 'build\Mono.Cecil.dll') -Force

function Invoke-De4dot([string]$bak, [string]$out) {
    Write-Host "=== de4dot: $(Split-Path $bak -Leaf) ==="
    cmd /c "`"$de4dot`" -f `"$bak`" -o `"$out`" < NUL > `"$clean\de4dot-last.log`" 2>&1"
    if (-not (Test-Path $out)) { Get-Content "$clean\de4dot-last.log"; throw "de4dot failed for $bak" }
}

function Invoke-Decompile([string]$asm, [string]$outDir) {
    Write-Host "=== dnSpy: $(Split-Path $asm -Leaf) -> $outDir ==="
    Remove-Item $outDir -Recurse -Force -ErrorAction SilentlyContinue
    & $dnspy --no-color -o $outDir --asm-path $root $asm | Out-Null
    $n = (Get-ChildItem $outDir -Recurse -Filter *.cs | Measure-Object).Count
    Write-Host "    $n .cs files"
}

# --- DX11 ---
$dx11bak   = Join-Path $root 'ForceOfNatureDX11.exe.bak'
$dx11clean = Join-Path $clean 'ForceOfNatureDX11-cleaned.exe'
$dx11named = Join-Path $clean 'ForceOfNatureDX11-named.exe'

if (-not $SkipDe4dot) { Invoke-De4dot $dx11bak $dx11clean }
if (-not (Test-Path $dx11clean)) { throw "missing $dx11clean (run without -SkipDe4dot)" }

Invoke-Decompile $dx11clean (Join-Path $dec 'DX11_clean')

Write-Host '=== FoNNamer map (DX11_readable <-> DX11_clean) ==='
& $namer map (Join-Path $dec 'DX11_readable') (Join-Path $dec 'DX11_clean\ForceOfNatureDX11') (Join-Path $clean 'typemap_dx11.tsv')
if ($LASTEXITCODE -ne 0) { throw 'map failed' }

Write-Host '=== FoNNamer rename (anchors) ==='
& $namer rename $dx11bak $dx11clean `
    (Join-Path $clean 'typemap_dx11.tsv') `
    (Join-Path $clean 'membermap_dx11.tsv') `
    (Join-Path $modding 'src\Namer\anchors_dx11.tsv') `
    $dx11named `
    (Join-Path $clean 'naming_log.tsv')
if ($LASTEXITCODE -ne 0) { throw 'rename failed' }

Invoke-Decompile $dx11named (Join-Path $dec 'DX11_named')

# --- DX9 (de4dot + decompile only; anchors need a DX9 hookmap) ---
if (-not $SkipDx9) {
    $dx9bak   = Join-Path $root 'ForceOfNature.exe.bak'
    $dx9clean = Join-Path $clean 'ForceOfNature-cleaned.exe'
    if (-not $SkipDe4dot) { Invoke-De4dot $dx9bak $dx9clean }
    if (Test-Path $dx9clean) { Invoke-Decompile $dx9clean (Join-Path $dec 'DX9_clean') }
}

Write-Host ''
Write-Host 'DONE.'
Write-Host '  named tree:   Modding\decompiled\DX11_named\ForceOfNatureDX11  <- READ THIS'
Write-Host '  clean tree:   Modding\decompiled\DX11_clean\ForceOfNatureDX11'
Write-Host '  DX9 tree:     Modding\decompiled\DX9_clean\ForceOfNature'
Write-Host '  naming log:   Modding\clean\naming_log.tsv'
