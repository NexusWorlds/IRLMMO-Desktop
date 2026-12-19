param([string]$AndroidRoot = (Join-Path $PSScriptRoot '..\IRLMMO.Android'),[string]$Ffmpeg=$env:FFMPEG_PATH,[switch]$EffectsOnly)
$ErrorActionPreference='Stop'
$main=Join-Path $AndroidRoot 'app\src\main'
$out=Join-Path $PSScriptRoot 'Client\Content'
$audio=Join-Path $PSScriptRoot 'Client/obj/media-audio'
[void][IO.Directory]::CreateDirectory($audio)
$pin = Join-Path $AndroidRoot 'config\combat-vfx.sha256'
$packs = Join-Path $out 'packs'
& java (Join-Path $AndroidRoot 'tools\CombatPack.java') (Join-Path $main 'assets') $pin (Join-Path $packs 'combat-vfx.irlpak')
if ($LASTEXITCODE) {throw 'Unable to build combat pack. Use JDK 17 or later and check the reviewed hash.'}
Copy-Item -LiteralPath $pin -Destination (Join-Path $packs 'combat-vfx.sha256') -Force
if (!$EffectsOnly) {
if (!$Ffmpeg) {$Ffmpeg=(Get-Command ffmpeg.exe -ErrorAction SilentlyContinue).Source}
if (!$Ffmpeg -and (Test-Path 'C:\Program Files\Virtual Desktop Streamer\ffmpeg.exe')) {$Ffmpeg='C:\Program Files\Virtual Desktop Streamer\ffmpeg.exe'}
foreach ($file in Get-ChildItem (Join-Path $main 'res\raw') -File) {
    $music=$file.Name.StartsWith('music_')
    $target=Join-Path $audio ($file.BaseName+$(if ($music){'.pcm'}else{'.wav'}))
    $hash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    if ((Test-Path $target) -and (Test-Path "$target.sha256") -and (Get-Content "$target.sha256") -eq $hash) {continue}
    if (!$Ffmpeg) {throw 'Set FFMPEG_PATH to a local ffmpeg.exe to import changed Android audio.'}
    $format=if ($music){'s16le'}else{'wav'}
    & $Ffmpeg -v error -nostdin -y -i $file.FullName -ar 44100 -ac 2 -c:a pcm_s16le -f $format "$target.part"
    if ($LASTEXITCODE) {throw "Unable to decode $($file.Name)"}
    Move-Item -LiteralPath "$target.part" -Destination $target -Force
    Set-Content -LiteralPath "$target.sha256" -Value $hash -Encoding ascii
}
}
& node (Join-Path $PSScriptRoot 'Sync-Presentation.cjs') (Join-Path $main 'java\com\nexusworlds\irlmmo') $out (Join-Path $main 'assets')
if ($LASTEXITCODE) {throw 'Failed to read Android combat presentation tables.'}
if (!$EffectsOnly) {
    $packedUi=Join-Path $packs 'ui'
    if (!(Test-Path $packedUi)) {throw 'Run Sync-Content.ps1 once to stage the UI documents.'}
    $java=if($env:JAVA_HOME -and (Test-Path (Join-Path $env:JAVA_HOME 'bin/java.exe'))){Join-Path $env:JAVA_HOME 'bin/java.exe'}else{'java'}
    & $java (Join-Path $AndroidRoot 'tools/MediaPacks.java') $main $packedUi (Join-Path $packs 'media') $audio
    if ($LASTEXITCODE) {throw 'Media packaging failed.'}
}
