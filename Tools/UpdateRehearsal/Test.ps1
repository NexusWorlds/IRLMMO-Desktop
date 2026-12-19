#Requires -Version 7.0
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$desktop = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$client = Join-Path $desktop 'Client\IRLMMO.Desktop.csproj'
$tool = Join-Path $desktop 'ReleaseTool\ReleaseTool.csproj'
$version = [Version]([xml](Get-Content -LiteralPath $client -Raw)).Project.PropertyGroup.Version
if ($version.Build -lt 1) { throw 'Choose a lower launcher version for this major or minor release.' }
$prior = [Version]::new($version.Major, $version.Minor, $version.Build-1)
$parent = [IO.Directory]::CreateDirectory((Join-Path $desktop 'artifacts')).FullName
$name = 'rehearsal-' + [Guid]::NewGuid().ToString('N')
$root = [IO.Directory]::CreateDirectory((Join-Path $parent $name)).FullName
$key = [Security.Cryptography.RSA]::Create(3072)
try {
    $pin = Join-Path $root 'public.pem'
    [IO.File]::WriteAllText($pin,$key.ExportSubjectPublicKeyInfoPem())
    $target = Join-Path $root 'target'
    $launcher = Join-Path $root 'launcher'
    $signing = Join-Path $root 'tools'
    $feed = Join-Path $root 'feed'
    $temp = Join-Path $root 'install'
    $effects = Join-Path $desktop 'Client\Content\packs\combat-vfx.irlpak'
    $driver = Join-Path $PSScriptRoot 'Rehearsal.targets'
    # Avoid changing the regular Release directory and incremental build state.
    foreach ($out in @($launcher,$target)) {
        $options = @("-p:DesktopReleaseKey=$pin","-p:IntermediateOutputPath=$out-obj\")
        if ($out -eq $launcher) {
            $options += @("-p:Version=$prior","-p:CustomAfterMicrosoftCommonTargets=$driver",'-p:StartupObject=IRLMMO.Desktop.Rehearsal')
        }
        if ($out -eq $target) {
            dotnet publish $client "-p:OutputPath=$out-build\" --no-restore -c Release -o $out @options --nologo
        } else {
            dotnet build $client --no-restore -c Release -o $out @options --nologo
        }
        if ($LASTEXITCODE) { throw 'Isolated signed test build failed.' }
        & (Join-Path $desktop 'Test-CombatPack.ps1') -OutputDirectory $out
    }
    dotnet build $tool -c Release --no-restore -o $signing --nologo
    if ($LASTEXITCODE) { throw 'ReleaseTool build failed.' }
    # Test-only private key goes to the signer over stdin, never to disk or the feed.
    $key.ExportPkcs8PrivateKeyPem() | dotnet (Join-Path $signing 'ReleaseTool.dll') $target $prior.ToString() - $feed $effects
    if ($LASTEXITCODE) { throw 'Staging failed.' }
    $publish=Join-Path $desktop 'ServerPatch/Publish-Update.ps1'
    $server=Join-Path $root 'server'
    $bundle=(Get-ChildItem (Join-Path $feed 'releases') -Filter '*.zip' -File).FullName
    $stream=[IO.File]::Open($bundle,'Open','ReadWrite','None')
    try { $original=$stream.ReadByte(); $stream.Position=0; $stream.WriteByte($original -bxor 1) } finally { $stream.Dispose() }
    $blocked=$false
    try { & $publish -Root $server -PublicKey $pin -Source $feed -CheckOnly 2>$null } catch { $blocked=$true }
    if (!$blocked) { throw 'Corrupt package approved.' }
    $stream=[IO.File]::Open($bundle,'Open','ReadWrite','None')
    try { $stream.WriteByte($original) } finally { $stream.Dispose() }
    Write-Output 'PASS publisher rejected altered package.'
    & $publish -Root $server -PublicKey $pin -Source $feed -Minimum $prior.ToString() -Recommended $version.ToString() -CheckOnly
    if (Test-Path (Join-Path $server 'manifest.json')) {throw 'Dry run changed the feed.'}
    & $publish -Root $server -PublicKey $pin -Source $feed -Minimum $prior.ToString() -Recommended $version.ToString() -AndroidMinimum 681 -AndroidRecommended 683
    $before=(Get-FileHash (Join-Path $server 'manifest.json')).Hash
    $blocked=$false
    try {& $publish -Root $server -PublicKey $pin -Minimum '9.9.9' 2>$null} catch {$blocked=$true}
    if (!$blocked -or $before -ne (Get-FileHash (Join-Path $server 'manifest.json')).Hash) {throw 'Invalid change applied.'}
    & $publish -Root $server -PublicKey $pin -Minimum $version.ToString()
    & $publish -Root $server -PublicKey $pin -Status
    dotnet (Join-Path $launcher 'IRLMMO.Desktop.dll') $server $temp
    if ($LASTEXITCODE) { throw 'Offline signed update rehearsal failed.' }
    Write-Output 'No live feed, accounts, version policy or installed client were changed.'
}
finally {
    $key.Dispose()
    $actual = (Resolve-Path -LiteralPath $root).Path
    if ((Split-Path -Parent $actual) -eq $parent -and (Split-Path -Leaf $actual) -eq $name) {
        Remove-Item -LiteralPath $actual -Recurse -Force
    }
}
