[CmdletBinding(DefaultParameterSetName='Sign')]
param(
    [Parameter(Mandatory, ParameterSetName='Init')][switch]$Initialize,
    [Parameter(Mandatory, ParameterSetName='Sign')][string]$Installer
)
$ErrorActionPreference = 'Stop'
$name = 'IntelCheck.UpdateSigning.v1'
$pin = Join-Path $PSScriptRoot 'UpdateKey.xml'
if ($Initialize) {
    if (Test-Path -LiteralPath $pin) { throw 'A public key is already pinned. Do not replace a released key.' }
    $options = [System.Security.Cryptography.CngKeyCreationParameters]::new()
    $options.ExportPolicy = [System.Security.Cryptography.CngExportPolicies]::None
    $options.Parameters.Add([System.Security.Cryptography.CngProperty]::new('Length',[BitConverter]::GetBytes(3072),0))
    $key = [System.Security.Cryptography.CngKey]::Create([System.Security.Cryptography.CngAlgorithm]::Rsa,$name,$options)
} else {
    $key = [System.Security.Cryptography.CngKey]::Open($name)
}
$rsa = [System.Security.Cryptography.RSACng]::new($key)
try {
    $p = $rsa.ExportParameters($false)
    $public = '<RSAKeyValue><Modulus>' + [Convert]::ToBase64String($p.Modulus) + '</Modulus><Exponent>' + [Convert]::ToBase64String($p.Exponent) + '</Exponent></RSAKeyValue>'
    if ($Initialize) {
        Set-Content -LiteralPath $pin -Value $public -Encoding ascii
        return
    }
    if ((Get-Content -Raw -LiteralPath $pin).Trim() -cne $public) { throw 'Wrong update signing key.' }
    $path = (Get-Item -LiteralPath $Installer).FullName
    if ([IO.Path]::GetFileName($path) -cne 'IntelCheck-Setup.exe') { throw 'Expected IntelCheck-Setup.exe' }
    $version = [Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString(3)
    $digest = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $message = [Text.Encoding]::ASCII.GetBytes("IntelCheck-Setup.exe`nv$version`n$digest")
    $signature = $rsa.SignData($message,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    "<!-- intelcheck-signature: " + [Convert]::ToBase64String($signature) + " -->"
} finally {
    $rsa.Dispose()
    $key.Dispose()
}
