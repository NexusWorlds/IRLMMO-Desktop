#Requires -Version 5.1
[CmdletBinding()]
param([string]$Root = 'D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference = 'Stop'
$minimum = [version]'10.0.16'
$run = [guid]::NewGuid().ToString('N')
$backup = Join-Path $PSScriptRoot "Backup-$run"
$changes = @()
$written = @()
$success = $false
$inRepo = $false

function Get-ProjectPath([string]$Name) {
    Join-Path $Root "server\IRLMMO.$Name\IRLMMO.$Name.csproj"
}

function Get-UpdatePlan([string]$Name, [string[]]$Required, [string[]]$Pins = @()) {
    $path = Get-ProjectPath $Name
    $original = [IO.File]::ReadAllBytes($path)
    $bom = $original.Length -ge 3 -and $original[0] -eq 239 -and $original[1] -eq 187 -and $original[2] -eq 191
    $encoding = [Text.UTF8Encoding]::new($bom, $true)
    $before = $encoding.GetString($original).TrimStart([char]0xfeff)
    $after = $before
    $xml = [xml]$before
    if ($xml.Project.PropertyGroup.TargetFramework -ne 'net10.0') { throw "Unexpected target in $path" }
    $nl = if ($before.Contains("`r`n")) { "`r`n" } else { "`n" }
    $extra = @()
    foreach ($key in ($Required + $Pins)) {
        $refs = @($xml.SelectNodes("//PackageReference[@Include='$key' or @Update='$key']"))
        if ($refs.Count -eq 0 -and $Pins -contains $key) {
            $extra += '    <PackageReference Include="' + $key + '" Version="' + $minimum + '" />'
            continue
        }
        if ($refs.Count -ne 1 -or $refs[0].Condition -or $refs[0].ParentNode.Condition) {
            throw "Expected one unconditional reference to $key in $path"
        }
        $old = $refs[0].GetAttribute('Version')
        if ($old -notmatch '^10\.0\.\d+$') { throw "Unexpected version for $key in $path" }
        if ([version]$old -ge $minimum) { continue }
        $prefix = '<PackageReference Include="' + $key + '" Version="'
        $match = $prefix + $old + '"'
        if ([regex]::Matches($after, [regex]::Escape($match)).Count -ne 1) { throw "Review $key in $path" }
        $after = $after.Replace($match, ($prefix + $minimum + '"'))
    }
    if ($extra.Count) {
        $block = (@('  <ItemGroup>') + $extra + @('  </ItemGroup>', '')) -join $nl
        $after = $after.Insert($after.LastIndexOf('</Project>'), $block)
    }
    if ($after -ceq $before) { return }
    $null = [xml]$after
    [pscustomobject]@{ Path=$path; Original=$original; Updated=$after; Encoding=$encoding
        Copy=(Join-Path $backup ([IO.Path]::GetFileName($path))) }
}

function Write-ProjectFile($Change, [bool]$Undo) {
    $temp = "$($Change.Path).$run.tmp"
    try {
        if ($Undo) { [IO.File]::WriteAllBytes($temp, $Change.Original) }
        else { [IO.File]::WriteAllText($temp, $Change.Updated, $Change.Encoding) }
        $expected = if ($Undo) { $Change.Updated } else { $Change.Encoding.GetString($Change.Original).TrimStart([char]0xfeff) }
        if ([IO.File]::ReadAllText($Change.Path) -cne $expected) {
            throw "Concurrent edit. Check $($Change.Path) and its backup in $backup."
        }
        [IO.File]::Replace($temp, $Change.Path, [NullString]::Value)
    } finally {
        if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
    }
}

function Invoke-AuditedRestore([string]$Name) {
    $path = Get-ProjectPath $Name
    Write-Host "Auditing IRLMMO.$Name and all dependencies..."
    $lines = & dotnet restore $path --force --no-http-cache -p:NuGetAudit=true -p:NuGetAuditMode=all -p:NuGetAuditLevel=moderate -p:Configuration=Release |
        ForEach-Object { Write-Host $_; $_ }
    if ($LASTEXITCODE -ne 0) { throw "Restore failed for $Name." }
    if ($lines -match '\bNU(190[02345]|1801|1605)\b') {
        throw "Unresolved vulnerability, downgrade or unavailable audit source for $Name. See warnings above."
    }
}

function Test-ResolvedPackages([string]$Name, [string[]]$Expected) {
    $path = Join-Path (Split-Path (Get-ProjectPath $Name)) 'obj\project.assets.json'
    $json = [IO.File]::ReadAllText($path) | ConvertFrom-Json
    $packages = @($json.libraries.PSObject.Properties.Name)
    foreach ($key in $Expected) {
        $resolved = @($packages | Where-Object { $_.StartsWith("$key/", [StringComparison]::OrdinalIgnoreCase) })
        if ($resolved.Count -ne 1 -or $resolved[0] -notmatch '/(10\.0\.\d+)$' -or [version]$Matches[1] -lt $minimum) {
            throw "Could not verify $key >= $minimum in IRLMMO.$Name."
        }
    }
    Write-Host "Verified $($Expected.Count) package versions in IRLMMO.$Name."
}

try {
    $Root = (Resolve-Path -LiteralPath $Root).Path
    $null = Get-Command dotnet,docker -CommandType Application
    foreach ($name in 'Tests','Api','Infrastructure','Realtime','Worker','Admin','Core') {
        if (!(Test-Path -LiteralPath (Get-ProjectPath $name) -PathType Leaf)) { throw "Missing IRLMMO.$name project." }
    }
    Push-Location -LiteralPath $Root
    $inRepo = $true
    $shared = @('Microsoft.AspNetCore.Identity.EntityFrameworkCore','Microsoft.AspNetCore.DataProtection.EntityFrameworkCore','Microsoft.EntityFrameworkCore')
    $pins = @('Microsoft.Bcl.Cryptography','System.Security.Cryptography.Pkcs')
    $api = @('Microsoft.AspNetCore.Authentication.JwtBearer','Microsoft.EntityFrameworkCore.Design')
    $tests = @('Microsoft.EntityFrameworkCore.InMemory')
    $testPins = @('Microsoft.Extensions.Identity.Core','System.Security.Cryptography.Xml')
    $changes = @(
        Get-UpdatePlan Infrastructure $shared $pins
        Get-UpdatePlan Api $api
        Get-UpdatePlan Tests $tests $testPins
    )
    if ($changes.Count) {
        $null = New-Item -ItemType Directory -Path $backup
        foreach ($change in $changes) { [IO.File]::WriteAllBytes($change.Copy, $change.Original) }
        Write-Host "Original project files saved in $backup"
        foreach ($change in $changes) {
            Write-ProjectFile $change $false
            $written += $change
            Write-Host "Updated $($change.Path)"
        }
    } else { Write-Host 'Project references already up to date.' }

    # Tests references Api and Realtime. Worker and Admin are separate roots.
    foreach ($name in 'Admin','Worker','Tests') { Invoke-AuditedRestore $name }
    foreach ($name in 'Infrastructure','Realtime','Worker') { Test-ResolvedPackages $name ($shared + $pins) }
    Test-ResolvedPackages Api ($shared + $pins + $api)
    Test-ResolvedPackages Tests ($shared + $pins + $tests + $testPins)
    foreach ($name in 'Admin','Worker') {
        & dotnet build (Get-ProjectPath $name) -c Release --no-restore
        if ($LASTEXITCODE -ne 0) { throw "Build failed for $name." }
    }
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'Run-Checks.ps1') -Root $Root -NoRestore
    if ($LASTEXITCODE -ne 0) { throw 'Reward and transfer checks incomplete.' }
    $success = $true
} catch {
    Write-Host $_.Exception.Message -ForegroundColor Red
} finally {
    if (!$success) {
        foreach ($change in $written) {
            try {
                Write-ProjectFile $change $true
                Write-Host "Restored $($change.Path)"
            } catch {
                Write-Host "Manual review needed. Backup in $backup. $($_.Exception.Message)" -ForegroundColor Red
            }
        }
    }
    if ($inRepo) { Pop-Location }
}
if (!$success) { exit 1 }
Write-Host 'Source update, package checks and selected tests passed. No services were restarted.' -ForegroundColor Green
Write-Host 'Deployment still required. Rebuild with refreshed .NET 10 images and verify the running runtimes.'
exit 0
