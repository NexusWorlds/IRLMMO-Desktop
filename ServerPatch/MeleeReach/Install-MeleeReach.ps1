[CmdletBinding()]
param(
    [string]$Root = 'D:\IRLMMO\IRLMMO.GameServer',
    [switch]$CheckOnly,
    [switch]$SourceOnly
)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path
$server = Join-Path $Root 'server'
$encoding = New-Object System.Text.UTF8Encoding($false)
$edits = @{}
function Update-StrikeSource([string]$Relative, [string]$Old, [string]$New) {
    $file = Join-Path $server $Relative
    $text = [IO.File]::ReadAllText($file)
    if ($text.Contains($New) -and !$text.Contains($Old)) { return }
    if (!$text.Contains($Old) -or $text.Contains($New) -or $text.IndexOf($Old) -ne $text.LastIndexOf($Old)) {
        throw "Unexpected source in $Relative. No changes made."
    }
    $edits[$file] = $text.Replace($Old,$New)
}
Update-StrikeSource 'IRLMMO.Infrastructure\Gameplay\CombatSessionService.TargetValidation.cs' 'if (ability.FormationReach == CombatFormationLine.Front && target.FormationLine != CombatFormationLine.Front)' 'if ((actor.Team == "players" ? CombatStrikeReach.For(ability) : ability.FormationReach) == CombatFormationLine.Front && target.FormationLine != CombatFormationLine.Front)'
Update-StrikeSource 'IRLMMO.Api\Endpoints\CombatEndpoints.cs' '                item.FormationReach,' '                FormationReach = CombatStrikeReach.For(item),'
Update-StrikeSource 'IRLMMO.Core\Combat\AbilityCurrentValueProjectionPolicy.cs' 'var reach = ability.FormationReach switch' 'var reach = CombatStrikeReach.For(ability) switch'
foreach ($relative in @('IRLMMO.Core\Combat\CombatStrikeReach.cs','IRLMMO.Tests\CombatStrikeReachTests.cs')) {
    $file = Join-Path $server $relative
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot (Split-Path -Leaf $relative)))
    if (Test-Path -LiteralPath $file) {
        if ([IO.File]::ReadAllText($file).Replace([string][char]13,'') -cne $text.Replace([string][char]13,'')) {
            throw "A different version of $relative already exists. No changes made."
        }
    } else { $edits[$file] = $text }
}
Write-Host "Melee reach source checks passed. Files to change = $($edits.Count)"
if ($CheckOnly) { return }
if (!$SourceOnly) { Get-Command dotnet -ErrorAction Stop | Out-Null }
$backup = Join-Path (Split-Path -Parent $Root) ('MeleeReach-backup-' + [Guid]::NewGuid().ToString('N'))
if ($edits.Count) {
    New-Item -ItemType Directory -Path $backup | Out-Null
    foreach ($file in $edits.Keys) {
        if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $backup }
    }
    Write-Host "Source backup in $backup"
}
$written = @()
try {
    foreach ($file in $edits.Keys) {
        $written += $file
        [IO.File]::WriteAllText($file,$edits[$file],$encoding)
    }
    if ($SourceOnly) { Write-Host 'Source only. No build or restart.'; return }
    Push-Location -LiteralPath $Root
    try {
        dotnet test server\IRLMMO.Tests\IRLMMO.Tests.csproj -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Server tests failed.' }
        dotnet build server\IRLMMO.Api\IRLMMO.Api.csproj -c Release
        if ($LASTEXITCODE -ne 0) { throw 'API build failed.' }
    } finally { Pop-Location }
} catch {
    foreach ($file in $written) {
        $copy = Join-Path $backup (Split-Path -Leaf $file)
        if (Test-Path -LiteralPath $copy) { Copy-Item -LiteralPath $copy -Destination $file -Force }
        elseif (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    throw
}
Write-Host 'Server tests and API build passed. The running API has not changed.'
