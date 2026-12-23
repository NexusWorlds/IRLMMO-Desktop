#Requires -Version 7.0
param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Installer)
$ErrorActionPreference='Stop'
$msi=(Resolve-Path -LiteralPath $Installer).Path
$source=(Resolve-Path -LiteralPath "$Release/Client").Path
$work=[IO.Directory]::CreateTempSubdirectory('IRLMMO-MSI-Check-').FullName
$expanded=[IO.Directory]::CreateDirectory("$work/files").FullName
if(!('CheckCab' -as [type])){
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
public static class CheckCab {
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiVerifyPackage(string file);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabase(string file,IntPtr flags,out uint db);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenView(uint db,string query,out uint view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view,uint record);
    [DllImport("msi.dll")] static extern uint MsiViewFetch(uint view,out uint record);
    [DllImport("msi.dll")] static extern uint MsiRecordReadStream(uint record,uint field,byte[] buffer,ref uint count);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);
    static void Check(uint error){if(error!=0)throw new InvalidDataException("MSI error "+error);}
    public static void Extract(string path,string target){
        uint db=0,view=0,record=0;
        try{
            Check(MsiVerifyPackage(path));
            Check(MsiOpenDatabase(path,IntPtr.Zero,out db));
            Check(MsiDatabaseOpenView(db,"SELECT `Data` FROM `_Streams` WHERE `Name`='files.cab'",out view));
            Check(MsiViewExecute(view,0)); Check(MsiViewFetch(view,out record));
            byte[] buffer=new byte[1024*1024];
            using(var output=File.Create(target))while(true){
                uint count=(uint)buffer.Length;
                Check(MsiRecordReadStream(record,1,buffer,ref count));
                if(count==0)break;
                output.Write(buffer,0,(int)count);
            }
        }finally{
            foreach(var h in new[]{record,view,db})if(h!=0)MsiCloseHandle(h);
        }
    }
}
'@
}
[CheckCab]::Extract($msi,"$work/files.cab")
expand.exe "$work/files.cab" '-F:*' $expanded *> "$work/expand.log"
if($LASTEXITCODE){throw (Get-Content "$work/expand.log" -Tail 4|Out-String)}
$wi=New-Object -ComObject WindowsInstaller.Installer
$db=$wi.OpenDatabase($msi,0)
function Read-Table([string]$name,[scriptblock]$process){
    $view=$db.OpenView('SELECT * FROM `'+$name+'`')
    $view.Execute()
    try{while($null -ne ($row=$view.Fetch())){& $process $row}}finally{$view.Close()}
}
$dirs=@{};$components=@{};$paths=@{};$props=@{};$shortcuts=@{}
Read-Table Property {param($r) $props[$r.StringData(1)]=$r.StringData(2)}
Read-Table Directory {param($r) $dirs[$r.StringData(1)]=@($r.StringData(2),$r.StringData(3).Split('|')[-1])}
Read-Table Component {param($r) $components[$r.StringData(1)]=$r.StringData(3)}
Read-Table Shortcut {param($r) $shortcuts[$r.StringData(2)]=$r.StringData(5)}
if($props.ProductVersion -ne $dirs.INSTALLDIR[1] -or $shortcuts.ProgramMenuFolder -ne '[INSTALLDIR]IRLMMO.Desktop.exe'){throw 'Invalid install version or shortcut.'}
$ui=@{};$dialogs=@{};$controls=@{};$buttons=@{};$bindings=@{};$conditions=@{}
Read-Table InstallUISequence {param($r) $ui[$r.StringData(1)]=$r.IntegerData(3)}
Read-Table InstallExecuteSequence {param($r)
    if($r.StringData(1) -like 'Setup*'){throw 'Setup dialogs must not run during silent installs.'}
}
Read-Table Dialog {param($r) $dialogs[$r.StringData(1)]=@{Style=$r.IntegerData(6);First=$r.StringData(8);Default=$r.StringData(9);Cancel=$r.StringData(10)}}
Read-Table Control {param($r) $controls[$r.StringData(1)+'.'+$r.StringData(2)]=@{Kind=$r.StringData(3);Style=$r.IntegerData(8);Text=$r.StringData(10)}}
Read-Table ControlEvent {param($r) $buttons[$r.StringData(1)+'.'+$r.StringData(2)]=$r.StringData(3)+':'+$r.StringData(4)}
Read-Table EventMapping {param($r) $bindings[$r.StringData(1)+'.'+$r.StringData(2)]=$r.StringData(3)+':'+$r.StringData(4)}
Read-Table ControlCondition {param($r) $conditions[$r.StringData(1)+'.'+$r.StringData(2)]=$r.StringData(3)+':'+$r.StringData(4)}
if($ui.CostFinalize -le 0 -or $ui.SetupProgress -le $ui.CostFinalize -or $ui.ExecuteAction -le $ui.SetupProgress -or
    ($dialogs.SetupProgress.Style -band 3) -ne 1 -or $controls['SetupProgress.Bar'].Kind -ne 'ProgressBar' -or
    $bindings['SetupProgress.Bar'] -ne 'SetProgress:Progress' -or $buttons['SetupProgress.Cancel'] -ne 'EndDialog:Exit'){
    throw 'Missing modeless progress bar, cancellation or install execution.'
}
foreach($result in @{SetupComplete=-1;SetupCancelled=-2;SetupFailed=-3}.GetEnumerator()){
    $id=$result.Key
    $dlg=$dialogs[$id]
    $button=$controls["$id.Close"]
    if($ui[$id] -ne $result.Value -or ($dlg.Style -band 3) -ne 3 -or $dlg.First -ne 'Close' -or
        $dlg.Default -ne 'Close' -or $dlg.Cancel -ne 'Close' -or $button.Kind -ne 'PushButton' -or
        ($button.Style -band 3) -ne 3 -or $buttons["$id.Close"] -ne 'EndDialog:Return' -or !$controls["$id.Result"].Text){
        throw "Incorrect setup outcome or dismiss button in $id."
    }
}
if($controls['SetupComplete.Close'].Text -ne 'Finish' -or $controls['SetupComplete.Result'].Text -notlike '*Start menu*' -or
    $conditions['SetupComplete.Result'] -ne 'Hide:REMOVE~="ALL" OR &Game=2' -or
    $conditions['SetupComplete.Removed'] -ne 'Show:REMOVE~="ALL" OR &Game=2'){throw 'Invalid install or removal result.'}
Write-Host 'PASS setup progress, execution, Finish, removal, cancellation and error dialog wiring.'
$root=[IO.Directory]::CreateDirectory("$work/Installed").FullName
Read-Table File {
    param($r)
    $relative=$r.StringData(3).Split('|')[-1]
    $dir=$components[$r.StringData(2)]
    while($dir -ne 'INSTALLDIR'){
        if(!$dir){throw "Missing directory for $relative"}
        $relative=Join-Path $dirs[$dir][1] $relative
        $dir=$dirs[$dir][0]
    }
    if($relative -match '\.\.|:|^\\' -or $paths.ContainsKey($relative)){throw 'Invalid installation path.'}
    $entry=Join-Path $expanded $r.StringData(1)
    if((Get-Item -LiteralPath $entry).Length -ne $r.IntegerData(4) -or (Get-FileHash -LiteralPath $entry).Hash -ne (Get-FileHash -LiteralPath "$source/$relative").Hash){throw "Payload mismatch $relative"}
    $paths[$relative]=$true
    $dest=Join-Path $root $relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    Copy-Item -LiteralPath $entry -Destination $dest
}
if($paths.Count -ne @(Get-ChildItem $source -File -Force -Recurse).Count -or $paths.Count -ne @(Get-ChildItem $expanded -File -Force -Recurse).Count){throw 'Incomplete MSI.'}
$p=Start-Process -FilePath "$root/IRLMMO.Desktop.exe" -WorkingDirectory $root -WindowStyle Hidden -ArgumentList '--update-boot-probe','--verify-bundle' -PassThru
if(!$p.WaitForExit(60000) -or $p.ExitCode -ne 0){throw 'Offline startup failed.'}
Write-Host "PASS MSI metadata, Start menu target, all $($paths.Count) file hashes, offline startup and packs."
