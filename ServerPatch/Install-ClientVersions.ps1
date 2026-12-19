param(
    [string]$ServerRoot = 'D:\IRLMMO\IRLMMO.GameServer',
    [switch]$CheckOnly,
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $ServerRoot).Path
$program = Join-Path $root 'server\IRLMMO.Api\Program.cs'
$module = Join-Path $root 'server\IRLMMO.Api\Startup\ClientVersions.cs'
$compose = Join-Path $root 'deploy\docker-compose.yml'
$source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ClientVersions.cs'))
$encoding = New-Object System.Text.UTF8Encoding($false)
$api = [IO.File]::ReadAllText($program)
$services = [IO.File]::ReadAllText($compose)
$mount = '      - ../../IRLMMO.DesktopReleases:/srv/irlmmo-desktop:ro'
$wire = 'app.UseClientVersions();'
$anchor = 'app.UseCors("ConfiguredPortalCors");'
if (-not $api.Contains('using IRLMMO.Api.Startup;') -or $api.Split([string[]]@($anchor),[StringSplitOptions]::None).Length -ne 2) {
    throw 'Unexpected API startup file. No changes were made.'
}
if ((Test-Path -LiteralPath $module) -and [IO.File]::ReadAllText($module).Trim().Replace("`r","") -ne $source.Trim().Replace("`r","")) {
    # Permit only the reviewed 077, 080, 081 and 082 modules, including a CRLF checkout. Preserve local edits.
    $before = [IO.File]::ReadAllText($module).Trim().Replace("`r","")
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($sha.ComputeHash($encoding.GetBytes($before))).Replace('-','') }
    finally { $sha.Dispose() }
    if ($digest -ne '6C7EF0BE73C16271C0FD53769941AB227DD61CF60BF10C9D5402B18ED42F9128' -and $digest -ne 'A3BB2AE74F27866C11AA0992618DCE85B732E9B52D7113DE2A63B2ECB0AE971E' -and $digest -ne '51E55D8D988B425C6B506C763FFDB82EE059FEE4FF405DEF00B8C7C99BF7E36C' -and $digest -ne 'B743E9DF07279478C281FF995291E5E41FA65BD766190DF80E290D5710D69634') {
        throw 'A different ClientVersions.cs already exists. Review it before applying this patch.'
    }
}
if (!$api.Contains($wire)) {
    $newline = if ($api.Contains("`r`n")) { "`r`n" } else { "`n" }
    $api = $api.Replace($anchor, $anchor + $newline + $wire)
}
if (!$services.Contains($mount)) {
    $match = [regex]::Match($services, '(?ms)^  irlmmo-api:\r?\n.*?(?=^  [a-zA-Z0-9_-]+:|\z)')
    $block = $match.Value
    if (!$match.Success -or $block.Contains('    volumes:') -or !$block.Contains('    ports:')) {
        throw 'Unexpected API compose service. Check the existing volumes and ports before installing.'
    }
    $newline = if ($services.Contains("`r`n")) { "`r`n" } else { "`n" }
    $services = $services.Replace($block, $block.Replace('    ports:', '    volumes:' + $newline + $mount + $newline + '    ports:'))
}
foreach ($item in @($source, $api)) {
    $lf = $item.Replace("`r`n","`n")
    if ($lf.TrimEnd().Split("`n").Length -gt 700 -or $encoding.GetByteCount($lf) -gt 50000) {
        throw 'Server source budget exceeded. No changes made.'
    }
}
if ($CheckOnly) { Write-Host 'Client version patch fits the server source.'; return }
$null = [IO.Directory]::CreateDirectory((Split-Path -Parent $module))
$null = [IO.Directory]::CreateDirectory((Join-Path (Split-Path -Parent $root) 'IRLMMO.DesktopReleases\releases'))
$null = [IO.Directory]::CreateDirectory((Join-Path (Split-Path -Parent $root) 'IRLMMO.DesktopReleases\packs'))
[IO.File]::WriteAllText($module, $source, $encoding)
[IO.File]::WriteAllText($program, $api, $encoding)
[IO.File]::WriteAllText($compose, $services, $encoding)
Write-Host 'Source installed. No version floors changed. The running server was not touched.'
if ($Test) {
    Push-Location $root
    try {
        dotnet test server\IRLMMO.Tests\IRLMMO.Tests.csproj -c Release
        if ($LASTEXITCODE -ne 0) { throw 'Server tests failed. Do not deploy.' }
        dotnet build server\IRLMMO.Api\IRLMMO.Api.csproj -c Release
        if ($LASTEXITCODE -ne 0) { throw 'API build failed. Do not deploy.' }
    } finally { Pop-Location }
}
