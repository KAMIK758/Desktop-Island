# SPDX-License-Identifier: GPL-3.0-only
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Version -cnotmatch '^\d+\.\d+\.\d+$') { throw 'Invalid requested version.' }
$root = (Resolve-Path -LiteralPath $Source).Path
$dist = Join-Path $root 'dist'
$exe = Join-Path $dist 'Desktop-Island-win-x64.exe'
$readme = Join-Path $dist 'Install.zh-CN.txt'
$cer = Join-Path $root 'packaging/release/Island.cer'
$package = Join-Path $root 'packaging/release/Island.msix'
$project = [xml](Get-Content -LiteralPath "$root/src/Island/Island.csproj" -Raw)
$manifest = [xml](Get-Content -LiteralPath "$root/src/Packaging/AppxManifest.xml" -Raw)
if ($project.Project.PropertyGroup.Version -ne $Version -or
    $manifest.Package.Identity.Version -ne "$Version.0" -or
    [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).FileVersion -ne "$Version.0") {
    throw 'Release version mismatch.'
}
if (Get-ChildItem -LiteralPath "$root/packaging" -Recurse -File -Filter '*.pfx') {
    throw 'A temporary signing file remains.'
}
$expected = @('Desktop-Island-win-x64.exe','Install.zh-CN.txt')
foreach ($file in Get-ChildItem -LiteralPath $dist -Force) {
    if ($file.Name -cnotin ($expected + 'SHA256SUMS.txt') -or $file.PSIsContainer -or $file.LinkType) {
        throw 'Unexpected output in dist.'
    }
}
$certHash = (Get-FileHash -LiteralPath $cer -Algorithm SHA256).Hash
$signature = Get-AuthenticodeSignature -LiteralPath $exe
if (!$signature.SignerCertificate -or
    $signature.SignerCertificate.GetCertHashString([Security.Cryptography.HashAlgorithmName]::SHA256) -ne $certHash -or
    $signature.SignerCertificate.Subject -ne $manifest.Package.Identity.Publisher) {
    throw 'Unexpected signer.'
}
$instructions = Get-Content -LiteralPath $readme -Raw
if (!$instructions.Contains($certHash) -or !$instructions.Contains((Get-FileHash -LiteralPath $exe).Hash) -or
    $instructions -match '\{(FILE|CERT|EXPIRES|THUMBPRINT)\}|[A-Za-z]:\\|\\\\[^\\\s]+\\') {
    throw 'Installation notes do not match the release.'
}
$zip = [IO.Compression.ZipFile]::OpenRead($package)
try {
    $contents = @($zip.Entries.FullName)
    foreach ($required in 'AppxManifest.xml','AppxSignature.p7x','Island.exe','Island.dll','Licenses/GPL-3.0.txt','Licenses/ThirdParty.md') {
        if ($required -cnotin $contents) { throw "Required MSIX entry missing: $required" }
    }
    if ($contents -match '(?i)(?:\.(?:pfx|p12|pem|key|cer|log|jsonl|pdb|sqlite|dmp|db|zip)|preferences\.json|support\.png)$') {
        throw 'Unexpected MSIX entry.'
    }
    $xmlReader = [IO.StreamReader]::new($zip.GetEntry('AppxManifest.xml').Open())
    try { $embedded = [xml]$xmlReader.ReadToEnd() } finally { $xmlReader.Dispose() }
    if ($embedded.Package.Identity.Version -ne "$Version.0" -or
        $embedded.Package.Identity.Name -ne $manifest.Package.Identity.Name) { throw 'Wrong package identity.' }
} finally { $zip.Dispose() }
$hashes = foreach ($name in $expected) {
    $sha = (Get-FileHash -LiteralPath (Join-Path $dist $name) -Algorithm SHA256).Hash.ToLowerInvariant()
    "$sha  $name"
}
[IO.File]::WriteAllText((Join-Path $dist 'SHA256SUMS.txt'), ($hashes -join [char]10) + [char]10, [Text.UTF8Encoding]::new($false))
Write-Host "PASS v$Version. Installer, signed MSIX, certificate, license notices, checksums."