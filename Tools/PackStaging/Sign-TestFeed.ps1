#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/StagingKeys.ps1"
$rootPath=(Resolve-Path -LiteralPath $Root).Path
$tool=(Resolve-Path -LiteralPath "$PSScriptRoot/../../ReleaseTool/bin/Release/net9.0/ReleaseTool.dll").Path
$pack=Join-Path $rootPath 'aurora.irlpak'
$dll=Join-Path $rootPath 'Windows/IRLMMO.Desktop.dll'
$hash=(Get-FileHash -LiteralPath $pack).Hash
$size=(Get-Item -LiteralPath $pack).Length
$release=[Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString(3)
$feed=Join-Path $rootPath 'Feed'
if(Test-Path -LiteralPath $feed){throw 'Use a fresh feed directory.'}
$work=Join-Path $rootPath ('signed-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path "$work/verified/packs","$work/verified/active","$work/verified/rollback"
function Read-VerifiedPayload ($Key,$Relative,$Padding) {
    $envelope=Get-Content -LiteralPath "$work/$Relative" -Raw | ConvertFrom-Json
    $bytes=[Convert]::FromBase64String($envelope.payload)
    $signature=[Convert]::FromBase64String($envelope.signature)
    if (!$Key.VerifyData($bytes,$signature,[Security.Cryptography.HashAlgorithmName]::SHA256,$Padding)) {
        throw "Invalid signature on $Relative"
    }
    return [Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json
}
$android=Get-StagingSigner AndroidContent
$windows=Get-StagingSigner WindowsRelease
try {
    foreach($mode in 'active','rollback'){
        $dir="$work/$mode"
        $inputPack=if($mode -eq 'active'){$pack}else{'bundled'}
        $android.ExportPkcs8PrivateKeyPem() | dotnet $tool android-effects 679 "$KeyHome/AndroidContent.public.pem" - "$dir/android" $inputPack
        if($LASTEXITCODE){throw 'Android signing failed'}
        $options=@($dll,$release,'-',"$dir/windows")
        if($mode -eq 'active'){$options+=$pack}
        $windows.ExportPkcs8PrivateKeyPem() | dotnet $tool @options
        if($LASTEXITCODE){throw 'Windows signing failed'}
        $mobile=Read-VerifiedPayload $android "$mode/android/android.json" ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
        $desktop=Read-VerifiedPayload $windows "$mode/windows/manifest.json" ([Security.Cryptography.RSASignaturePadding]::Pss)
        if($mobile.build -ne 679 -or $mobile.format -ne 'irlmmo-android-effects-v1' -or $desktop.Version -ne $release -or $desktop.Sha256 -ne (Get-FileHash $dll).Hash){throw 'Wrong client mapping'}
        foreach($signed in $mobile,$desktop){
            if($mode -eq 'active'){
                if($signed.effects.sha256 -cne $hash -or $signed.effects.bytes -ne $size){throw 'Wrong effects metadata'}
            } elseif($null -ne $signed.effects){throw 'Rollback must select embedded effects'}
        }
        Copy-Item -LiteralPath "$dir/android/android.json" -Destination "$work/verified/$mode/android.json"
        Copy-Item -LiteralPath "$dir/windows/manifest.json" -Destination "$work/verified/$mode/windows.json"
    }
    Copy-Item -LiteralPath $pack -Destination "$work/verified/packs/$hash.irlpak"
    if((Get-FileHash -LiteralPath "$work/verified/packs/$hash.irlpak").Hash -cne $hash){throw 'Pack changed during signing'}
    [IO.Directory]::Move("$work/verified",$feed)
    Write-Host "Verified both signed feeds and both rollbacks. Staged data only at $feed"
} finally {
    $android.Dispose()
    $windows.Dispose()
    # The Windows signer makes a local assembly copy. Never put it on this test feed.
    foreach($mode in 'active','rollback'){
        $releaseCopy=Join-Path $work "$mode/windows/releases/$((Get-FileHash $dll).Hash).dll"
        if(Test-Path -LiteralPath $releaseCopy){Remove-Item -LiteralPath $releaseCopy}
    }
}
