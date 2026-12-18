[CmdletBinding()]
param(
    [string] $SigningThumbprint,
    [string] $SignTool = 'signtool.exe',
    [switch] $LiveTest
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$build = Join-Path $project 'Build'
$workspace = Split-Path -Parent $project
$dist = Join-Path $workspace 'dist'
function Invoke-IntelCheckProgram {
    param([string] $Program, [string[]] $Arguments = @())
    & $Program @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Program failed with code $LASTEXITCODE." }
}
function Set-IntelCheckSignature {
    param([string] $File)
    Invoke-IntelCheckProgram $SignTool @('sign','/sha1',$SigningThumbprint,'/fd','SHA256','/tr','http://timestamp.digicert.com','/td','SHA256',$File)
    Invoke-IntelCheckProgram $SignTool @('verify','/pa','/v',$File)
    $signature = Get-AuthenticodeSignature -FilePath $File
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $SigningThumbprint -or !$signature.TimeStamperCertificate) {
        throw "Signature verification failed for $File."
    }
}
if ($SigningThumbprint) {
    if ($SigningThumbprint -notmatch '^[a-fA-F0-9]{40}$') { throw 'Specify a full code signing certificate thumbprint.' }
    $certificate = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.Thumbprint -eq $SigningThumbprint }
    if (!$certificate -or !$certificate.HasPrivateKey -or $certificate.NotAfter -le (Get-Date)) { throw 'No usable code signing certificate for this thumbprint.' }
    $null = Get-Command $SignTool -CommandType Application
}
Invoke-IntelCheckProgram (Join-Path $PSScriptRoot 'Build.cmd')
Push-Location $build
try {
    if ($SigningThumbprint) {
        foreach ($binary in @('IntelCheck.exe','IntelCheck.Tray.exe')) { Set-IntelCheckSignature (Join-Path $build $binary) }
        # The standalone installer must embed the already-signed binaries.
        Invoke-IntelCheckProgram (Join-Path $PSScriptRoot 'BuildSetup.cmd')
        Set-IntelCheckSignature (Join-Path $build 'IntelCheck-Setup.exe')
    } else {
        Write-Warning 'Unsigned preview. Supply -SigningThumbprint for a signed distribution.'
    }
    Invoke-IntelCheckProgram (Join-Path $build 'VerifySetup.exe')
    Invoke-IntelCheckProgram (Join-Path $build 'VerifyConnected.exe')
    if ($LiveTest) { Invoke-IntelCheckProgram (Join-Path $build 'VerifyConnected.exe') @('--live') }
    $version = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $build 'IntelCheck.exe')).Version.ToString(3)
    $label = 'IntelCheck-Windows-' + $version
    if (!$SigningThumbprint) { $label += '-unsigned' }
    $folder = Join-Path $dist $label
    $null = New-Item -ItemType Directory -Path $folder -Force
    $packageFiles = @('IntelCheck-Setup.exe','IntelCheck.exe','IntelCheck.Tray.exe','IntelCheck.ico','README.txt','Privacy.txt')
    foreach ($file in $packageFiles) {
        $origin = $build
        if ($file -eq 'README.txt') { $origin = $project }
        if ($file -eq 'Privacy.txt') { $origin = $PSScriptRoot }
        Copy-Item -LiteralPath (Join-Path $origin $file) -Destination (Join-Path $folder $file) -Force
    }
    & (Join-Path $PSScriptRoot 'PrivacyPage.ps1') -Destination (Join-Path $folder 'Privacy.html')
    $packageFiles += 'Privacy.html'
    $manifest = foreach ($file in $packageFiles) {
        $hash = (Get-FileHash -LiteralPath (Join-Path $folder $file) -Algorithm SHA256).Hash
        "$hash  $file"
    }
    $manifest | Set-Content -LiteralPath (Join-Path $folder 'SHA256SUMS.txt') -Encoding Ascii
    $packageFiles += 'SHA256SUMS.txt'
    $archive = Join-Path $dist ($label + '.zip')
    $paths = $packageFiles | ForEach-Object { Join-Path $folder $_ }
    Compress-Archive -LiteralPath $paths -DestinationPath $archive -CompressionLevel Optimal -Force
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        if ($zip.Entries.Count -ne $packageFiles.Count) { throw 'Unexpected files in package.' }
        foreach ($file in $packageFiles) {
            $entry = $zip.GetEntry($file)
            if (!$entry) { throw "Missing $file" }
            $stream = $entry.Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($actual -ne (Get-FileHash -LiteralPath (Join-Path $folder $file)).Hash) { throw "Content mismatch for $file" }
        }
    } finally { $zip.Dispose() }
    $archiveHash = (Get-FileHash -LiteralPath $archive).Hash
    "$archiveHash  $label.zip" | Set-Content -LiteralPath ($archive + '.sha256') -Encoding Ascii
    Write-Output "Verified $archive"
    Write-Output "SHA256 $archiveHash"
} finally { Pop-Location }
