# SPDX-License-Identifier: GPL-3.0-only
# Build each tag's own tests against its own source. Only the disposable
# JSONL fixture writer in a separate copy gets a deterministic file clock.
param([Parameter(Mandatory)][string]$Source)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Source).Path
$copy = Join-Path $root ('test-clock-' + [guid]::NewGuid().ToString('N'))
$null = [IO.Directory]::CreateDirectory($copy)
Get-ChildItem -LiteralPath (Join-Path $root 'codextest') -File |
    Where-Object { $_.Extension -in '.cs','.csproj' } |
    Copy-Item -Destination $copy
$fixture = Join-Path $copy 'Synthetic.cs'
$code = Get-Content -LiteralPath $fixture -Raw
if (!$code.Contains('File.WriteAllText(file,')) { throw 'Review the archive test adapter for this version.' }
$timed = $code.Replace('File.WriteAllText(file,','FixtureClock.WriteAllText(file,').Replace('File.AppendAllText(file,','FixtureClock.AppendAllText(file,')
[IO.File]::WriteAllText($fixture,$timed,[Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath "$PSScriptRoot/../../codextest/FixtureClock.cs" -Destination $copy
dotnet run --project (Join-Path $copy 'CodexTest.csproj') -c Release
if ($LASTEXITCODE) { throw 'Codex synthetic tests failed.' }