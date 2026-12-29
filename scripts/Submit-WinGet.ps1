[CmdletBinding()]
param(
  [Parameter(Mandatory)][string]$Version
)

# Opens the WinGet pull request for a release, once. wingetcreate copies the last merged manifest, so the fields that
# come from this repo are set again from packaging/product.json before it is submitted.

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repoRoot = Split-Path -Parent $PSScriptRoot
$config = Get-Content (Join-Path $repoRoot 'packaging/product.json') -Raw | ConvertFrom-Json
if (-not $env:WINGET_TOKEN) { throw 'WINGET_TOKEN is not set.' }
$id = 'meop.WinEnvEdit'
$title = "New version: $id version $Version"
$owner, $name = $config.repository -split '/'

$env:GH_TOKEN = $env:WINGET_TOKEN
$fork = gh api user --jq .login
if ($LASTEXITCODE -ne 0) { throw 'Could not read the token owner.' }

# wingetcreate opens each PR from a branch of the fork named for the version. PRs are found from those branches, not
# through search, whose index can lag behind a PR just opened.
function Get-OpenOrMerged {
  $branches = @(gh api "repos/$fork/winget-pkgs/branches" --paginate --jq ".[].name | select(startswith(`"$id-$Version-`"))" 2>&1)
  if ($LASTEXITCODE -ne 0) {
    # no fork yet: wingetcreate makes it, and there is no PR
    if ("$branches" -match 'HTTP 404') { return }
    throw "Could not list the fork's branches: $branches"
  }
  foreach ($branch in $branches) {
    $pr = gh api "repos/microsoft/winget-pkgs/pulls?head=${fork}:$branch&state=all" --jq '.[] | select(.state == "open" or .merged_at != null) | .number'
    if ($LASTEXITCODE -ne 0) { throw 'Could not list WinGet pull requests.' }
    if ($pr) { return $pr }
  }
}

$existing = Get-OpenOrMerged
if ($existing) {
  "WinGet already has #$existing for $Version."
  exit 0
}

Invoke-WebRequest -Uri https://aka.ms/wingetcreate/latest -OutFile wingetcreate.exe
$base = "https://github.com/$($config.repository)/releases/download/v$Version"
$urls = 'x64', 'arm64' | ForEach-Object { "$base/$($config.installerAsset -replace '\{arch\}', $_)" }
$out = Join-Path $repoRoot 'out/winget'
./wingetcreate.exe update $id --version $Version --urls @urls --out $out --token $env:WINGET_TOKEN
if ($LASTEXITCODE -ne 0) { throw 'wingetcreate could not make the manifest.' }

$dir = Join-Path $out "manifests/m/meop/WinEnvEdit/$Version"
$locale = Join-Path $dir "$id.locale.en-US.yaml"
$text = [IO.File]::ReadAllText($locale)
$nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
$set = [ordered]@{
  LicenseUrl = "LicenseUrl: https://github.com/$($config.repository)/blob/main/LICENSE"
  Description = "Description: '$($config.description.Replace("'", "''"))'"
  Documentations = "Documentations:$nl- DocumentLabel: Documentation$nl  DocumentUrl: https://$owner.github.io/$name/"
}
foreach ($key in $set.Keys) {
  # the key's line and any indented or list lines under it
  $pattern = "(?m)^${key}:[^\r\n]*(\r?\n[ -][^\r\n]*)*"
  $value = $set[$key].Replace('$', '$$')
  if ($text -match $pattern) { $text = $text -replace $pattern, $value }
  else { $text = $text -replace '(?m)^(?=ManifestType:)', "$value$nl" }
}
[IO.File]::WriteAllText($locale, $text)
Get-Content $locale

# Syncing the fork with upstream can time out, so the submit is tried again, each time only if no PR was opened.
for ($attempt = 1; $attempt -le 3; $attempt++) {
  ./wingetcreate.exe submit $dir --prtitle $title --token $env:WINGET_TOKEN
  if ($LASTEXITCODE -eq 0) { exit 0 }
  Start-Sleep -Seconds 60
  $existing = Get-OpenOrMerged
  if ($existing) {
    "WinGet has #$existing for $Version."
    exit 0
  }
}
throw 'wingetcreate could not submit the manifest.'
