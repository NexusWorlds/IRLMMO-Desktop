#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$Source,
    [string]$Minimum,
    [string]$Recommended,
    [string]$AndroidMinimum,
    [string]$AndroidRecommended,
    [switch]$CheckOnly,
    [switch]$Status,
    [string]$Root='D:\IRLMMO\IRLMMO.DesktopReleases',
    [string]$PublicKey
)
$ErrorActionPreference='Stop'
if (!$PublicKey) {$PublicKey=Join-Path $Root 'windows-public.pem'}
if ($Source) {$Source=(Resolve-Path -LiteralPath $Source).Path}
$mode='publish'
if ($CheckOnly) {$mode='check'}
if ($Status -or !($Source -or $Minimum -or $Recommended -or $AndroidMinimum -or $AndroidRecommended)) {$mode='status'}
$values=@($Root,$Source,$PublicKey,$Minimum,$Recommended,$AndroidMinimum,$AndroidRecommended,$mode) | ForEach-Object {if($_){$_}else{'-'}}
$tool=Join-Path $PSScriptRoot 'Publisher\Publisher.csproj'
dotnet run --project $tool --configuration Release -- @values
if ($LASTEXITCODE) {throw 'Publisher did not complete. See the message above.'}
