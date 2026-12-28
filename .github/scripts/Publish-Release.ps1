# SPDX-License-Identifier: GPL-3.0-only
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:GITHUB_EVENT_NAME -ne 'workflow_dispatch' -or
    $env:GITHUB_REF -ne 'refs/heads/main') { throw 'Run manually from main on GitHub Actions.' }
$repo = $env:GITHUB_REPOSITORY
$target = $env:RELEASE_VERSION
$sha = $env:PINNED_COMMIT
$tag = "v$target"
$catalog = @(Get-Content -LiteralPath "$PSScriptRoot/../releases.json" -Raw | ConvertFrom-Json)
$match = @($catalog | Where-Object { $_.version -ceq $target -and $_.commit -ceq $sha })
if ($match.Count -ne 1 -or $sha -cnotmatch '^[0-9a-f]{40}$' -or $target -cnotmatch '^\d+\.\d+\.\d+$') {
    throw 'This revision is not in the release catalog.'
}
$info = $match[0]
$latest = if ($target -ceq $catalog[-1].version) { 'true' } else { 'false' }
$dist = (Resolve-Path -LiteralPath './source/dist').Path
$assets = @('Desktop-Island-win-x64.exe','Install.zh-CN.txt','SHA256SUMS.txt') |
    ForEach-Object { Join-Path $dist $_ }
$installerHash = (Get-FileHash -LiteralPath $assets[0]).Hash.ToLowerInvariant()
$certHash = (Get-FileHash -LiteralPath './source/packaging/release/Island.cer').Hash
$notes = Get-Content -LiteralPath "$PSScriptRoot/../release-notes.md" -Raw
$notes = $notes.Replace('https://github.com/KAMIK758/Desktop-Island',"https://github.com/$repo").Replace('@TAG@',$tag).Replace('@COMMIT@',$sha)
$notes = $notes.Replace('@FIRST@',$info.first).Replace('@SECOND@',$info.second)
$notes = $notes.Replace('@SETUP@',$installerHash).Replace('@CERT@',$certHash)
$notes = $notes.Replace('@RUN@',"https://github.com/$repo/actions/runs/$env:GITHUB_RUN_ID")
$notesPath = Join-Path $env:RUNNER_TEMP 'desktop-island-notes.md'
[IO.File]::WriteAllText($notesPath,$notes,[Text.UTF8Encoding]::new($false))
function Confirm-ReleaseTag {
    $actual = gh api "repos/$repo/git/ref/tags/$tag" --jq '.object.sha'
    if ($LASTEXITCODE -or $actual -cne $sha) { throw 'The tag is missing or points to a different revision.' }
}
function Read-ReleaseMetadata {
    $raw = gh api "repos/$repo/releases?per_page=100"
    if ($LASTEXITCODE) { throw 'Reading release metadata failed.' }
    $raw | ConvertFrom-Json | Where-Object { $_.tag_name -ceq $tag }
}
Confirm-ReleaseTag
if (Read-ReleaseMetadata) { throw "Release or draft for $tag already exists. No changes made." }
$title = "灵动岛 $target · $($info.title)"
gh release create $tag @assets --repo $repo --draft --verify-tag --target $sha --title $title --notes-file $notesPath
if ($LASTEXITCODE) { throw 'Draft upload failed.' }
$draft = Read-ReleaseMetadata
if (!$draft -or !$draft.draft -or $draft.assets.Count -ne $assets.Count) { throw 'Incomplete draft.' }
foreach ($file in $assets) {
    $name = [IO.Path]::GetFileName($file)
    $uploaded = @($draft.assets | Where-Object { $_.name -ceq $name -and $_.state -eq 'uploaded' })
    $hash = (Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant()
    if ($uploaded.Count -ne 1 -or $uploaded[0].digest -cne "sha256:$hash" -or
        $uploaded[0].size -ne (Get-Item -LiteralPath $file).Length) { throw "Asset verification failed for $name" }
}
Confirm-ReleaseTag
gh api --method PATCH "repos/$repo/releases/$($draft.id)" -F draft=false -f "make_latest=$latest" --jq '.html_url'
if ($LASTEXITCODE) { throw 'Publishing failed.' }
$result = gh api "repos/$repo/releases/tags/$tag" --jq '.id'
if ($LASTEXITCODE -or $result -ne "$($draft.id)") { throw 'Published release check failed.' }
"Published [$tag](https://github.com/$repo/releases/tag/$tag) after checking all three asset digests." >> $env:GITHUB_STEP_SUMMARY