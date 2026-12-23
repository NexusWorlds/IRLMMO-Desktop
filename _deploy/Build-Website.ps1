#Requires -Version 7.2
param([switch]$ShowCompletion,[switch]$IncludeFeed)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$client="$root\Client\IRLMMO.Desktop.csproj"
$version=([version]([xml](Get-Content -Raw -LiteralPath $client)).Project.PropertyGroup.Version).ToString(3)
$label="IRLMMO-Desktop-$version"
$installer="IRLMMO-Setup-$version-x64.msi"
$feedName="IRLMMO-ServerFeed-$version.zip"
$stage=Join-Path $root ("artifacts\website-"+[guid]::NewGuid().ToString("N"))
$out="$stage\Client"
$zip="$stage\$label.zip"
$msi="$stage\$installer"
$release="$stage\Windows-$version"
$feed="$release\$feedName"
$shell=(Get-Process -Id $PID).Path
$thumb=$env:IRLMMO_SIGN_THUMBPRINT -replace '\s',''
function Set-WebsiteSignature([string]$Path){
    if($thumb){
        $sig=Set-AuthenticodeSignature -FilePath $Path -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $env:IRLMMO_TIMESTAMP_URL
        $sig=Get-AuthenticodeSignature -FilePath $Path
        if($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or $sig.SignerCertificate.Thumbprint -ne $thumb){throw "Signature or timestamp check failed for $Path. $($sig.StatusMessage)"}
    }
    Write-Host "$([IO.Path]::GetFileName($Path)) Authenticode $((Get-AuthenticodeSignature -FilePath $Path).Status)"
}
if($thumb){
    $cert=Get-ChildItem Cert:\CurrentUser\My,Cert:\LocalMachine\My -CodeSigningCert | Where-Object {$_.Thumbprint -eq $thumb -and $_.HasPrivateKey} | Select-Object -First 1
    if(!$cert -or !$env:IRLMMO_TIMESTAMP_URL){throw 'Configure IRLMMO_SIGN_THUMBPRINT and IRLMMO_TIMESTAMP_URL with the publisher certificate and its timestamp service.'}
}elseif($env:IRLMMO_REQUIRE_SIGNED -eq '1'){throw 'This build requires a signing certificate.'}
else{Write-Warning 'Unsigned build. Windows may warn about an unknown publisher.'}
foreach($dir in @($stage,"$PSScriptRoot\StandAlone","$PSScriptRoot\MSI")){[void][IO.Directory]::CreateDirectory($dir)}
Push-Location $root
Start-Transcript -Path "$PSScriptRoot\build.log" -Force
try {
    Write-Host "Building IRLMMO $version x64 from the Desktop project and its synced content."
    dotnet build "$root\ReleaseNames\ReleaseNames.csproj" -c Release --nologo --ignore-failed-sources
    if($LASTEXITCODE){throw 'ReleaseNames build failed.'}
    dotnet publish $client -c Release --self-contained false -p:AppHostDotNetSearch=AppRelative -p:AppHostRelativeDotNet=runtime -o $out -p:ProtectDesktop=true -p:CopyOutputSymbolsToPublishDirectory=false -p:RestoreIgnoreFailedSources=true "-p:OutputPath=$stage\build\" "-p:IntermediateOutputPath=$stage\obj\" --nologo
    if($LASTEXITCODE){throw 'Publish failed.'}
    # Use an app-relative x64 .NET host so machines without .NET work offline.
    $dotnetRoot=Split-Path -Parent (Get-Command dotnet.exe).Source
    $tfm=([xml](Get-Content -Raw -LiteralPath $client)).Project.PropertyGroup.TargetFramework
    $major=[int]([regex]::Match($tfm,'^net(\d+)\.').Groups[1].Value)
    $runtime=Get-ChildItem "$dotnetRoot\shared\Microsoft.WindowsDesktop.App" -Directory | Where-Object {
        $_.Name -match "^$major\.0\.\d+$" -and (Test-Path "$dotnetRoot\shared\Microsoft.NETCore.App\$($_.Name)\coreclr.dll") -and (Test-Path "$dotnetRoot\host\fxr\$($_.Name)\hostfxr.dll")
    } | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1 -ExpandProperty Name
    if(!$runtime){throw "Install the x64 .NET $major Desktop runtime on the build machine."}
    Write-Host "Bundling the local .NET Desktop runtime $runtime"
    foreach($part in 'host\fxr','shared\Microsoft.NETCore.App','shared\Microsoft.WindowsDesktop.App'){
        [void][IO.Directory]::CreateDirectory("$out\runtime\$part")
        Copy-Item -LiteralPath "$dotnetRoot\$part\$runtime" -Destination "$out\runtime\$part" -Recurse -Force -Exclude '.version'
    }
    foreach($name in 'LICENSE.txt','ThirdPartyNotices.txt'){Copy-Item -LiteralPath "$dotnetRoot\$name" -Destination "$out\runtime"}
    if(!(Test-Path "$out\runtime\shared\Microsoft.WindowsDesktop.App\$runtime\PresentationFramework.dll")){throw 'Missing desktop runtime.'}
    & "$root\Test-CombatPack.ps1" -OutputDirectory $out
    & "$root\Test-ReleaseNames.ps1" -ClientDirectory $out -Map "$stage\obj\release-names\private-methods.tsv"
    if($IncludeFeed){
        Write-Host "Building and signing the private Release Manager feed for Windows $version."
        # Use the same synced content. The updater needs its normal host, without the website runtime.
        # Run before the installer redirects TEMP and enables CoreCLR tracing.
        foreach($project in 'ReleaseTool\ReleaseTool.csproj','ServerPatch\ManagerChecks\ManagerChecks.csproj'){
            dotnet restore "$root\$project" --ignore-failed-sources --nologo
            if($LASTEXITCODE){throw "Could not restore $project."}
        }
        & $shell -NoProfile -File "$root\New-WindowsUpdate.ps1" -SkipSync -OutputRoot $stage
        if($LASTEXITCODE -or !(Test-Path -LiteralPath $feed -PathType Leaf)){
            throw "The signed feed for $version was not verified. Check the signing key and Release Manager checks in build.log."
        }
        $feedClient="$release\Client"
        foreach($file in Get-ChildItem -LiteralPath $feedClient -File -Recurse){
            $relative=[IO.Path]::GetRelativePath($feedClient,$file.FullName)
            $websiteFile=Join-Path $out $relative
            if($relative -in 'IRLMMO.Desktop.exe','IRLMMO.Desktop.dll'){
                foreach($path in $file.FullName,$websiteFile){
                    if(([version](Get-Item -LiteralPath $path).VersionInfo.FileVersion).ToString(3) -ne $version){
                        throw "Client version mismatch in $path."
                    }
                }
            }elseif((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $websiteFile).Hash){
                throw "Website and feed content differ at $relative."
            }
        }
        if((Get-FileHash -LiteralPath "$stage\obj\release-names\private-methods.tsv").Hash -ne
            (Get-FileHash -LiteralPath "$root\artifacts\private-maps\Windows-$version.tsv").Hash){
            throw 'The website and feed builds have different private method maps.'
        }
        Write-Host "Verified shared files and client versions for $version."
    }
    Set-WebsiteSignature "$out\IRLMMO.Desktop.dll"
    Set-WebsiteSignature "$out\IRLMMO.Desktop.exe"
    [IO.Compression.ZipFile]::CreateFromDirectory($out,$zip,[IO.Compression.CompressionLevel]::Fastest,$false)
    # Run the COM-based packaging tools in isolated processes to release MSI file locks.
    $env:TEMP=[IO.Directory]::CreateDirectory("$stage\temp").FullName
    $env:TMP=$env:TEMP
    & $shell -NoProfile -File "$root\Tools\DownloadPage\New-Installer.ps1" -Release $stage -Output $stage -Standalone
    if($LASTEXITCODE){throw 'MSI creation failed.'}
    Set-WebsiteSignature $msi
    $env:COREHOST_TRACE='1'
    $env:COREHOST_TRACEFILE="$stage\runtime-proof.log"
    & $shell -NoProfile -File "$root\Tools\DownloadPage\Test-Installer.ps1" -Release $stage -Installer $msi
    if($LASTEXITCODE){throw 'MSI verification failed.'}
    if(!(Select-String -Path $env:COREHOST_TRACEFILE -SimpleMatch "Installed\runtime\shared\Microsoft.NETCore.App\$runtime\coreclr.dll" -Quiet)){throw 'Offline check did not confirm use of the bundled runtime.'}
    Write-Host 'Verified application-local CoreCLR.'
    $sum=foreach($file in @($zip,$msi)){"$((Get-FileHash -LiteralPath $file).Hash)  $([IO.Path]::GetFileName($file))"}
    if($IncludeFeed){
        $feedHash=(Get-FileHash -LiteralPath $feed).Hash
        $sum+="$feedHash  $feedName"
    }
    # Keep every earlier output intact, including repeated builds of this version.
    $sub=''
    if((Test-Path "$PSScriptRoot\StandAlone\$label") -or (Test-Path "$PSScriptRoot\StandAlone\$label.zip") -or
        (Test-Path "$PSScriptRoot\MSI\$installer") -or (Test-Path "$PSScriptRoot\SHA256-$version.txt") -or
        ($IncludeFeed -and (Test-Path "$PSScriptRoot\ReleaseManager\$feedName"))){
        $sub='\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')
        Write-Warning 'Repeat build. Increase the project version before distributing a changed release.'
    }
    $portable=[IO.Directory]::CreateDirectory("$PSScriptRoot\StandAlone$sub").FullName
    $setup=[IO.Directory]::CreateDirectory("$PSScriptRoot\MSI$sub").FullName
    if($IncludeFeed){
        $private=[IO.Directory]::CreateDirectory("$PSScriptRoot\ReleaseManager$sub").FullName
        $feedPath=Join-Path $private $feedName
        # Preserve the usual full release tree on the first build. Never replace a staged release.
        $archive="$root\artifacts\Windows-$version"
        if(!(Test-Path -LiteralPath $archive)){
            [IO.Directory]::Move($release,$archive)
            [IO.File]::Copy("$archive\$feedName",$feedPath,$false)
        }else{
            [IO.File]::Move($feed,$feedPath)
        }
        if((Get-FileHash -LiteralPath $feedPath).Hash -ne $feedHash){throw 'Feed copy verification failed.'}
    }
    [IO.Directory]::Move($out,"$portable\$label")
    [IO.File]::Move($zip,"$portable\$label.zip")
    [IO.File]::Move($msi,"$setup\$installer")
    $sum | Set-Content -LiteralPath "$PSScriptRoot\SHA256-$version$($sub.TrimStart('\')).txt" -Encoding ascii
    Write-Host "Verified downloads`n$portable\$label.zip`n$setup\$installer"
    if($IncludeFeed){Write-Host "Private Release Manager feed (server PC only)`n$feedPath"}
    $sum
    $target=(Resolve-Path -LiteralPath $stage).Path
    if((Split-Path -Parent $target) -eq "$root\artifacts" -and (Split-Path -Leaf $target) -match '^website-[0-9a-f]{32}$'){
        Remove-Item -LiteralPath $target -Recurse -Force
    }
} finally {
    Stop-Transcript
    Pop-Location
}
if($ShowCompletion -and $env:IRLMMO_NONINTERACTIVE -ne '1' -and [Environment]::UserInteractive){
    $message="Built and verified IRLMMO $version for Windows x64.`n`nInstaller`n$setup\$installer`n`nStandalone ZIP`n$portable\$label.zip"
    if($IncludeFeed){$message+="`n`nPrivate Release Manager feed (server PC only)`n$feedPath`n`nNothing was uploaded."}
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [void][System.Windows.Forms.MessageBox]::Show($message,'IRLMMO build complete','OK','Information')
    } catch {
        Write-Host $message
        [void](Read-Host 'Press Enter to close')
    }
}
