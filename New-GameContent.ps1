#Requires -Version 7.0
[CmdletBinding()]
param([string]$RecordBundle,[switch]$PreviewBaseline,[switch]$UsePrepared,[switch]$Aurora,[switch]$WindowsOnly,[switch]$NoOpen)
$ErrorActionPreference='Stop'
$workspace=Split-Path $PSScriptRoot
$android="$workspace/IRLMMO.Android"
$windows="$PSScriptRoot/Client/Content/packs"
$build=([xml](Get-Content "$PSScriptRoot/Client/IRLMMO.Desktop.csproj" -Raw)).Project.PropertyGroup.Version
$baseline="$PSScriptRoot/ReleaseTool/windows-$build-baseline.json"
$paths=[ordered]@{}
foreach($group in 'avatar','pets','enemies','inventory','combat-vfx','layouts'){
    $paths["$group.irlpak"]="$windows/$group.irlpak"
}
foreach($group in 'world','crafting','interiors','music','sounds','interface'){
    $paths["$group.irlpak"]="$windows/media/packs/$group.irlpak"
}
$paths['media.index']="$windows/media/packs/media.index"
if($RecordBundle){
    $hashes=[ordered]@{}
    foreach($name in $paths.Keys){
        $hashes[$name]=(Get-FileHash -LiteralPath $paths[$name]).Hash
        if($name -in 'combat-vfx.irlpak','layouts.irlpak'){continue}
        if((Get-FileHash -LiteralPath "$RecordBundle/Content/packs/$name").Hash -cne $hashes[$name]){
            throw "Published pack differs from the content baseline for $name"
        }
    }
    if((Get-FileHash "$RecordBundle/Content/packs/client.irlpak").Hash -cne (Get-FileHash "$windows/client.irlpak").Hash){throw 'Client data changed.'}
    $json=$hashes|ConvertTo-Json
    if($PreviewBaseline){
        $preview="$PSScriptRoot/artifacts/windows-$build-preview.json"
        [void][IO.Directory]::CreateDirectory((Split-Path $preview))
        [IO.File]::WriteAllText("$preview.$PID.tmp",$json)
        [IO.File]::Move("$preview.$PID.tmp",$preview,$true)
        Write-Host "Checked Windows $build local pack preview. Production baseline unchanged."
        return
    }
    if(Test-Path -LiteralPath $baseline){
        if([IO.File]::ReadAllText($baseline) -cne $json){throw "An earlier baseline exists for $build. Bump the version."}
    }else{
        $stream=[IO.File]::Open($baseline,'CreateNew','Write','None')
        try{$stream.Write([Text.Encoding]::UTF8.GetBytes($json))}finally{$stream.Dispose()}
    }
    Write-Host "Recorded Windows $build bundled content."
    return
}
. "$PSScriptRoot/Tools/PackStaging/StagingKeys.ps1"
. "$PSScriptRoot/Tools/PackStaging/Write-ContentPacks.ps1"
$version=[regex]::Match([IO.File]::ReadAllText("$android/app/build.gradle.kts"),'(?m)^\s*versionCode\s*=\s*(\d+)').Groups[1].Value
$original=Get-Content $baseline -Raw|ConvertFrom-Json -AsHashtable
$mobile=[ordered]@{}
if(!$WindowsOnly){
    $play=Get-Content "$android/config/android-$version-baseline.json" -Raw|ConvertFrom-Json -AsHashtable
    foreach($name in $play.Keys){$mobile[$name]="$android/app/build/generated/packedAssets/packs/$name"}
}
if(!$UsePrepared){
    if(!$WindowsOnly){
        # Reuse the exact reviewed Android Java packer outputs. No APK or Gradle task is needed.
        $archive="$PSScriptRoot/artifacts/Play-$version"
        $docs="$archive/documents.irlpak"
        if(!(Test-Path $docs)){
            if((Get-FileHash $mobile['documents.irlpak']).Hash -cne $play['documents.irlpak']){throw "Restore the original Play $version documents pack before preparing content."}
            $null=[IO.Directory]::CreateDirectory($archive)
            [IO.File]::Copy($mobile['documents.irlpak'],$docs)
        }
        if((Get-FileHash $docs).Hash -cne $play['documents.irlpak']){throw "Incorrect Play $version documents."}
        & "$PSScriptRoot/New-AndroidContent.ps1" -PrepareOnly
        $review="$android/app/build/content-review"
        $java=if($env:JAVA_HOME){Join-Path $env:JAVA_HOME 'bin/java.exe'}else{'java'}
        & $java "$PSScriptRoot/Tools/PackStaging/UpdateLayouts.java" $docs "$review/media/ui" "$review/documents.irlpak"
        if($LASTEXITCODE){throw 'Android layout pack failed.'}
        $mobile['documents.irlpak']="$review/documents.irlpak"
        foreach($file in @($mobile.Keys)){
            if($file -in 'documents.irlpak','combat-vfx.irlpak'){continue}
            $mobile[$file]=if($file -in 'pets.irlpak','inventory.irlpak','enemies.irlpak','avatar.irlpak'){"$review/actors/$file"}else{"$review/media/packs/$file"}
        }
    }
    & "$PSScriptRoot/Sync-Content.ps1"
    if(!$WindowsOnly){
        if((Get-FileHash $paths['combat-vfx.irlpak']).Hash -ne (Get-Content "$android/config/combat-vfx.sha256" -Raw).Trim()){throw 'Unexpected combat effects.'}
        $mobile['combat-vfx.irlpak']=$paths['combat-vfx.irlpak']
    }
    & node "$PSScriptRoot/Audit-UI.cjs" --source
    if($LASTEXITCODE){throw 'Review UI compatibility before signing.'}
    & node "$PSScriptRoot/Pack-ClientData.cjs"
    if($LASTEXITCODE){throw 'Could not pack Windows layouts.'}
}
if($Aurora){
    $paths['combat-vfx.irlpak']="$PSScriptRoot/artifacts/Pilot082/aurora.irlpak"
    if(!$WindowsOnly){$mobile['combat-vfx.irlpak']=$paths['combat-vfx.irlpak']}
}
if(!$WindowsOnly){
    foreach($name in 'combat-vfx','world','interiors','crafting','enemies','inventory'){
        $file="$name.irlpak"
        if((Get-FileHash $paths[$file]).Hash -cne (Get-FileHash $mobile[$file]).Hash){
            throw "Source packs disagree for $name. Regenerate both platforms together."
        }
    }
}
function Write-Catalog($platform,$format,$target,$rows,$role,$signingPath,$padding,$limit){
    $signer=Get-ClientSigningKey -KeyHome $signingPath -Role $role
    try{
        $pem=if($role -eq 'AndroidContent'){"$android/config/android-content-public.pem"}else{"$signingPath/WindowsRelease.public.pem"}
        if($role -eq 'WindowsRelease' -and (Get-FileHash $pem).Hash -cne ([IO.File]::ReadAllText("$PSScriptRoot/ReleaseTool/WindowsRelease.sha256").Trim())){throw 'Incorrect Windows key.'}
        if($signer.ExportSubjectPublicKeyInfoPem() -cne ([IO.File]::ReadAllText($pem).Trim() -replace "\r\n","\n")){throw "Wrong $platform signing key."}
        $payload=[ordered]@{format=$format;build=$target;revision=$revision;files=$rows}
        $data=[Text.Encoding]::UTF8.GetBytes(($payload|ConvertTo-Json -Depth 6 -Compress))
        $signature=$signer.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,$padding)
        $body=[ordered]@{payload=[Convert]::ToBase64String($data);signature=[Convert]::ToBase64String($signature)}
        $bytes=[Text.Encoding]::UTF8.GetBytes(($body|ConvertTo-Json -Compress))
        if($bytes.Length -gt $limit){throw "$platform manifest too large."}
        $stream=$zip.CreateEntry("$platform.json").Open()
        try{$stream.Write($bytes)}finally{$stream.Dispose()}
        Write-Host "$platform $target signed."
    }finally{$signer.Dispose()}
}
$revision=[DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$out="$PSScriptRoot/artifacts/GameContent-$revision"
$null=[IO.Directory]::CreateDirectory($out)
$label=if($WindowsOnly){"Windows-$build"}else{"Both-$build-$version"}
$zipPath="$out/$label-$revision.zip"
$written=@{}
$zip=[IO.Compression.ZipFile]::Open("$zipPath.pending",'Create')
try{
    if(!$WindowsOnly){
        $rows=@(Write-ContentPacks $zip $written $mobile $play)
        Write-Catalog android irlmmo-android-packs-v1 ([int]$version) $rows AndroidContent "$workspace/.irlmmo-android-signing" ([Security.Cryptography.RSASignaturePadding]::Pkcs1) 16384
    }
    $rows=@(Write-ContentPacks $zip $written $paths $original -OverridesOnly)
    $keyHome="$env:USERPROFILE/.irlmmo-windows-signing"
    if(!(Test-Path $keyHome)){$keyHome="$workspace/.irlmmo-windows-signing"}
    Write-Catalog windows irlmmo-windows-packs-v1 ([string]$build) $rows WindowsRelease $keyHome ([Security.Cryptography.RSASignaturePadding]::Pss) 14000
}finally{$zip.Dispose()}
[IO.File]::Move("$zipPath.pending",$zipPath)
if(!$written.Count){Write-Host 'This restores all bundled packs for the selected platforms.'}
Write-Host "Ready for Game content   $zipPath   $($written.Count) unique pieces"
if(!$UsePrepared -and !$NoOpen){Invoke-Item -LiteralPath $out}
