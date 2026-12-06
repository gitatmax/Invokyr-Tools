# Publishes this mod to Pacmax through the API: makes the listing, then uploads the release zip.
# Needs an access token from your Pacmax dashboard:  $env:PACMAX_TOKEN = '...'
# Usage:  .\publish.ps1            listing + release
#         .\publish.ps1 -ReleaseOnly  new version of a listing that exists
#         .\publish.ps1 -Private          listing only you can see, to check it first
param(
  [string]$Site = 'https://pacmax.org',
  [switch]$ReleaseOnly,
  [switch]$Private
)
$ErrorActionPreference = 'Stop'
if (-not $env:PACMAX_TOKEN) { throw 'Set $env:PACMAX_TOKEN to an access token from your Pacmax dashboard.' }
$dir = $PSScriptRoot
$pac = Get-Content (Join-Path $dir 'pac.json') -Raw | ConvertFrom-Json
$zip = Join-Path $dir "dist\$($pac.slug)-$($pac.version).zip"
if (-not (Test-Path $zip)) { throw "Missing $zip. Run .\pack.ps1 first." }
$auth = "Authorization: Bearer $env:PACMAX_TOKEN"

function Say($code, $body) {
  if ($code -notmatch '^2') { throw "Pacmax answered $code`n$body" }
}

if (-not $ReleaseOnly) {
  $listing = [ordered]@{
    tool       = $pac.tool
    name       = $pac.name
    slug       = $pac.slug
    category   = $pac.category
    tags       = @($pac.tags)
    license    = $pac.license
    visibility = $(if ($Private) { 'private' } else { $pac.visibility })
    readme     = Get-Content (Join-Path $dir 'README.md') -Raw
  }
  $tmp = New-TemporaryFile
  [IO.File]::WriteAllText($tmp, ($listing | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
  $out = & curl.exe -sS -w "`n%{http_code}" -X POST "$Site/api/v1/pacs" -H $auth -H 'Content-Type: application/json' --data-binary "@$tmp"
  Remove-Item $tmp
  Say $out[-1] ($out[0..($out.Count - 2)] -join "`n")
  "Listing made: $Site/t/$($pac.tool)/$($pac.slug)"
}

$out = & curl.exe -sS -w "`n%{http_code}" -X POST "$Site/api/v1/pacs/$($pac.tool)/$($pac.slug)/versions" -H $auth `
  --form-string "version=$($pac.version)" --form-string "platforms=$(@($pac.platforms) -join ',')" `
  --form-string "changelog=$($pac.changelog)" -F "file=@$zip;type=application/zip"
Say $out[-1] ($out[0..($out.Count - 2)] -join "`n")
"Release $($pac.version) uploaded."
