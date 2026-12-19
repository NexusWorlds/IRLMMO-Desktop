#Requires -Version 7.0
[CmdletBinding()]
param([switch]$NoRestore)
$ErrorActionPreference='Stop'
$manager=Join-Path $PSScriptRoot 'Manager'
$checks=Join-Path $PSScriptRoot 'ManagerChecks'
$version=([xml](Get-Content -Raw (Join-Path $manager 'Manager.csproj'))).Project.PropertyGroup.Version
$artifacts=Join-Path (Split-Path $PSScriptRoot) 'artifacts'
$null=[IO.Directory]::CreateDirectory($artifacts)
$output=Join-Path $artifacts "IRLMMO-ReleaseManager-$version.zip"
$build=@()
if($NoRestore){$build+='--no-restore'}
Push-Location (Split-Path $PSScriptRoot)
try {
    dotnet run --project $checks -c Release @build
    if($LASTEXITCODE){throw 'Manager checks failed.'}
    $bin=Join-Path $manager 'bin\Release\net9.0-windows'
    $files=@('IRLMMO.ReleaseManager.exe','IRLMMO.ReleaseManager.dll',
        'IRLMMO.ReleaseManager.deps.json','IRLMMO.ReleaseManager.runtimeconfig.json',
        'ClientVersions.cs','Install-ClientVersions.ps1') | ForEach-Object {Join-Path $bin $_}
    $files+=Join-Path $manager 'START-HERE.txt'
    $pending=Join-Path $artifacts ("manager-"+[Guid]::NewGuid().ToString('N')+".zip")
    Compress-Archive -LiteralPath $files -DestinationPath $pending
    $archive=[IO.Compression.ZipFile]::OpenRead($pending)
    try {
        if($archive.Entries.Count -ne $files.Count){throw 'Unexpected archive contents.'}
        foreach($file in $files){
            $stream=$archive.GetEntry([IO.Path]::GetFileName($file)).Open()
            try {$hash=(Get-FileHash -InputStream $stream).Hash} finally {$stream.Dispose()}
            if($hash -ne (Get-FileHash -LiteralPath $file).Hash){throw "Archive mismatch for $file"}
        }
    } finally {$archive.Dispose()}
    [IO.File]::Move($pending,$output,$true)
    Write-Host "Verified $output"
} finally {Pop-Location}
