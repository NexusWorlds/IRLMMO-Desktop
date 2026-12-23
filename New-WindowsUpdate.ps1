#Requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SigningDirectory = (Join-Path $env:USERPROFILE '.irlmmo-windows-signing'),
    [string]$SignedMinimum = '0.0.86',
    [string]$OutputRoot = (Join-Path $PSScriptRoot 'artifacts'),
    [switch]$InitializeKey,
    [switch]$SkipSync
)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/Tools/PackStaging/StagingKeys.ps1"
# Bind this release line to its reviewed public fingerprint. Do not create
# another key if this machine is missing the original signing material.
$pinRecord=Join-Path $PSScriptRoot 'ReleaseTool/WindowsRelease.sha256'
$trusted=(Get-Content -LiteralPath $pinRecord -Raw).Trim()
if($trusted -cnotmatch '^[0-9A-F]{64}$'){throw 'Invalid release fingerprint.'}
if (!$PSBoundParameters.ContainsKey('SigningDirectory') -and !(Test-Path -LiteralPath $SigningDirectory)) {
    $SigningDirectory=Join-Path (Split-Path -Parent $PSScriptRoot) '.irlmmo-windows-signing'
}
$SigningDirectory=[IO.Path]::TrimEndingDirectorySeparator($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($SigningDirectory))
if ($SigningDirectory -eq $KeyHome -or $SigningDirectory.StartsWith($PSScriptRoot+'\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep release signing keys outside the source tree and separate from Aurora pilot keys.'
}
$project=Join-Path $PSScriptRoot 'Client/IRLMMO.Desktop.csproj'
$version=([xml](Get-Content $project -Raw)).Project.PropertyGroup.Version
$OutputRoot=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputRoot)
$root=Join-Path $OutputRoot "Windows-$version"
if (Test-Path $root) {throw "Already staged $version. Use a new version for changed releases."}
$pin=Join-Path $SigningDirectory 'WindowsRelease.public.pem'
if ($InitializeKey) {throw 'Windows release signing is already initialized. Use the original key pair.'}
if (!(Test-Path -LiteralPath $pin -PathType Leaf) -or !(Test-Path -LiteralPath (Join-Path $SigningDirectory 'WindowsRelease.dpapi') -PathType Leaf)) {
    throw 'Missing Windows release key. Restore the existing pair or select it with -SigningDirectory.'
}
if ((Get-FileHash -LiteralPath $pin -Algorithm SHA256).Hash -cne $trusted) {throw 'Wrong public key. Check the Windows release fingerprint.'}
$check=Get-ClientSigningKey -Role WindowsRelease -KeyHome $SigningDirectory
$check.Dispose()
if (!$SkipSync) { & "$PSScriptRoot/Sync-Content.ps1" }
$work=Join-Path $OutputRoot ('stage-'+[Guid]::NewGuid().ToString('N').Substring(0,12))
$target=Join-Path $work 'Client'
$stage=Join-Path $work 'Feed'
$tool=Join-Path $PSScriptRoot 'ReleaseTool/ReleaseTool.csproj'
dotnet build (Join-Path $PSScriptRoot 'ReleaseNames/ReleaseNames.csproj') -c Release --nologo
if ($LASTEXITCODE) { throw 'Release name tool build failed.' }
dotnet publish $project --no-restore -c Release -o $target "-p:DesktopReleaseKey=$pin" "-p:CopyOutputSymbolsToPublishDirectory=false" "-p:OutputPath=$work-build\" "-p:IntermediateOutputPath=$work-obj\" --nologo
if ($LASTEXITCODE) {throw 'Publish failed.'}
& "$PSScriptRoot/Test-CombatPack.ps1" -OutputDirectory $target
$methodMap=Join-Path "$work-obj" 'release-names/private-methods.tsv'
& "$PSScriptRoot/Test-ReleaseNames.ps1" -ClientDirectory $target -Map $methodMap
# Keep a private, versioned copy for resolving player crash logs. Never put it in $work.
$privateMaps=Join-Path $PSScriptRoot 'artifacts/private-maps'
[IO.Directory]::CreateDirectory($privateMaps) | Out-Null
$mapPath=Join-Path $privateMaps "Windows-$version.tsv"
if ((Test-Path -LiteralPath $mapPath) -and ((Get-FileHash $mapPath).Hash -ne (Get-FileHash $methodMap).Hash)) {
    throw "Different private method map already exists for $version. Choose a new release version."
}
Copy-Item -LiteralPath $methodMap -Destination $mapPath -Force
$probe=Start-Process -FilePath (Join-Path $target 'IRLMMO.Desktop.exe') -ArgumentList '--update-boot-probe','--verify-bundle' -WorkingDirectory $target -WindowStyle Hidden -PassThru
if (!$probe.WaitForExit(45000)) { $probe.Kill(); throw 'The offline startup check timed out.' }
if ($probe.ExitCode) {throw 'Offline login and pack check failed.'}
dotnet build $tool --no-restore -c Release --nologo
if ($LASTEXITCODE) {throw 'Build ReleaseTool first.'}
$signer=Get-ClientSigningKey -Role WindowsRelease -KeyHome $SigningDirectory
try {
    if ((Get-FileHash -LiteralPath $pin -Algorithm SHA256).Hash -cne $trusted) {throw 'Windows key changed while building.'}
    $signer.ExportPkcs8PrivateKeyPem() | dotnet "$PSScriptRoot/ReleaseTool/bin/Release/net9.0/ReleaseTool.dll" $target $SignedMinimum - $stage
    if ($LASTEXITCODE) {throw 'Signing failed.'}
} finally { $signer.Dispose() }
Copy-Item -LiteralPath $pin -Destination (Join-Path $work 'windows-public.pem')
$fingerprint=(Get-FileHash -LiteralPath (Join-Path $work 'windows-public.pem') -Algorithm SHA256).Hash
if($fingerprint -cne $trusted){throw 'Exported public key does not match the release fingerprint.'}
Set-Content -LiteralPath (Join-Path $work 'Public-key-fingerprint.txt') -Value $fingerprint -Encoding ascii
Write-Host "Compare this public key SHA-256 in Release Manager on first setup. $fingerprint"
$checks=Join-Path $PSScriptRoot 'ServerPatch/ManagerChecks/ManagerChecks.csproj'
dotnet run --project $checks -c Release --no-restore -- --export $work $pinRecord
if ($LASTEXITCODE) {throw 'Transfer checks failed. Do not distribute the staging folder.'}
& "$PSScriptRoot/New-GameContent.ps1" -RecordBundle $target
# Keep the pack inventory beside the verified release, outside Client and Feed.
Copy-Item -LiteralPath "$PSScriptRoot/ReleaseTool/windows-$version-baseline.json" -Destination $work
Move-Item -LiteralPath $work -Destination $root
Write-Host "Release staged in $root. Transfer IRLMMO-ServerFeed-$version.zip to the server PC."
Write-Host "Install windows-public.pem separately on first setup. IRLMMO-Desktop-$version.zip is the first client install."
Write-Host 'Nothing was uploaded.'
