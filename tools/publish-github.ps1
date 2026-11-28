# Publishes a GitHub release with the installers from dist\, tagged at the current commit.
# The repo's files themselves are published with git (commit + push) before running this.
# Re-running for an existing version replaces its installers.
# Usage: powershell -ExecutionPolicy Bypass -File tools\publish-github.ps1 -Version 1.2.0
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Gh,
    [string]$Repo = 'paschtuta/piqsel'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
# Windows PowerShell doesn't set $PSScriptRoot yet while evaluating defaults of advanced scripts.
if (-not $Gh) { $Gh = Join-Path $PSScriptRoot '..\..\.tools\gh\bin\gh.exe' }
if (-not (Test-Path $Gh)) { $Gh = 'gh' }
$assets = 'Piqsel_Setup_x64.exe', 'Piqsel_mac_AppleSilicon.zip', 'Piqsel_mac_Intel.zip' | ForEach-Object { Join-Path $root "dist\$_" }
foreach ($a in $assets) { if (-not (Test-Path $a)) { throw "Missing $a - build it first" } }
$notes = Join-Path $root 'docs\RELEASE_NOTES.md'

# Runs a gh lookup that is allowed to fail ("not found" is an answer, not an error). Windows
# PowerShell otherwise turns the native stderr into a terminating error under 'Stop'.
function Try-Gh {
    $ErrorActionPreference = 'Continue'
    $out = & $Gh @args 2>$null
    if ($LASTEXITCODE -eq 0) { $out } else { $null }
}

$tag = "v$Version"
if (Try-Gh release view $tag --repo $Repo --json tagName) {
    Write-Host "> Replacing installers on existing release $tag..."
    & $Gh release upload $tag @assets --repo $Repo --clobber
}
else {
    Write-Host "> Creating release $tag with installers..."
    & $Gh release create $tag @assets --repo $Repo --title "Piqsel $Version" --notes-file $notes --target main --latest
}
if ($LASTEXITCODE -ne 0) { throw 'release failed' }
Write-Host "> Done: https://github.com/$Repo/releases/tag/$tag"
