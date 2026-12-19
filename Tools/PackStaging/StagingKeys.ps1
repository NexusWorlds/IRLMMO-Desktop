#Requires -Version 7.0
# Dot-source on the build PC. These keys are exclusively for the isolated pilot.
$KeyHome = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\.irlmmo-staging-keys'))
function Get-StagingSigner {
    param([Parameter(Mandatory)][ValidateSet('AndroidContent','WindowsRelease')][string]$Role,[switch]$Initialize)
    Get-ClientSigningKey -Role $Role -KeyHome $KeyHome -Initialize:$Initialize
}

# Use a different, explicitly selected directory for a release key.
function Get-ClientSigningKey {
    param([Parameter(Mandatory)][string]$KeyHome,[Parameter(Mandatory)][ValidateSet('AndroidContent','WindowsRelease')][string]$Role,[switch]$Initialize)
    $private = Join-Path $KeyHome "$Role.dpapi"
    $public = Join-Path $KeyHome "$Role.public.pem"
    $scope = [Security.Cryptography.DataProtectionScope]::CurrentUser
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    $raw = $null
    try {
        if ($Initialize -and !(Test-Path -LiteralPath $private) -and !(Test-Path -LiteralPath $public)) {
            $null = [IO.Directory]::CreateDirectory($KeyHome)
            $raw = $rsa.ExportPkcs8PrivateKey()
            $protected = [Security.Cryptography.ProtectedData]::Protect($raw,$null,$scope)
            $stream = [IO.File]::Open($private,'CreateNew','Write','None')
            try { $stream.Write($protected,0,$protected.Length) } finally { $stream.Dispose() }
            [IO.File]::WriteAllText($public,$rsa.ExportSubjectPublicKeyInfoPem())
        } else {
            if (!(Test-Path -LiteralPath $private) -or !(Test-Path -LiteralPath $public)) {
                throw "Missing $Role key file. Do not overwrite an existing key pair."
            }
            $raw = [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($private),$null,$scope)
            $read=0
            $rsa.ImportPkcs8PrivateKey($raw,[ref]$read)
            if ($read -ne $raw.Length -or $rsa.KeySize -ne 3072 -or
                $rsa.ExportSubjectPublicKeyInfoPem() -cne [IO.File]::ReadAllText($public).Trim()) {
                throw "Unexpected $Role verification key."
            }
        }
        return $rsa
    } catch { $rsa.Dispose(); throw }
    finally { if ($null -ne $raw) { [Array]::Clear($raw,0,$raw.Length) } }
}
