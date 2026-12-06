# Builds dist\<slug>-<version>.zip: the DLL from the game folder plus README.md, flat.
# Usage:  .\pack.ps1
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
$pac = Get-Content (Join-Path $dir 'pac.json') -Raw | ConvertFrom-Json

# Find Invokyr through Steam's library list.
$steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamPath
$libs = Select-String -Path (Join-Path $steam 'steamapps\libraryfolders.vdf') -Pattern '"path"\s+"([^"]+)"' |
  ForEach-Object { $_.Matches[0].Groups[1].Value -replace '\\\\', '\' }
$game = $libs | ForEach-Object { Join-Path $_ 'steamapps\common\Invokyr' } | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $game) { throw 'Invokyr was not found in any Steam library.' }

$dll = Join-Path $game $pac.dll
if (-not (Test-Path $dll)) { throw "Missing $dll" }
$built = (Get-Item $dll).VersionInfo.FileVersion
if (-not $built.StartsWith($pac.version)) { throw "pac.json says $($pac.version) but the DLL is $built. Fix one of them." }

$zip = Join-Path $dir "dist\$($pac.slug)-$($pac.version).zip"
if (Test-Path $zip) { throw "$zip already exists. Releases cannot be replaced, so bump the version." }
New-Item -ItemType Directory -Force (Split-Path $zip) | Out-Null
Compress-Archive -Path $dll, (Join-Path $dir 'README.md') -DestinationPath $zip
"Packed $zip"
"SHA-256 " + (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
