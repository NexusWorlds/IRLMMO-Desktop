param([string]$AndroidRoot = (Join-Path $PSScriptRoot '..\IRLMMO.Android'),[string]$Ffmpeg=$env:FFMPEG_PATH)
$ErrorActionPreference='Stop'
$main=Join-Path $AndroidRoot 'app\src\main'
$out=Join-Path $PSScriptRoot 'Client\Content'
$audio=Join-Path $out 'audio'
[void][IO.Directory]::CreateDirectory($audio)
Copy-Item -LiteralPath (Join-Path $main 'assets\combat_vfx') -Destination $out -Recurse -Force
if (!$Ffmpeg) {$Ffmpeg=(Get-Command ffmpeg.exe -ErrorAction SilentlyContinue).Source}
if (!$Ffmpeg -and (Test-Path 'C:\Program Files\Virtual Desktop Streamer\ffmpeg.exe')) {$Ffmpeg='C:\Program Files\Virtual Desktop Streamer\ffmpeg.exe'}
foreach ($file in Get-ChildItem (Join-Path $main 'res\raw') -File) {
    $convert=$file.Extension -eq '.ogg' -or !$file.Name.StartsWith('music_')
    $target=Join-Path $audio ($file.BaseName+$(if ($convert){'.wav'}else{$file.Extension}))
    if ((Test-Path $target) -and (Get-Item -LiteralPath $target).LastWriteTimeUtc -ge $file.LastWriteTimeUtc) {continue}
    if (!$convert) {Copy-Item -LiteralPath $file.FullName -Destination $target -Force;continue}
    if (!$Ffmpeg) {throw 'Set FFMPEG_PATH to a local ffmpeg.exe to import changed Android audio.'}
    $options=@()
    if (!$file.Name.StartsWith('music_')) {$options=@('-ar','44100','-ac','2')}
    & $Ffmpeg -v error -nostdin -y -i $file.FullName @options -c:a pcm_s16le $target
    if ($LASTEXITCODE) {throw "Unable to decode $($file.Name)"}
}
& node (Join-Path $PSScriptRoot 'Sync-Presentation.cjs') (Join-Path $main 'java\com\nexusworlds\irlmmo') $out
if ($LASTEXITCODE) {throw 'Failed to read Android combat presentation tables.'}
