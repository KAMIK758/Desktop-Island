#Requires -Version 7.2
using namespace System.Security.Cryptography
using namespace System.Security.Cryptography.X509Certificates
[CmdletBinding()]
param(
    [string]$Publish = (Join-Path $PSScriptRoot '..\..\publish'),
    [string]$Stage = (Join-Path $PSScriptRoot '..\..\packaging'),
    [string]$Output = (Join-Path $PSScriptRoot '..\..\dist')
)
$ErrorActionPreference = 'Stop'
$Publish = (Resolve-Path -LiteralPath $Publish).Path
if (!(Test-Path -LiteralPath "$Publish\Island.exe" -PathType Leaf)) { throw 'Publish Island.exe first.' }
$Stage = [IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Stage)).FullName
$Output = [IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)).FullName
$sdk = "$Stage\sdk\bin\10.0.26100.0\x64"
if (!(Test-Path -LiteralPath "$sdk\makeappx.exe")) {
    $package = 'microsoft.windows.sdk.buildtools.10.0.26100.9457.nupkg'
    $path = "$Stage\$package"
    if (!(Test-Path -LiteralPath $path)) {
        Invoke-WebRequest -Uri "https://api.nuget.org/v3-flatcontainer/microsoft.windows.sdk.buildtools/10.0.26100.9457/$package" -OutFile $path -TimeoutSec 180 -MaximumRetryCount 3
    }
    if ((Get-FileHash -LiteralPath $path).Hash -ne '4C2E0D85F3490E7F7C065C35B4C47FE913B1BC9627E9711AE349B2CDC7EDC791') { throw 'Unexpected Windows SDK BuildTools hash' }
    [IO.Compression.ZipFile]::ExtractToDirectory($path, "$Stage\sdk")
}
foreach ($tool in @('makeappx.exe','signtool.exe')) {
    $test = Get-AuthenticodeSignature -LiteralPath "$sdk\$tool"
    if ($test.Status -ne 'Valid' -or $test.SignerCertificate.Subject -notlike 'CN=Microsoft Corporation,*') { throw "Invalid Windows SDK signature on $tool" }
}
$release = [IO.Directory]::CreateDirectory("$Stage\release").FullName
$msix = "$release\Island.msix"
$public = "$release\Island.cer"
$setup = "$release\Installer.exe"
$external = "$Output\Desktop-Island-win-x64.exe"
$map = "$release\files.txt"
$files = [ordered]@{}
Get-ChildItem -LiteralPath $Publish -File -Recurse | Sort-Object FullName | ForEach-Object {
    if ($_.Extension -in '.pfx','.p12','.key','.cer','.pem','.db','.sqlite','.jsonl','.log' -or $_.Name -eq 'preferences.json') { throw 'Cannot include private signing data.' }
    if ($_.Extension -ne '.pdb') { $files[[IO.Path]::GetRelativePath($Publish,$_.FullName)] = $_.FullName }
}
$files['AppxManifest.xml'] = "$PSScriptRoot\AppxManifest.xml"
Get-ChildItem -LiteralPath "$PSScriptRoot\Assets" -Filter '*.png' | ForEach-Object { $files["Assets\$($_.Name)"] = $_.FullName }
$rows = @('[Files]') + @($files.Keys | ForEach-Object { '"{0}" "{1}"' -f $files[$_],$_ })
Set-Content -Value $rows -Encoding utf8BOM -LiteralPath $map
& "$sdk\makeappx.exe" pack /o /f $map /p $msix *> "$release\makeappx.log"
if ($LASTEXITCODE) { Get-Content -LiteralPath "$release\makeappx.log" -Tail 15; throw 'MakeAppx failed.' }

# A fresh key for every build, not imported into the current user's persistent store.
$rsa = [RSA]::Create(3072)
$request = [CertificateRequest]::new("CN=Desktop Island Local", $rsa, [HashAlgorithmName]::SHA256, [RSASignaturePadding]::Pkcs1)
$enhanced = [OidCollection]::new()
$null = $enhanced.Add([Oid]::new('1.3.6.1.5.5.7.3.3'))
$request.CertificateExtensions.Add([X509EnhancedKeyUsageExtension]::new($enhanced,$true))
$request.CertificateExtensions.Add([X509BasicConstraintsExtension]::new($false,$false,0,$true))
$request.CertificateExtensions.Add([X509KeyUsageExtension]::new([X509KeyUsageFlags]::DigitalSignature,$true))
$request.CertificateExtensions.Add([X509SubjectKeyIdentifierExtension]::new($request.PublicKey,$false))
$issued = [DateTimeOffset]::UtcNow
$cert = $request.CreateSelfSigned($issued.AddDays(-2), $issued.AddYears(3))
$password = [Convert]::ToHexString([RandomNumberGenerator]::GetBytes(32))
$temp = "$Stage\$([guid]::NewGuid().ToString('N')).pfx"
try {
    [IO.File]::WriteAllBytes($public,$cert.Export([X509ContentType]::Cert))
    [IO.File]::WriteAllBytes($temp,$cert.Export([X509ContentType]::Pfx,$password))
    & "$sdk\signtool.exe" sign /fd SHA256 /f $temp /p $password $msix
    if ($LASTEXITCODE) { throw 'MSIX signing failed.' }
    $digest = (Get-FileHash -LiteralPath $msix).Hash
    $certHash = (Get-FileHash -LiteralPath $public).Hash
    $thumbprint = $cert.Thumbprint
    $expiry = $cert.NotAfter.ToString('yyyy-MM-dd')
    $pin = 'internal static class Pinned { internal const string Package = "'+$digest+'"; internal const string Certificate = "'+$certHash+'"; }'
    Set-Content -LiteralPath "$release\Pinned.cs" -Value $pin -Encoding ascii
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$setup" "/win32icon:$PSScriptRoot\Island.ico" "/win32manifest:$PSScriptRoot\Installer.manifest" "/resource:$PSScriptRoot\Assets\Logo150.png,Logo150.png" "/resource:$msix,Island.msix" "/resource:$public,Island.cer" /reference:System.Security.dll /reference:System.IO.Compression.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "$PSScriptRoot\Installer.cs" "$release\Pinned.cs"
    if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
    & "$sdk\signtool.exe" sign /fd SHA256 /f $temp /p $password $setup
    if ($LASTEXITCODE) { throw 'Installer signing failed.' }
    $sig = Get-AuthenticodeSignature -LiteralPath $setup
    if (!$sig.SignerCertificate -or $sig.SignerCertificate.GetCertHashString([HashAlgorithmName]::SHA256) -ne $certHash) { throw 'Installer signer does not match the generated certificate.' }
} finally {
    if (Test-Path -LiteralPath $temp) { [IO.File]::Delete($temp) }
    $cert.Dispose()
    $rsa.Dispose()
    $password = $null
}
# Confirm that the payload matches the publish directory and that the manifest was included.
$archive = [IO.Compression.ZipFile]::OpenRead($msix)
try {
    foreach ($rel in $files.Keys) {
        $entry = $archive.GetEntry($rel.Replace('\','/'))
        if (!$entry) { throw "Missing $rel" }
        $inputStream = $entry.Open()
        try { $stored = [Convert]::ToHexString([SHA256]::HashData($inputStream)) }
        finally { $inputStream.Dispose() }
        if ($stored -ne (Get-FileHash -LiteralPath $files[$rel]).Hash) { throw "File mismatch for $rel." }
    }
} finally { $archive.Dispose() }
# No UAC or side effects. --verify-only exits before creating UI, opening the trust store, or installing the app.
$probe = Start-Process -FilePath $setup -ArgumentList '--verify-only' -Wait -PassThru -WindowStyle Hidden
if ($probe.ExitCode -ne 0) { throw "Embedded package verification failed, exit code $($probe.ExitCode)." }
$exeHash = (Get-FileHash -LiteralPath $setup).Hash
Copy-Item -LiteralPath $setup -Destination $external -Force
$note = Get-Content -LiteralPath "$PSScriptRoot\Installation.txt" -Encoding utf8 -Raw
$note = $note.Replace('{CERT}',$certHash).Replace('{FILE}',$exeHash).Replace('{THUMBPRINT}',$thumbprint).Replace('{EXPIRES}',$expiry)
Set-Content -Value $note -LiteralPath "$Output\Install.zh-CN.txt" -Encoding utf8BOM
[pscustomobject]@{PackageFiles=$files.Count; Setup=$external; Bytes=(Get-Item -LiteralPath $external).Length; SHA256=$exeHash; CertSHA256=$certHash; SelfTest='PASS'}
