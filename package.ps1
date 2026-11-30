# Assembles the player-facing release package (no compiling needed by end users):
#   Modding\release\FoNMod-v<Version>\  and  FoNMod-v<Version>.zip
# Run build.ps1 first (or let this script call it).
param(
    [string]$Version = "1.0.0",
    [switch]$SkipBuild
)
$ErrorActionPreference = 'Stop'
$modding = $PSScriptRoot
$dist = Join-Path $modding 'dist'
$tpl = Join-Path $modding 'release_template'
$relRoot = Join-Path $modding 'release'
$rel = Join-Path $relRoot "FoNMod-v$Version"

if (-not $SkipBuild) { & (Join-Path $modding 'build.ps1') }
if (-not (Test-Path (Join-Path $dist 'FoNModLoader.dll'))) { throw 'dist not built' }

if (Test-Path $relRoot) { Remove-Item $relRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path $rel | Out-Null
New-Item -ItemType Directory -Force -Path "$rel\Mods", "$rel\ModSDK\refs" | Out-Null

# runtime payload (goes into the game root)
Copy-Item "$dist\FoNModLoader.dll" $rel -Force
Copy-Item "$dist\0Harmony.dll"     $rel -Force
Copy-Item "$dist\Mono.Cecil.dll"   $rel -Force
Copy-Item "$dist\FoNPatcher.exe"   $rel -Force
Copy-Item "$dist\Mods\*.dll"       "$rel\Mods\" -Force

# templates
Copy-Item "$tpl\Install.bat"   $rel -Force
Copy-Item "$tpl\Uninstall.bat" $rel -Force
Copy-Item "$tpl\README.txt"    $rel -Force
Copy-Item "$tpl\Mods\README-MODS.txt" "$rel\Mods\" -Force
Copy-Item "$tpl\ModSDK\ExampleMod.cs"        "$rel\ModSDK\" -Force
Copy-Item "$tpl\ModSDK\HOWTO-AUTHOR-MODS.md" "$rel\ModSDK\" -Force

# ModSDK references (mod authors compile against these; SlimDX comes from the game dir)
Copy-Item "$dist\FoNModLoader.dll" "$rel\ModSDK\refs\" -Force
Copy-Item "$dist\0Harmony.dll"     "$rel\ModSDK\refs\" -Force

# version stamp
Set-Content -Path "$rel\VERSION.txt" -Value $Version -Encoding ASCII

# zip
$zip = Join-Path $relRoot "FoNMod-v$Version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($rel, $zip)

Write-Host "Release package:"
Get-ChildItem $rel -Recurse -File | Select-Object @{N='Path';E={$_.FullName.Replace("$rel\",'')}}, @{N='KB';E={[math]::Round($_.Length/1KB,1)}} | Format-Table -AutoSize
Write-Host ("ZIP: {0} ({1:N1} KB)" -f $zip, ((Get-Item $zip).Length/1KB))
