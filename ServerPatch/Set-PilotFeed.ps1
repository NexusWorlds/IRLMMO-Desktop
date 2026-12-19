#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$ServerRoot = 'D:\IRLMMO\IRLMMO.GameServer',
    [switch]$Rollback,
    [ValidateRange(1,65535)][int]$Port = 5080,
    [switch]$Verify
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path -LiteralPath $ServerRoot).Path
$module = Join-Path $repo 'server\IRLMMO.Api\Startup\ClientVersions.cs'
if (!(Test-Path -LiteralPath $module) -or !(Select-String -LiteralPath $module -SimpleMatch -Pattern '/content/staging/{platform}/manifest.json' -Quiet)) {
    throw 'Install and test the 082 staging route first.'
}
$root = Join-Path (Split-Path -Parent $repo) 'IRLMMO.DesktopReleases'
$mode = if ($Rollback) { 'rollback' } else { 'active' }
$source = Join-Path $PSScriptRoot 'Feed'
$files = @(Get-ChildItem -LiteralPath (Join-Path $source 'packs') -File)
if ($files.Count -ne 1 -or $files[0].Name -cnotmatch '^[0-9A-F]{64}\.irlpak$') { throw 'Expected one test pack.' }
$pack = $files[0]
function Digest([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
if ((Digest $pack.FullName) -cne $pack.BaseName) { throw 'Damaged test pack.' }
$actions = @()
if (!$Rollback) {
    $actions += [pscustomobject]@{ From=$pack.FullName; To="packs\$($pack.Name)"; Url="/content/packs/$($pack.Name)" }
    if ($Verify) {
        $actions += [pscustomobject]@{ From=$pack.FullName; To="packs\$($pack.Name)"; Url="/desktop/packs/$($pack.Name)" }
    }
}
foreach ($platform in 'android','windows') {
    $manifest = Join-Path $source "$mode\$platform.json"
    $json = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    $info = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($json.payload)) | ConvertFrom-Json
    if ($Rollback -and $null -ne $info.effects) { throw 'Wrong rollback payload.' }
    if (!$Rollback -and ($info.effects.sha256 -cne $pack.BaseName -or $info.effects.bytes -ne $pack.Length)) { throw 'Pack metadata mismatch.' }
    $activeHash = Digest (Join-Path $source "active\$platform.json")
    $rollbackHash = Digest (Join-Path $source "rollback\$platform.json")
    $target = Join-Path $root "staging\$platform.json"
    if ((Test-Path -LiteralPath $target) -and (Digest $target) -notin @($activeHash,$rollbackHash)) {
        throw "Foreign staging manifest at $target. No files were replaced."
    }
    $actions += [pscustomobject]@{ From=$manifest; To="staging\$platform.json"; Url="/content/staging/$platform/manifest.json" }
}
foreach ($item in $actions) {
    $expected = Digest $item.From
    if ($Verify) {
        $url = 'http://127.0.0.1:' + $Port + $item.Url
        $response = Invoke-WebRequest -UseBasicParsing -Uri $url -MaximumRedirection 0 -TimeoutSec 30
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            $actual = [BitConverter]::ToString($sha.ComputeHash($response.RawContentStream.ToArray())).Replace('-','')
        } finally { $sha.Dispose() }
        if ($actual -cne $expected) { throw "Incorrect file from $url" }
        Write-Host "Verified $url"
        continue
    }
    $dest = Join-Path $root $item.To
    $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $dest))
    if ((Test-Path -LiteralPath $dest) -and (Digest $dest) -ceq $expected) { continue }
    $tmp = $dest + '.' + [guid]::NewGuid().ToString('N') + '.part'
    try {
        [IO.File]::Copy($item.From,$tmp)
        if ((Digest $tmp) -cne $expected) { throw 'Staged file mismatch.' }
        if ([IO.File]::Exists($dest)) {
            $backup = $tmp + '.old'
            [IO.File]::Replace($tmp,$dest,$backup)
            [IO.File]::Delete($backup)
        } else { [IO.File]::Move($tmp,$dest) }
    } finally { [IO.File]::Delete($tmp) }
}
if ($Verify) { Write-Host "Local API matches the $mode feed." }
else { Write-Host "Pilot feed is $mode. Normal feeds and minimum versions unchanged. No services restarted." }
