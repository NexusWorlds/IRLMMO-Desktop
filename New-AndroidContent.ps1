#Requires -Version 7.0
[CmdletBinding()]
param([string]$GeneratedPacks,[switch]$RecordNewBuild,[switch]$ReviewOnly,[switch]$PrepareOnly)
$ErrorActionPreference='Stop'
$workspace=Split-Path $PSScriptRoot
$android=Join-Path $workspace 'IRLMMO.Android'
. "$PSScriptRoot/Tools/PackStaging/StagingKeys.ps1"
$version=[regex]::Match([IO.File]::ReadAllText("$android/app/build.gradle.kts"),'(?m)^\s*versionCode\s*=\s*(\d+)').Groups[1].Value
if(!$version){throw 'Cannot identify Android versionCode.'}
function Confirm-AndroidPackChanges {
    # Ask for a deliberate review before changing any checked-in source pins.
    $main="$android/app/src/main"
    $review="$android/app/build/content-review"
    $null=[IO.Directory]::CreateDirectory($review)
    $java=if($env:JAVA_HOME){Join-Path $env:JAVA_HOME 'bin/java.exe'}else{'java'}
    $effects=(& $java "$android/tools/CombatPack.java" "$main/assets")
    if($LASTEXITCODE -or $effects -cnotmatch '^[0-9a-f]{64}$'){throw 'Invalid combat effects.'}
    & $java "$android/tools/ActorPacks.java" "$main/assets" "$review/actors" review
    if($LASTEXITCODE){throw 'Actor or icon review failed.'}
    & $java "$android/tools/MediaPacks.java" $main "$review/actors/ui" "$review/media"
    if($LASTEXITCODE){throw 'Media review failed.'}
    $pins=[ordered]@{'combat-vfx'=$effects;media=[IO.File]::ReadAllText("$review/media/media.sha256").Trim()}
    foreach($name in 'avatar','pets','enemies','inventory'){
        $pins[$name]=[IO.File]::ReadAllText("$review/actors/$name.sha256").Trim()
    }
    $changes=@()
    foreach($name in $pins.Keys){
        if($pins[$name] -cnotmatch '^[0-9a-f]{64}$'){throw "Invalid candidate for $name"}
        if($pins[$name] -cne [IO.File]::ReadAllText("$android/config/$name.sha256").Trim()){
            $changes+=$name
            Write-Host "Changed source pack   $name   $($pins[$name])"
        }
    }
    if(!$changes.Count){Write-Host 'All source pins match.';return}
    if($ReviewOnly){return}
    Write-Host 'Review the listed asset changes. Approval updates only their config checksums for future builds. The Play baseline is preserved.'
    if((Read-Host 'Type APPROVE if these changes are intentional, or press Enter to stop') -cne 'APPROVE'){throw 'No source pins changed.'}
    foreach($name in $changes){[IO.File]::WriteAllText("$android/config/$name.sha256",$pins[$name]+[Environment]::NewLine)}
}
if($ReviewOnly){Confirm-AndroidPackChanges;return}
if(!$GeneratedPacks){
    Confirm-AndroidPackChanges
    if($PrepareOnly){return}
    Push-Location $android
    try {
        & .\gradlew.bat :app:generatePackPins
        if($LASTEXITCODE){throw 'Android packing failed. Review the pack builder output before signing.'}
    } finally {Pop-Location}
    $GeneratedPacks="$android/app/build/generated/packedAssets/packs"
}
. "$PSScriptRoot/Tools/PackStaging/Write-ContentPacks.ps1"
$names='avatar','combat-vfx','crafting','documents','enemies','interface','interiors','inventory','music','pets','sounds','world' | ForEach-Object {"$_.irlpak"}
$names+='media.index'
$hashes=[ordered]@{}
foreach($name in $names){$hashes[$name]=(Get-FileHash -LiteralPath (Join-Path $GeneratedPacks $name)).Hash}
$baseline="$android/config/android-$version-baseline.json"
if($RecordNewBuild){
    $fp=[IO.File]::Open($baseline,'CreateNew','Write','None')
    try {$fp.Write([Text.Encoding]::UTF8.GetBytes(($hashes|ConvertTo-Json)))} finally {$fp.Dispose()}
    $archive="$PSScriptRoot/artifacts/Play-$version"
    $null=[IO.Directory]::CreateDirectory($archive)
    [IO.File]::Copy((Join-Path $GeneratedPacks 'documents.irlpak'),"$archive/documents.irlpak",$true)
    Write-Host "Recorded bundled pack hashes for the new Play build $version."
    return
}
if(!(Test-Path -LiteralPath $baseline)){throw "Missing baseline for $version. Record the packs used by the Play build with -RecordNewBuild first."}
$original=Get-Content -Raw -LiteralPath $baseline|ConvertFrom-Json -AsHashtable
$revision=[DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$out="$PSScriptRoot/artifacts/Android-$version-$revision"
$null=[IO.Directory]::CreateDirectory($out)
$zipPath="$out/Android-$version-$revision.zip"
$pub="$android/config/android-content-public.pem"
$signer=Get-ClientSigningKey -KeyHome "$workspace/.irlmmo-android-signing" -Role AndroidContent
try {
    if($signer.ExportSubjectPublicKeyInfoPem() -cne ([IO.File]::ReadAllText($pub).Trim() -replace "\r\n","\n")){throw 'Android content signing key does not match the app pin.'}
    $zip=[IO.Compression.ZipFile]::Open("$zipPath.pending",'Create')
    try {
        $written=@{}
        $paths=[ordered]@{}
        foreach($name in $names){$paths[$name]=Join-Path $GeneratedPacks $name}
        $files=@(Write-ContentPacks $zip $written $paths $original)
        $payload=[ordered]@{format='irlmmo-android-packs-v1';build=[int]$version;revision=$revision;files=$files}
        $data=[Text.Encoding]::UTF8.GetBytes(($payload|ConvertTo-Json -Depth 6 -Compress))
        $signature=$signer.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $body=[ordered]@{payload=[Convert]::ToBase64String($data);signature=[Convert]::ToBase64String($signature)}
        $bytes=[Text.Encoding]::UTF8.GetBytes(($body|ConvertTo-Json -Compress))
        if($bytes.Length -gt 16384){throw 'The signed catalog exceeds the client limit.'}
        $stream=$zip.CreateEntry('android.json').Open()
        try {$stream.Write($bytes)} finally {$stream.Dispose()}
    } finally {$zip.Dispose()}
    [IO.File]::Move("$zipPath.pending",$zipPath)
    [IO.File]::Copy($pub,"$out/android-content-public.pem")
    $fingerprint=(Get-FileHash -LiteralPath $pub).Hash
    [IO.File]::WriteAllText("$out/Public-key-fingerprint.txt",$fingerprint)
    Write-Host "Android $version    $($written.Count) transfer pieces"
    if(!$written.Count){Write-Host 'Bundled content only. This release restores the original Play packs.'}
    Write-Host "Public key SHA-256  $fingerprint"
    Write-Host "Ready for Release Manager   $zipPath"
    if(!$PSBoundParameters.ContainsKey('GeneratedPacks')){Invoke-Item -LiteralPath $out}
} finally {$signer.Dispose()}
