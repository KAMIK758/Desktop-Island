# SPDX-License-Identifier: GPL-3.0-only
$ErrorActionPreference = 'Stop'
$catalog = @(Get-Content -LiteralPath "$PSScriptRoot/../releases.json" -Raw | ConvertFrom-Json)
$requested = $env:REQUESTED.Trim()
if ($requested -cne 'all' -and $requested -cnotin $catalog.version) { throw 'Use a listed version like 1.6.3 or all.' }
if (@($catalog.version | Sort-Object -Unique).Count -ne $catalog.Count) { throw 'Non-unique versions in release catalog.' }
$releases = gh api "repos/$env:GITHUB_REPOSITORY/releases?per_page=100"
if ($LASTEXITCODE) { throw 'Cannot read the existing releases.' }
$published = @($releases | ConvertFrom-Json | Where-Object { !$_.draft } | ForEach-Object tag_name)
$entries = @(foreach ($item in $catalog) {
    if ($item.version -cnotmatch '^\d+\.\d+\.\d+$' -or $item.commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Invalid version or revision.' }
    if ($requested -cne 'all' -and $item.version -cne $requested) { continue }
    if ("v$($item.version)" -cin $published) { continue }
    [ordered]@{version=$item.version; commit=$item.commit}
})
$matrix = @{include=$entries} | ConvertTo-Json -Depth 4 -Compress
"count=$($entries.Count)" >> $env:GITHUB_OUTPUT
"matrix=$matrix" >> $env:GITHUB_OUTPUT
Write-Host "Selected $($entries.Count) unpublished version(s)."
