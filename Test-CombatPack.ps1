[CmdletBinding()]
param([Parameter(Mandatory)][string] $OutputDirectory,
      [string] $AndroidRoot = (Join-Path $PSScriptRoot '..\IRLMMO.Android'))

# Only inspect a locally built game assembly, never a downloaded DLL.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $OutputDirectory).Path
$pin = (Get-Content -LiteralPath (Join-Path $AndroidRoot 'config\combat-vfx.sha256') -Raw).Trim()
$dll = Join-Path $root 'IRLMMO.Desktop.dll'
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($dll))
$stream = $assembly.GetManifestResourceStream('combat-vfx.irlpak')
if (!$stream) { throw 'Missing combat pack in Windows assembly' }
try { $hash = (Get-FileHash -InputStream $stream).Hash }
finally { $stream.Dispose() }
if ($hash -ne $pin) { throw 'Embedded combat pack differs from reviewed Android pack' }
$hashes = @{}
$sizes = @{}
foreach ($sheet in (Get-ChildItem -LiteralPath (Join-Path $AndroidRoot 'app\src\main\assets\combat_vfx') -Recurse -File)) {
    $hashes[(Get-FileHash -LiteralPath $sheet.FullName).Hash] = $sheet.Name
    $sizes[$sheet.Length] = $true
}
foreach ($packName in 'avatar','pets','enemies','inventory','client') {
    $resource = $assembly.GetManifestResourceStream("$packName.sha256")
    if (!$resource) { throw "Missing $packName pin" }
    $reader = [IO.StreamReader]::new($resource)
    try { $expected = $reader.ReadToEnd().Trim() } finally { $reader.Dispose() }
    if ($packName -in 'enemies','inventory' -and $expected -ne (Get-Content -LiteralPath (Join-Path $AndroidRoot "config\$packName.sha256") -Raw).Trim()) {
        throw "Wrong shared pin for $packName"
    }
    if ((Get-FileHash -LiteralPath (Join-Path $root "Content\packs\$packName.irlpak")).Hash -ne $expected) {
        throw "Wrong $packName data pack"
    }
}
# 0.0.86's launcher requires both names. Neither path is read as configuration.
$empty=@((Join-Path $root 'client-settings.json'),(Join-Path $root 'Content/ui/Account.editor.json'))
foreach ($item in $empty) {
    if ([IO.File]::ReadAllText($item) -cne '{}') {throw "Expected an empty compatibility file at $item"}
}
foreach($file in (Get-ChildItem -LiteralPath (Join-Path $root 'Content') -Recurse -File -Filter '*.json')) {
    if ($file.FullName -ne [IO.Path]::GetFullPath($empty[1])) {throw "Unexpected loose client data $($file.FullName)"}
}
$pinStream=$assembly.GetManifestResourceStream("media.sha256")
if(!$pinStream){throw "Missing media pin"}
$pinReader=[IO.StreamReader]::new($pinStream)
try {$pin=$pinReader.ReadToEnd().Trim()} finally {$pinReader.Dispose()}
if ((Get-FileHash -LiteralPath (Join-Path $root 'Content/packs/media.index')).Hash -ne $pin) {throw "Wrong media index"}
foreach ($group in 'music','sounds','world','interiors','interface','crafting') {
    $archive=Join-Path $root "Content/packs/$group.irlpak"
    if((Get-FileHash -LiteralPath $archive).Hash -ne (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "Client/Content/packs/media/packs/$group.irlpak")).Hash){throw "Wrong $group archive"}
}
foreach ($dir in 'res','res-catalogue') {
    foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $AndroidRoot "app\src\main\$dir\drawable-nodpi") -File)) {
        $hashes[(Get-FileHash -LiteralPath $file.FullName).Hash]=$file.Name
        $sizes[$file.Length]=$true
    }
}
foreach ($dir in 'avatar','creatures\pets','creatures\enemies','creature-spine-frames') {
    foreach ($image in (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "Client\Content\$dir") -Recurse -File)) {
        if ($image.Extension -notin '.atlas','.png','.webp' -and !($image.Extension -eq '.json' -and $image.BaseName -eq $image.Directory.Name) -and $image.Name -ne 'fantasy_character.json') { continue }
        $hashes[(Get-FileHash -LiteralPath $image.FullName).Hash] = $image.Name
        $sizes[$image.Length] = $true
    }
}
foreach ($file in (Get-ChildItem -LiteralPath $root -Recurse -File)) {
    if ($file.FullName -match '[\\/]Content[\\/]' -and ($file.Extension -in '.png','.webp','.jpg','.jpeg','.wav','.ogg','.mp3','.pcm' -or $file.FullName -match '[\\/]Content[\\/](audio|art)[\\/]')) {
        throw "Unexpected unpacked media at $($file.FullName)"
    }
    if ($file.FullName -match '[\\/]Content[\\/](avatar|creature-spine-frames|creatures[\\/](pets|enemies))[\\/]' -and $file.Name -notin 'index.json','ASSET_NOTICE.txt') {
        throw "Unexpected loose actor data $($file.FullName)"
    }
    if ($file.FullName -match '[\\/]combat_vfx[\\/]' -or $file.Name -match '^combat-vfx\.(irlpak|sha256)$') {
        throw "Unexpected loose effect data $($file.FullName)"
    }
    if ($sizes.ContainsKey($file.Length) -and $hashes.ContainsKey((Get-FileHash -LiteralPath $file.FullName).Hash)) {
        throw "Unpacked game artwork at $($file.FullName)"
    }
}
Write-Output "Verified embedded combat pack $hash and the client data pack, four visual packs and six media packs with no loose images or audio in $root."
