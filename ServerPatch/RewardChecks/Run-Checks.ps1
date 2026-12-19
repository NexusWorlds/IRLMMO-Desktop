#Requires -Version 5.1
[CmdletBinding()]
param([string]$Root = 'D:\IRLMMO\IRLMMO.GameServer', [switch]$NoRestore)
$ErrorActionPreference = 'Stop'
$targets = Join-Path $PSScriptRoot 'RewardChecks.targets'
$project = Join-Path $Root 'server\IRLMMO.Tests\IRLMMO.Tests.csproj'
$init = Join-Path $Root 'deploy\postgres\init'
$wanted = @('SimultaneousQuestClaimsGrantOnce','InterruptedQuestCanBeRetried',
    'SimultaneousTransfersShareOneReceipt','InterruptedTransferCanBeRetried','InsufficientGoldLeavesBothBagsIntact')
$previous = $env:IRLMMO_TEST_POSTGRES_CONNECTION
$previousPassword = $env:POSTGRES_PASSWORD
$run = [guid]::NewGuid().ToString('N')
$folder = Join-Path $PSScriptRoot "Results-$run"
$container = "irlmmo-checks-$run"
$started = $false
$failed = $false
$pushed = $false
try {
    $null = Get-Command docker,dotnet -CommandType Application
    foreach ($file in $project,$targets,(Join-Path $PSScriptRoot 'RewardTransferChecks.cs'),(Join-Path $init '001_phase_0_2_init.sql')) {
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $file" }
    }
    $null = New-Item -ItemType Directory -Path $folder
    Push-Location -LiteralPath $Root
    $pushed = $true
    # Ignore any inherited test DB. The only connection for this run is to the
    # random loopback port published by our own disposable PostGIS container.
    $env:IRLMMO_TEST_POSTGRES_CONNECTION = $null
    $db = 'reward_checks'
    $user = 'reward_runner'
    $env:POSTGRES_PASSWORD = [guid]::NewGuid().ToString('N')
    Write-Host 'Starting a disposable test database. The running game stays online.'
    $id = & docker run --detach --rm --name $container --tmpfs '/var/lib/postgresql/data:rw' --env "POSTGRES_DB=$db" --env "POSTGRES_USER=$user" --env POSTGRES_PASSWORD --publish '127.0.0.1::5432' --mount "type=bind,source=$init,target=/docker-entrypoint-initdb.d,readonly" 'postgis/postgis:16-3.4'
    if ($LASTEXITCODE -ne 0) { throw 'Docker could not start the PostGIS test container.' }
    $started = $true
    $endpoint = & docker port $container 5432/tcp
    if ($LASTEXITCODE -ne 0 -or @($endpoint).Count -ne 1 -or $endpoint -notmatch '^127\.0\.0\.1:(\d+)$') {
        throw 'No unique local test port. Stopped before running the tests.'
    }
    $port = [int]$Matches[1]
    $ready = $false
    for ($i=0; $i -lt 90; $i++) {
        # TCP becomes available after the image finishes the init scripts.
        & docker exec $container pg_isready -q -h 127.0.0.1 -U $user -d $db
        if ($LASTEXITCODE -eq 0) { $ready = $true; break }
        Start-Sleep -Seconds 1
    }
    if (!$ready) { throw 'The temporary database did not finish initialization.' }
    $env:IRLMMO_TEST_POSTGRES_CONNECTION = "Host=127.0.0.1;Port=$port;Database=$db;Username=$user;Password=$env:POSTGRES_PASSWORD;Pooling=false;Timeout=15;Command Timeout=60"
    $env:POSTGRES_PASSWORD = $previousPassword
    $filter = (@('RewardTransferChecks','ObjectiveClaimServiceTests','Phase51AAtomicInventoryGoldAuthorityTests',
        'Phase78APostgreSqlConcurrencyTests','Phase78BPostgreSqlTradeConcurrencyTests','Phase78BTradeTransactionReplayHardeningTests',
        'WorldBossVictoryRewardsTests','CombatLootDeliveryTests','CombatLootMailTests','GroupLootOfferTests',
        'Phase64AccountWideHomeStorageTests') | ForEach-Object { "FullyQualifiedName~IRLMMO.Tests.$_" }) -join '|'
    Write-Host 'Running reward, inventory, storage, loot and trade checks.'
    $restoreArgs = @()
    if ($NoRestore) { $restoreArgs += '--no-restore' }
    & dotnet test $project @restoreArgs -c Release "-p:CustomAfterMicrosoftCommonTargets=$targets" --filter $filter --results-directory $folder --logger 'trx;LogFileName=checks.trx' --logger 'console;verbosity=normal'
    $status = $LASTEXITCODE
    $trx = Join-Path $folder 'checks.trx'
    if (!(Test-Path -LiteralPath $trx -PathType Leaf)) { throw 'No test results produced. Check the first build error above.' }
    [xml]$report = [IO.File]::ReadAllText($trx)
    $results = @($report.TestRun.Results.UnitTestResult)
    $summary = @("Total $($results.Count), passed $(@($results | Where-Object outcome -eq 'Passed').Count)")
    foreach ($name in $wanted) {
        $found = @($results | Where-Object { $_.testName -eq "IRLMMO.Tests.RewardTransferChecks.$name" -or $_.testName -eq $name })
        if ($found.Count -ne 1 -or $found[0].outcome -ne 'Passed') {
            $summary += "CHECK $name (missing, skipped or failed)"
            $failed = $true
        } else { $summary += "PASS $name" }
    }
    foreach ($result in $results) {
        if ($result.outcome -ne 'Passed') {
            $failed = $true
            $summary += "$($result.outcome) $($result.testName)"
        }
    }
    if ($status -ne 0) { $failed = $true; $summary += "dotnet test exited with code $status" }
    $summary | Set-Content -LiteralPath (Join-Path $folder 'Summary.txt') -Encoding UTF8
    $summary | ForEach-Object { Write-Host $_ }
    Write-Host "Results in $folder"
} catch {
    $failed = $true
    Write-Host $_.Exception.Message -ForegroundColor Red
} finally {
    $env:IRLMMO_TEST_POSTGRES_CONNECTION = $previous
    $env:POSTGRES_PASSWORD = $previousPassword
    if ($started) {
        try {
            & docker rm -f $container | Out-Null
            if ($LASTEXITCODE -ne 0) { throw 'Cleanup failed' }
        } catch {
            $failed = $true
            Write-Host "Check temporary container $container in Docker Desktop." -ForegroundColor Yellow
        }
    }
    if ($pushed) { Pop-Location }
}
if ($failed) { exit 1 }
Write-Host 'All checks passed. No game services or live data were changed.' -ForegroundColor Green
exit 0
