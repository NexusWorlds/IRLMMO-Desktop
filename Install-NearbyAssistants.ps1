# Nearby assistant visuals for IRLMMO. Verified source anchors at a1ffdd188b33.
# Run on the GameServer machine. -CheckOnly makes no changes.
[CmdletBinding()]
param([string]$Root = 'D:\IRLMMO\IRLMMO.GameServer', [switch]$CheckOnly, [switch]$SkipDeploy)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path
$deploy = Join-Path $Root 'deploy'
$changes = @{}
$originals = @{}
$utf8 = New-Object System.Text.UTF8Encoding($false)
function Set-SourceFragment([string]$Path,[string]$Before,[string]$After) {
    if (!$originals.ContainsKey($Path)) {
        $originals[$Path] = [IO.File]::ReadAllText($Path)
        $changes[$Path] = $originals[$Path].Replace([string][char]13,'')
    }
    $s = $changes[$Path]
    $Before = $Before.Replace([string][char]13,'')
    $After = $After.Replace([string][char]13,'')
    if ($s.Contains($After)) { return }
    if (!$s.Contains($Before) -or $s.IndexOf($Before) -ne $s.LastIndexOf($Before)) {
        throw "Unexpected source in $Path. No files changed. Expected $Before"
    }
    $changes[$Path] = $s.Replace($Before,$After)
}
$contract = Join-Path $Root 'server\IRLMMO.Realtime\Contracts\PresenceContracts.cs'
$hub = Join-Path $Root 'server\IRLMMO.Realtime\Hubs\PresenceHub.cs'
Set-SourceFragment $contract '    string? GuildTag = null);' @'
    string? GuildTag = null,
    IReadOnlyList<NearbyAssistantDto>? PartyAssistants = null);

public sealed record NearbyAssistantDto(
    Guid CharacterId, string DisplayName, string CurrentClassId, int Level,
    string AssistantRoleKey, int AssistantFormationIndex,
    IRLMMO.Core.Gameplay.CharacterAvatarAppearance EffectiveAppearance);
'@
Set-SourceFragment $hub '    ILogger<PresenceHub> logger) : Hub' @'
    ILogger<PresenceHub> logger,
    Microsoft.Extensions.Caching.Memory.IMemoryCache? assistantCache = null) : Hub
'@
Set-SourceFragment $hub '        foreach (var connection in candidateConnections.Values)' @'
        Dictionary<Guid, IReadOnlyList<NearbyAssistantDto>>? appearedTeams = null;
        foreach (var connection in candidateConnections.Values)
'@
Set-SourceFragment $hub '                await Clients.Client(connection.ConnectionId).SendAsync("PlayerAppeared", new PlayerAppearedResponse(player, current.LastSeenAt));' @'
            {
                // Only after CanViewNearbyAsync. Resolve once for all eligible viewers.
                appearedTeams ??= await VisibleAssistantsAsync(new[] { subjectCharacterId });
                player = player with { PartyAssistants = appearedTeams.GetValueOrDefault(subjectCharacterId) };
                await Clients.Client(connection.ConnectionId).SendAsync("PlayerAppeared", new PlayerAppearedResponse(player, current.LastSeenAt));
            }
'@
Set-SourceFragment $hub '        var exactPlayers = visibleSnapshots.Select(PresenceContractMapper.ToNearbyPlayerDto).ToList();' @'
        var exactPlayers = visibleSnapshots.Select(PresenceContractMapper.ToNearbyPlayerDto).ToList();
        var visibleIds = exactPlayers.Select(p => Guid.TryParse(p.CharacterId, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty).Distinct().ToArray();
        var teams = await VisibleAssistantsAsync(visibleIds);
        for (int i = 0; i < exactPlayers.Count; i++)
        {
            if (Guid.TryParse(exactPlayers[i].CharacterId, out var owner) && teams.TryGetValue(owner, out var team))
                exactPlayers[i] = exactPlayers[i] with { PartyAssistants = team };
        }
'@
Set-SourceFragment $hub '    private async Task SendNearbyStateAsync(CharacterPresenceSnapshot origin, double radiusMeters)' @'
    // Missing means no roster update. An explicit empty list clears a former team.
    // Never send user IDs, contract details, party IDs, positions or vitals.
    private async Task<Dictionary<Guid, IReadOnlyList<NearbyAssistantDto>>> VisibleAssistantsAsync(Guid[] owners)
    {
        var result = new Dictionary<Guid, IReadOnlyList<NearbyAssistantDto>>();
        if (owners.Length == 0 || assistantCache is null) return result;
        var ct = Context.ConnectionAborted;
        try
        {
            var rows = await (from a in db.PartyAssistants.AsNoTracking()
                              join party in db.Parties.AsNoTracking() on a.PartyId equals party.Id
                              where party.Status == PartyStatus.Active && owners.Contains(a.SummonerCharacterId)
                              orderby a.JoinedAt, a.Id
                              select a).ToListAsync(ct);
            var resolver = new IRLMMO.Infrastructure.Party.PartyAssistantAppearanceResolver(db, assistantCache);
            foreach (var owner in owners) result[owner] = Array.Empty<NearbyAssistantDto>();
            foreach (var group in rows.GroupBy(a => a.SummonerCharacterId))
            {
                var team = new List<NearbyAssistantDto>();
                foreach (var a in group.Take(4))
                    team.Add(new NearbyAssistantDto(a.Id, a.DisplayName, a.ClassId, a.Level,
                        a.AssistantRoleKey, team.Count + 1, await resolver.ResolveAsync(a, ct)));
                result[group.Key] = team;
            }
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(error, "Nearby assistant visuals unavailable for this roster.");
            result.Clear();
        }
        return result;
    }

    private async Task SendNearbyStateAsync(CharacterPresenceSnapshot origin, double radiusMeters)
'@
$pending = @($changes.Keys | Where-Object { $changes[$_] -cne $originals[$_].Replace([string][char]13,'') })
Write-Host "Source checks passed. Files to change = $($pending.Count)"
if ($CheckOnly) { return }
if (!$SkipDeploy) {
    Get-Command docker -ErrorAction Stop | Out-Null
    if (!(Test-Path -LiteralPath $deploy -PathType Container)) { throw "Missing $deploy" }
}
$backup = Join-Path (Split-Path -Parent $Root) ('NearbyAssistants-backup-' + [Guid]::NewGuid().ToString('N'))
if ($pending.Count) {
    New-Item -ItemType Directory -Path $backup | Out-Null
    foreach ($path in $pending) { Copy-Item -LiteralPath $path -Destination $backup }
    Write-Host "Backups in $backup"
}
try {
    foreach ($path in $pending) {
        $text = $changes[$path]
        if ($originals[$path].Contains([string][char]13)) {
            $text = $text.Replace([string][char]10,[string][char]13+[char]10)
        }
        [IO.File]::WriteAllText($path,$text,$utf8)
    }
    if ($SkipDeploy) { Write-Host "Source ready. Deployment skipped."; return }
    Push-Location -LiteralPath $deploy
    try {
        docker compose build irlmmo-api
        if ($LASTEXITCODE -ne 0) { throw "API build failed." }
    } finally { Pop-Location }
} catch {
    foreach ($path in $pending) { Copy-Item -LiteralPath (Join-Path $backup (Split-Path -Leaf $path)) -Destination $path -Force }
    throw
}
Push-Location -LiteralPath $deploy
try {
    docker compose up -d --no-deps irlmmo-api
    if ($LASTEXITCODE -ne 0) { throw 'API restart failed. Inspect docker compose logs --tail 100 irlmmo-api' }
    for ($i = 0; $i -lt 60; $i++) {
        try {
            $response = Invoke-WebRequest -UseBasicParsing -Uri 'http://127.0.0.1:5080/health/ready' -TimeoutSec 4
            if ($response.StatusCode -eq 200) { Write-Host 'GameServer API is ready.'; return }
        } catch { }
        Start-Sleep -Seconds 2
    }
    throw 'Readiness timed out. Inspect docker compose logs --tail 100 irlmmo-api'
} finally { Pop-Location }
