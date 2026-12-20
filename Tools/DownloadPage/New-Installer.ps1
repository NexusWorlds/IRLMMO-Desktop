#Requires -Version 7.0
# Build a per-user installer from the verified first-install archive. No installation or network access.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$Release=(Resolve-Path -LiteralPath $Release).Path
$Output=[IO.Path]::GetFullPath($Output)
$version=(Get-Item -LiteralPath "$Release/Client/IRLMMO.Desktop.exe").VersionInfo.FileVersion
$version=([version]$version).ToString(3)
if (!(Test-Path -LiteralPath "$Release/IRLMMO-ServerFeed-$version.zip")){throw 'Use the completed Windows release folder.'}
$zip="$Release/IRLMMO-Desktop-$version.zip"
$msi="$Output/IRLMMO-Setup-$version-x64.msi"
if(Test-Path -LiteralPath $msi){throw "Refusing to overwrite $msi"}
$work=[IO.Directory]::CreateTempSubdirectory('IRLMMO-Package-').FullName
$src="$work/client"
[IO.Compression.ZipFile]::ExtractToDirectory($zip,$src)
$files=@(Get-ChildItem -LiteralPath $src -File -Recurse -Force|Sort-Object FullName)
foreach($file in $files){
    $relative=[IO.Path]::GetRelativePath($src,$file.FullName)
    if($relative -notmatch '^[A-Za-z0-9_.\\$-]+$' -or $relative -match '\.(pdb|pem|dpapi|log|ps1|cmd|bat|cs|tsv|key|zip)$|(^|\\)(smoke-|self-test|UiContract|manifest)'){throw "Unexpected file $relative"}
    if((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath "$Release/Client/$relative").Hash){throw "Release mismatch $relative"}
}
if($files.Count -ne @(Get-ChildItem "$Release/Client" -Recurse -File -Force).Count){throw 'Incomplete release.'}
$wi=New-Object -ComObject WindowsInstaller.Installer
$db=$wi.OpenDatabase("$work/setup.msi",3)
function Invoke-MsiSql([string]$Sql,$Record=$null) {
    $view=$db.OpenView($Sql)
    try { if($null -eq $Record){$view.Execute()}else{$view.Execute($Record)} }
    catch {throw "$Sql $($_.Exception.Message)"}
    finally {$view.Close()}
}
$columns=@{}
function Add-MsiTable([string]$Table,[string]$Schema,[string]$Key){
    $defs=$Schema.Split(',')
    $columns[$Table]=@($defs|ForEach-Object {($_ -split ' ')[0]})
    $fields=($defs|ForEach-Object { '`'+($_ -replace '^([^ ]+) ','$1` ') }) -join ','
    Invoke-MsiSql "CREATE TABLE ``$Table`` ($fields PRIMARY KEY $Key)"
}
function Add-MsiRow([string]$Table,[object[]]$Values){
    $names=$columns[$Table]
    if($Values.Count -ne $names.Count){throw "Column count in $Table"}
    $record=$wi.CreateRecord($names.Count)
    for($i=0;$i -lt $Values.Count;$i++){
        if($null -eq $Values[$i]){continue}
        if($Values[$i] -is [int]){$record.IntegerData($i+1)=$Values[$i]}
        else{$record.StringData($i+1)=[string]$Values[$i]}
    }
    $fields=($names|ForEach-Object {'`'+$_+'`'}) -join ','
    $markers=(@('?')*$names.Count) -join ','
    Invoke-MsiSql "INSERT INTO ``$Table`` ($fields) VALUES ($markers)" $record
}
function New-MsiGuid { [guid]::NewGuid().ToString('B').ToUpperInvariant() }
$info=$db.SummaryInformation(12)
$info.Property(1)=1252
$info.Property(2)='Installation Database'
$info.Property(3)="IRLMMO $version"
$info.Property(4)='Nexus Worlds'
$info.Property(7)='x64;1033'
$info.Property(9)=New-MsiGuid
$info.Property(14)=500
$info.Property(15)=10
$info.Property(18)='IRLMMO'
$info.Persist()
Add-MsiTable Property 'Property CHAR(72) NOT NULL,Value CHAR(0) NOT NULL' '`Property`'
Add-MsiTable Directory 'Directory CHAR(72) NOT NULL,Directory_Parent CHAR(72),DefaultDir CHAR(255) NOT NULL' '`Directory`'
Add-MsiTable Feature 'Feature CHAR(38) NOT NULL,Feature_Parent CHAR(38),Title CHAR(64),Description CHAR(255),Display SHORT,Level SHORT NOT NULL,Directory_ CHAR(72),Attributes SHORT NOT NULL' '`Feature`'
Add-MsiTable Component 'Component CHAR(72) NOT NULL,ComponentId CHAR(38),Directory_ CHAR(72) NOT NULL,Attributes SHORT NOT NULL,Condition CHAR(255),KeyPath CHAR(72)' '`Component`'
Add-MsiTable FeatureComponents 'Feature_ CHAR(38) NOT NULL,Component_ CHAR(72) NOT NULL' '`Feature_`,`Component_`'
Add-MsiTable File 'File CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) NOT NULL,FileSize LONG NOT NULL,Version CHAR(72),Language CHAR(20),Attributes SHORT,Sequence SHORT NOT NULL' '`File`'
Add-MsiTable Media 'DiskId SHORT NOT NULL,LastSequence SHORT NOT NULL,DiskPrompt CHAR(64),Cabinet CHAR(255),VolumeLabel CHAR(32),Source CHAR(72)' '`DiskId`'
Add-MsiTable Registry 'Registry CHAR(72) NOT NULL,Root SHORT NOT NULL,Key CHAR(255) NOT NULL,Name CHAR(255),Value CHAR(0),Component_ CHAR(72) NOT NULL' '`Registry`'
Add-MsiTable Shortcut 'Shortcut CHAR(72) NOT NULL,Directory_ CHAR(72) NOT NULL,Name CHAR(128) NOT NULL,Component_ CHAR(72) NOT NULL,Target CHAR(72) NOT NULL,Arguments CHAR(255),Description CHAR(255),Hotkey SHORT,Icon_ CHAR(72),IconIndex SHORT,ShowCmd SHORT,WkDir CHAR(72)' '`Shortcut`'
Add-MsiTable InstallExecuteSequence 'Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT' '`Action`'
Add-MsiTable Upgrade 'UpgradeCode CHAR(38) NOT NULL,VersionMin CHAR(20),VersionMax CHAR(20),Language CHAR(255),Attributes LONG NOT NULL,Remove CHAR(255),ActionProperty CHAR(72) NOT NULL' '`UpgradeCode`,`VersionMin`,`VersionMax`,`Language`,`Attributes`'
Add-MsiTable LaunchCondition 'Condition CHAR(255) NOT NULL,Description CHAR(255) NOT NULL' '`Condition`'
$family='{A3BF0658-7DA9-49AB-AC38-E05A63DD62AD}'
$properties=@{Manufacturer='Nexus Worlds';ProductName='IRLMMO';ProductCode=(New-MsiGuid);UpgradeCode=$family;ProductVersion=$version;ProductLanguage='1033';INSTALLLEVEL='1';ARPNOMODIFY='1';ARPURLINFOABOUT='https://irlmmo.nexusworlds.com/';SecureCustomProperties='OLDCLIENT;NEWCLIENT'}
foreach($pair in $properties.GetEnumerator()){Add-MsiRow Property @($pair.Key,$pair.Value)}
Add-MsiRow Upgrade @($family,'0.0.0',$version,$null,256,$null,'OLDCLIENT')
Add-MsiRow Upgrade @($family,$version,$null,$null,258,$null,'NEWCLIENT')
Add-MsiRow LaunchCondition @('Installed OR NOT NEWCLIENT','This version or a newer version of IRLMMO is already installed.')
Add-MsiRow Directory @('TARGETDIR',$null,'SourceDir')
Add-MsiRow Directory @('LocalAppDataFolder','TARGETDIR','.')
Add-MsiRow Directory @('ProgramMenuFolder','TARGETDIR','.')
Add-MsiRow Directory @('Apps','LocalAppDataFolder','Programs')
Add-MsiRow Directory @('GameRoot','Apps','IRLMMO')
Add-MsiRow Directory @('INSTALLDIR','GameRoot',"VCLIENT|$version")
Add-MsiRow Feature @('Game',$null,'IRLMMO',$null,1,1,'INSTALLDIR',0)
$dirs=@{''='INSTALLDIR'}
foreach($folder in (Get-ChildItem -LiteralPath $src -Recurse -Directory | Sort-Object FullName)){
    $key=[IO.Path]::GetRelativePath($src,$folder.FullName)
    $parent=$dirs[[IO.Path]::GetDirectoryName($key)]
    $id='D'+$dirs.Count
    Add-MsiRow Directory @($id,$parent,"$id|$($folder.Name)")
    $dirs[$key]=$id
}
$ddf=@('.OPTION EXPLICIT','.Set Cabinet=ON','.Set Compress=OFF','.Set CabinetNameTemplate=files.cab','.Set MaxDiskSize=0','.Set MaxCabinetSize=0','.Set DiskDirectoryTemplate=.')
$i=0
foreach($file in $files){
    $i++
    $key=[IO.Path]::GetRelativePath($src,$file.FullName)
    $dir=$dirs[[IO.Path]::GetDirectoryName($key)]
    $id="F$i"
    $suffix=$file.Extension.Substring(1,[Math]::Min($file.Extension.Length-1,3)).ToUpperInvariant()
    $ddf+='"'+$file.FullName+'" '+$id
    Add-MsiRow Component @("C$i",(New-MsiGuid),$dir,260,$null,"R$i")
    Add-MsiRow Registry @("R$i",1,"Software\Nexus Worlds\IRLMMO\Install\$version",$id,'1',"C$i")
    Add-MsiRow FeatureComponents @('Game',"C$i")
    Add-MsiRow File @($id,"C$i","$id.$suffix|$($file.Name)",[int]$file.Length,$null,$null,512,$i)
    if($key -eq 'IRLMMO.Desktop.exe'){
        Add-MsiRow Shortcut @('StartIRLMMO','ProgramMenuFolder','IRLMMO',"C$i",'[INSTALLDIR]IRLMMO.Desktop.exe',$null,'Play IRLMMO',$null,$null,$null,1,'INSTALLDIR')
    }
}
Add-MsiTable AdminExecuteSequence 'Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT' '`Action`'
$admin=[ordered]@{CostInitialize=800;FileCost=900;CostFinalize=1000;InstallValidate=1400;InstallInitialize=1500;InstallAdminPackage=3900;InstallFiles=4000;InstallFinalize=6600}
foreach($act in $admin.GetEnumerator()){Add-MsiRow AdminExecuteSequence @($act.Key,$null,$act.Value)}
$actions=[ordered]@{FindRelatedProducts=25;LaunchConditions=100;CostInitialize=800;FileCost=900;CostFinalize=1000;InstallValidate=1400;InstallInitialize=1500;RemoveExistingProducts=1501;ProcessComponents=1600;UnpublishFeatures=1800;RemoveRegistryValues=2600;RemoveShortcuts=3200;RemoveFiles=3500;RemoveFolders=3600;InstallFiles=4000;CreateShortcuts=4500;WriteRegistryValues=5000;RegisterUser=6000;RegisterProduct=6100;PublishFeatures=6300;PublishProduct=6400;InstallFinalize=6600}
foreach($act in $actions.GetEnumerator()){
    $condition=if($act.Key -eq 'RemoveExistingProducts'){'OLDCLIENT'}else{$null}
    Add-MsiRow InstallExecuteSequence @($act.Key,$condition,$act.Value)
}
Add-MsiRow Media @(1,$i,$null,'#files.cab',$null,$null)
Push-Location -LiteralPath $work
try{
    Set-Content -LiteralPath 'files.ddf' -Value $ddf -Encoding ascii
    makecab.exe /F files.ddf *> cabinet.log
    if($LASTEXITCODE -or !(Test-Path 'files.cab')){throw (Get-Content cabinet.log -Tail 4|Out-String)}
    $record=$wi.CreateRecord(2)
    $record.StringData(1)='files.cab'
    $record.SetStream(2,"$work/files.cab")
    Invoke-MsiSql 'INSERT INTO `_Streams` (`Name`,`Data`) VALUES (?,?)' $record
    $db.Commit()
    [void][IO.Directory]::CreateDirectory($Output)
    [IO.File]::Copy("$work/setup.msi",$msi,$false)
    Write-Host "Created $msi from $i files. Working directory $work"
}finally{Pop-Location}
