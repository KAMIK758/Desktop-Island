#Requires -Version 7.2
# SPDX-License-Identifier: GPL-3.0-only
[CmdletBinding()]
param([switch]$PublishOnly)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    # Never package files left in a previously used working directory.
    $work = Join-Path $PSScriptRoot ('packaging\run-' + [guid]::NewGuid().ToString('N'))
    $publish = Join-Path $work 'app'
    $null = [IO.Directory]::CreateDirectory($publish)
    dotnet publish ./src/Island -r win-x64 --self-contained true -c Release -o $publish -p:UseSharedCompilation=false -p:ContinuousIntegrationBuild=true -p:DebugType=None -p:DebugSymbols=false -p:IncludeSourceRevisionInInformationalVersion=false
    if ($LASTEXITCODE) { throw 'dotnet publish failed.' }
    $deps = Get-Content -LiteralPath "$publish\Island.deps.json" -Raw | ConvertFrom-Json -AsHashtable
    $libs = @($deps.libraries.Keys)
    $nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else {
        $info = dotnet nuget locals global-packages --list --force-english-output
        if ($LASTEXITCODE) { throw 'Cannot locate restored runtime packs.' }
        ($info | Where-Object {$_ -match '^global-packages:'}) -replace '^global-packages:\s*',''
    }
    $legal = [IO.Directory]::CreateDirectory("$publish\Licenses").FullName
    Copy-Item -LiteralPath "$PSScriptRoot\LICENSE" -Destination "$legal\GPL-3.0.txt"
    Copy-Item -LiteralPath "$PSScriptRoot\THIRD_PARTY.md" -Destination "$legal\ThirdParty.md"
    foreach ($id in 'Microsoft.NETCore.App.Runtime.win-x64','Microsoft.WindowsDesktop.App.Runtime.win-x64') {
        $key = @($libs | Where-Object { $_ -like "runtimepack.$id/*" })
        if ($key.Count -ne 1) { throw "Missing runtime pack entry for $id" }
        $version = $key[0].Split('/')[1]
        $dir = Join-Path $nuget $id.ToLowerInvariant() $version
        $notices = @(Get-ChildItem -LiteralPath $dir -File | Where-Object { $_.Name -in 'LICENSE','LICENSE.TXT','THIRD-PARTY-NOTICES.TXT' })
        if (!$notices.Count) { throw "Missing license for $id" }
        foreach ($item in $notices) {
            Copy-Item -LiteralPath $item.FullName -Destination (Join-Path $legal "$id-$version-$($item.Name)")
        }
    }
    if ($PublishOnly) { Write-Host "Published app folder: $publish"; return }
    & ./src/Packaging/Build-Setup.ps1 -Publish $publish -Output ./dist -Stage ./packaging
} finally {
    Pop-Location
}
