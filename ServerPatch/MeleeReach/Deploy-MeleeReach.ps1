[CmdletBinding()]
param([string]$Root = 'D:\IRLMMO\IRLMMO.GameServer')
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Join-Path $Root 'deploy')
try {
    $options = @('compose','--env-file','.env')
    if (Test-Path -LiteralPath '..\..\discord-private.env' -PathType Leaf) {
        $options += @('--env-file','..\..\discord-private.env')
    } else { throw 'Expected discord-private.env beside the GameServer folder. Deployment stopped to preserve Discord linking.' }
    docker @options build irlmmo-api
    if ($LASTEXITCODE -ne 0) { throw 'Docker build failed. The running API has not been restarted.' }
    docker @options up -d --no-deps irlmmo-api
    if ($LASTEXITCODE -ne 0) { throw 'API restart failed. Check the Docker output.' }
    for ($i = 0; $i -lt 60; $i++) {
        try {
            $response = Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:5080/health/ready' -TimeoutSec 4
            if ($response.StatusCode -eq 200) { Write-Host 'GameServer API is ready.'; return }
        } catch { }
        Start-Sleep -Seconds 2
    }
    throw 'Readiness timed out. Inspect docker compose logs --tail 100 irlmmo-api.'
} finally { Pop-Location }
