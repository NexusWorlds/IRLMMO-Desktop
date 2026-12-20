param([switch]$SkipSync, [switch]$Run, [switch]$Preview, [switch]$Test, [switch]$Publish, [switch]$NoRestore)
$ErrorActionPreference = 'Stop'
if (-not $env:NUGET_PACKAGES -and (Test-Path (Join-Path $env:USERPROFILE '.nuget\packages'))) {
    $env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
}
if (-not $SkipSync) { & (Join-Path $PSScriptRoot 'Sync-Content.ps1') }
$project = Join-Path $PSScriptRoot 'Client\IRLMMO.Desktop.csproj'
$audit = Join-Path $PSScriptRoot 'Audit-UI.cjs'
$restoreArgs = @()
if ($NoRestore) { $restoreArgs += '--no-restore' }
if ($Test -or $Publish) {
    dotnet build (Join-Path $PSScriptRoot 'ReleaseNames/ReleaseNames.csproj') -c Release --nologo
    if ($LASTEXITCODE) { throw 'Release name tool build failed.' }
    $restoreArgs += '-p:ProtectDesktop=true'
}
dotnet build $project -c Release --nologo @restoreArgs
if ($LASTEXITCODE -ne 0) { throw 'Desktop build failed.' }
$exe = Join-Path $PSScriptRoot 'Client\bin\Release\net9.0-windows\IRLMMO.Desktop.exe'
if ($Test -or $Publish) {
    & (Join-Path $PSScriptRoot 'Test-CombatPack.ps1') -OutputDirectory (Split-Path $exe)
    $p = Start-Process -FilePath $exe -ArgumentList '--self-test' -Wait -PassThru -WindowStyle Hidden
    Get-Content (Join-Path (Split-Path $exe) 'self-test.txt')
    if ($p.ExitCode -ne 0) { throw 'Desktop self-test failed.' }
    node $audit
    if ($LASTEXITCODE -ne 0) { throw 'UI audit failed. Review UI-AUDIT.html before publishing.' }
    & (Join-Path $PSScriptRoot 'New-GameContent.ps1') -RecordBundle (Split-Path $exe) -PreviewBaseline
}
if ($Publish) {
    dotnet publish $project -c Release -p:ProtectDesktop=true -r win-x64 --self-contained true -o (Join-Path $PSScriptRoot 'artifacts\win-x64') --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    & (Join-Path $PSScriptRoot 'Test-CombatPack.ps1') -OutputDirectory (Join-Path $PSScriptRoot 'artifacts\win-x64')
    node $audit --published
    if ($LASTEXITCODE -ne 0) { throw 'Published UI does not match the audited release.' }
}
if ($Run -or $Preview) {
    if ($Preview) { Start-Process -FilePath $exe -ArgumentList '--preview' } else { Start-Process -FilePath $exe }
}
