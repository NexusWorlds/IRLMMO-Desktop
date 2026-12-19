#Requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,[Parameter(Mandatory)][string]$Map)
$ErrorActionPreference='Stop'
$expected=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($line in [IO.File]::ReadLines((Resolve-Path -LiteralPath $Map).Path)){
    $id=($line -split "`t",2)[0]
    if($id -cnotmatch '^m[A-F0-9]{14}$' -or !$expected.Add($id)){throw 'Malformed release method map.'}
}
if(!$expected.Count){throw 'Empty release method map.'}
$count=$expected.Count
$ClientDirectory=(Resolve-Path -LiteralPath $ClientDirectory).Path
$stream=[IO.File]::OpenRead((Join-Path $ClientDirectory 'IRLMMO.Desktop.dll'))
try {
    $pe=[System.Reflection.PortableExecutable.PEReader]::new($stream)
    try {
        $meta=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        foreach($handle in $meta.MethodDefinitions){
            $method=$meta.GetMethodDefinition($handle)
            $null=$expected.Remove($meta.GetString($method.Name))
        }
    } finally {$pe.Dispose()}
} finally {$stream.Dispose()}
if($expected.Count){throw "Published assembly is missing $($expected.Count) protected methods. Do not sign."}
if(Get-ChildItem -LiteralPath $ClientDirectory -Recurse -File | Where-Object { $_.Extension -in '.tsv','.pdb','.cs','.map' -or $_.Name -like 'ReleaseNames*' }){
    throw 'Private release files found in client distribution.'
}
Write-Host "Verified $count protected methods in the published DLL. No private map, source, symbols or build tool in the distribution."
