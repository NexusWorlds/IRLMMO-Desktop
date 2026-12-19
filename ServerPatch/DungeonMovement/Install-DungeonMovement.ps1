[CmdletBinding()]
param([string]$ServerRoot='D:\IRLMMO\IRLMMO.GameServer',[switch]$CheckOnly,[switch]$Test)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ServerRoot).Path
$path=Join-Path $root 'server\IRLMMO.Api\Endpoints\TestDungeonEndpoints.cs'
$original=[IO.File]::ReadAllText($path)
$nl=if($original.Contains("`r`n")){"`r`n"}else{"`n"}
$before=@(
    '                case "step":'
    '                    if (run.Step(request.Dx, request.Dy, now)) target = run.AggroTarget();'
    '                    break;'
) -join $nl
$move=@(
    '                case "move":'
    '                    if (run.Move(request.DirectionX, request.DirectionY, request.ElapsedMs, request.Sequence, now))'
) -join $nl
$after='                // Only server-budgeted movement is accepted for authored dungeons.'
function Get-OccurrenceCount([string]$Source,[string]$Value){
    return [regex]::Matches($Source,[regex]::Escape($Value)).Count
}
if(!$original.Contains('DungeonPresentation.For(instance?.Dungeon.Package)') -or
   !$original.Contains('unknown_test_dungeon_action') -or
   (Get-OccurrenceCount $original $move) -ne 1 -or
   ((Get-OccurrenceCount $original ($before+$nl+$move)) + (Get-OccurrenceCount $original ($after+$nl+$move))) -ne 1){
    throw 'Expected the reviewed 088 dungeon handler with the privacy patch. No source changed.'
}
$result=$original.Replace($before+$nl+$move,$after+$nl+$move)
if($result -match 'case\s+"step"|run\s*\.\s*Step\s*\('){throw 'Unexpected legacy movement code. No source changed.'}
if($CheckOnly){Write-Host 'Dungeon movement patch matches the current handler.';return}
if($original -cne $result){
    $backup=Join-Path $PSScriptRoot ('TestDungeonEndpoints-'+[guid]::NewGuid().ToString('N')+'.bak')
    [IO.File]::Copy($path,$backup)
    $temp=$path+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
    [IO.File]::WriteAllText($temp,$result,(New-Object System.Text.UTF8Encoding($false)))
    [IO.File]::Replace($temp,$path,[System.Management.Automation.Language.NullString]::Value)
    Write-Host "Previous source saved at $backup"
}
Write-Host 'Dungeon movement source ready. No services restarted.'
if($Test){
    Push-Location $root
    try{
        dotnet test server\IRLMMO.Tests\IRLMMO.Tests.csproj -c Release
        if($LASTEXITCODE -ne 0){throw 'Tests failed. Do not deploy.'}
        dotnet build server\IRLMMO.Api\IRLMMO.Api.csproj -c Release
        if($LASTEXITCODE -ne 0){throw 'API build failed. Do not deploy.'}
        Write-Host 'Server tests and API build passed. Deploy the API using the normal server procedure.'
    }finally{Pop-Location}
}
