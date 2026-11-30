# FoNMod project build: compiles loader, mods and patcher into Modding\dist\ (installable package).
# Nothing is written into the game directory by this script — use install.ps1 for that.
$ErrorActionPreference = 'Stop'
$modding = $PSScriptRoot
$dist = Join-Path $modding 'dist'

$csc = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
$fx2 = 'C:\Windows\Microsoft.NET\Framework\v2.0.50727'
$sysCore = 'C:\Windows\assembly\GAC_MSIL\System.Core\3.5.0.0__b77a5c561934e089\System.Core.dll'
$cecil = Join-Path $modding 'tools\nuget\cecil\lib\net40\Mono.Cecil.dll'
$harmony35 = Join-Path $modding 'tools\nuget\harmony\lib\net35\0Harmony.dll'
$slimdx = Join-Path $modding 'tools\ref\SlimDX.dll'

# shared framework refs for net35 game-side assemblies (runtime assemblies as refs; the
# "Reference Assemblies v3.5" folder on this machine is incomplete)
$net35refs = @(
    "/r:$fx2\mscorlib.dll",
    "/r:$fx2\System.dll",
    "/r:$sysCore",
    "/r:$fx2\System.Windows.Forms.dll",
    "/r:$fx2\System.Drawing.dll",
    "/r:$slimdx"
)

New-Item -ItemType Directory -Force -Path $dist, "$dist\Mods" | Out-Null
Copy-Item $harmony35 "$dist\0Harmony.dll" -Force

Write-Host '=== Building FoNModLoader.dll (net35) ==='
& $csc /nologo /noconfig /nostdlib+ /warn:0 /target:library `
    /out:"$dist\FoNModLoader.dll" `
    @net35refs `
    /r:"$dist\0Harmony.dll" `
    "$modding\src\Loader\*.cs"
if ($LASTEXITCODE -ne 0) { throw "Loader build failed ($LASTEXITCODE)" }

Write-Host '=== Building mods (net35) ==='
$modRefs = @(
    "/r:$fx2\mscorlib.dll",
    "/r:$fx2\System.dll",
    "/r:$sysCore",
    "/r:$fx2\System.Windows.Forms.dll",
    "/r:$fx2\System.Drawing.dll",
    "/r:$slimdx",
    "/r:$dist\FoNModLoader.dll",
    "/r:$dist\0Harmony.dll"
)
Get-ChildItem "$modding\src\Mods" -Filter *.cs | ForEach-Object {
    $modName = $_.BaseName
    Write-Host "  -> $modName.dll"
    & $csc /nologo /noconfig /nostdlib+ /warn:0 /target:library `
        /out:"$dist\Mods\$modName.dll" `
        @modRefs `
        $_.FullName
    if ($LASTEXITCODE -ne 0) { throw "Mod build failed: $modName ($LASTEXITCODE)" }
}

Write-Host '=== Building FoNPatcher.exe (net4x) ==='
& $csc /nologo /warn:0 /target:exe /platform:x86 `
    /out:"$dist\FoNPatcher.exe" `
    /r:"$cecil" `
    "$modding\src\Patcher\*.cs"
if ($LASTEXITCODE -ne 0) { throw "Patcher build failed ($LASTEXITCODE)" }

Copy-Item $cecil "$dist\Mono.Cecil.dll" -Force

Write-Host '=== dist contents ==='
Get-ChildItem $dist -Recurse -File | Select-Object @{N='Path';E={$_.FullName.Replace("$dist\",'')}}, @{N='KB';E={[math]::Round($_.Length/1KB,1)}} | Format-Table -AutoSize
Write-Host 'Build OK. Run install.ps1 to deploy into a game directory.'
