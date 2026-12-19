# Run from a development checkout with Node, JDK 17+ and the Android Gradle cache.
param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\..\artifacts\asset-audit'))
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$cache = if ($env:GRADLE_USER_HOME) { $env:GRADLE_USER_HOME } else { Join-Path $env:USERPROFILE '.gradle' }
function Find-AuditLibrary([string]$relative) {
    $folder = Join-Path $cache "caches\modules-2\files-2.1\$relative"
    $jar = Get-ChildItem $folder -File -Recurse -Filter '*.jar' | Where-Object Name -NotMatch 'sources|javadoc' |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (!$jar) { throw "Missing Gradle dependency $relative" }
    return $jar.FullName
}
Push-Location $root
try {
    $bundles = @('IRLMMO.Android/app/release/app-release.aab','IRLMMO.Android/app/build/outputs/bundle/release/app-release.aab') |
        Where-Object {Test-Path -LiteralPath $_}
    $report = Join-Path $out 'bundles.tsv'
    if ($bundles) {
        $proto = Find-AuditLibrary 'com.android.tools.build\aapt2-proto'
        $protobuf = Find-AuditLibrary 'com.google.protobuf\protobuf-java'
        & java -cp "$proto;$protobuf" (Join-Path $PSScriptRoot 'BundleInventory.java') $report @bundles
        if ($LASTEXITCODE -ne 0) { throw 'AAB inspection failed.' }
    } else { Set-Content -LiteralPath $report -Value "bundle" -Encoding utf8 }
    $release = Join-Path $root 'IRLMMO.Desktop/Client/bin/Release/net9.0-windows'
    if (Test-Path (Join-Path $release 'IRLMMO.Desktop.dll')) {
        & (Join-Path $root 'IRLMMO.Desktop/Test-CombatPack.ps1') -OutputDirectory $release
    }
    & node (Join-Path $PSScriptRoot 'Inventory.cjs') $out
    if ($LASTEXITCODE -ne 0) { throw 'Asset inventory failed.' }
} finally { Pop-Location }
