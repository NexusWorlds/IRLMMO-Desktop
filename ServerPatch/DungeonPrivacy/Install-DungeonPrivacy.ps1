[CmdletBinding()]
param(
    [string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',
    [switch]$CheckOnly,
    [switch]$Test
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
$endpoints=Join-Path $root 'server\IRLMMO.Api\Endpoints'
$handler=Join-Path $endpoints 'TestDungeonEndpoints.cs'
$catalog=Join-Path $endpoints 'PublishedDungeonCatalog.cs'
$target=Join-Path $endpoints 'DungeonPresentation.cs'
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DungeonPresentation.cs'))
$code=[IO.File]::ReadAllText($handler)
$definitions=[IO.File]::ReadAllText($catalog)
if(!$definitions.Contains('record DungeonPackage(string DungeonJson, string LinkedContentJson, IReadOnlyDictionary<string, byte[]> Assets)') -or
   !$code.Contains('var layout = instance?.Dungeon.Layout ?? TestDungeonLayout.Instance;') -or
   !$code.Contains('!string.Equals(request.LayoutSha256,') -or
   !$code.Contains('RequireAuthenticatedUser()')) {
    throw 'Unexpected dungeon source. No files changed.'
}
if((Test-Path -LiteralPath $target) -and [IO.File]::ReadAllText($target).Trim().Replace([string][char]13,'') -cne $module.Trim().Replace([string][char]13,'')){
    throw 'A different DungeonPresentation.cs exists. No changes made.'
}
$hash='DungeonPresentation.Fingerprint(instance?.Dungeon.Package, layout.Sha256)'
$rules=@(
    @{From='request.LayoutSha256, layout.Sha256, StringComparison.OrdinalIgnoreCase';To="request.LayoutSha256, $hash, StringComparison.OrdinalIgnoreCase"},
    @{From='layoutSha256 = layout.Sha256, package = includePackage ? instance?.Dungeon.Package : null';To="layoutSha256 = $hash, package = includePackage ? DungeonPresentation.For(instance?.Dungeon.Package) : null"}
)
foreach($rule in $rules){
    $before=([regex]::Matches($code,[regex]::Escape($rule.From))).Count
    $after=([regex]::Matches($code,[regex]::Escape($rule.To))).Count
    if($before+$after -ne 1){throw 'Dungeon handler does not match the reviewed version. No changes made.'}
    if($before -eq 1){$code=$code.Replace($rule.From,$rule.To)}
}
if($code.Contains('includePackage ? instance?.Dungeon.Package') -or !$code.Contains('DungeonPresentation.For(instance?.Dungeon.Package)')){
    throw 'Could not verify the client response. No changes made.'
}
if($CheckOnly){ Write-Host 'Dungeon privacy patch fits this source.';return }
$utf8=New-Object System.Text.UTF8Encoding($false)
if(!(Test-Path -LiteralPath $target)){[IO.File]::WriteAllText($target,$module,$utf8)}
if([IO.File]::ReadAllText($handler) -cne $code){
    $backup=Join-Path $PSScriptRoot ('TestDungeonEndpoints-'+[guid]::NewGuid().ToString('N')+'.bak')
    [IO.File]::Copy($handler,$backup)
    [IO.File]::WriteAllText($handler,$code,$utf8)
    Write-Host "Original handler backed up to $backup"
}
Write-Host 'Dungeon response filter installed in source. No services restarted.'
if($Test){
    Push-Location $root
    try{
        dotnet test server\IRLMMO.Tests\IRLMMO.Tests.csproj -c Release
        if($LASTEXITCODE -ne 0){throw 'Tests failed. Do not deploy.'}
        dotnet build server\IRLMMO.Api\IRLMMO.Api.csproj -c Release
        if($LASTEXITCODE -ne 0){throw 'Build failed. Do not deploy.'}
        Write-Host 'Server tests and API build passed. Deploy the API using the normal server procedure.'
    }finally{Pop-Location}
}
