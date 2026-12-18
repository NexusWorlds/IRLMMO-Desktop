# Procedural dungeon level choice for IRLMMO. Verified source anchors at a1ffdd188b33.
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
$before = @'
public sealed record DungeonEntranceActivationRequest(Guid ClientActionId);
'@
$after = @'
public sealed record DungeonEntranceActivationRequest(Guid ClientActionId, bool ScaleToLeader = false);
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Contracts\DungeonEntranceAdmissionContracts.cs') $before $after
$before = @'
    int MaximumHumanPlayers);
'@
$after = @'
    int MaximumHumanPlayers,
    bool SupportsLevelScaling = true);
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Contracts\DungeonEntranceAdmissionContracts.cs') $before $after
$before = @'
            dungeonThemedLayoutPublicationId,
            request.ClientActionId,
            cancellationToken);
'@
$after = @'
            dungeonThemedLayoutPublicationId,
            request.ClientActionId,
            cancellationToken,
            scaleToLeader: request.ScaleToLeader);
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\AuthenticatedGameWorldEndpoints.Dungeons.cs') $before $after
$before = @'
    public Guid InitiatedByCharacterId { get; set; }
    public Guid ClientActionId { get; set; }
'@
$after = @'
    public Guid InitiatedByCharacterId { get; set; }
    public Guid ClientActionId { get; set; }
    // Null retains normal creature projection for legacy and unscaled admissions.
    public int? ScaledLevel { get; set; }
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Core\Entities\DungeonAdmissionEntity.cs') $before $after
$before = @'
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.InitiatedByUserId).HasColumnName("initiated_by_user_id");
'@
$after = @'
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.InitiatedByUserId).HasColumnName("initiated_by_user_id");
            entity.Property(x => x.ScaledLevel).HasColumnName("scaled_level");
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Infrastructure\Data\Configurations\DungeonAdmissionModelConfiguration.cs') $before $after
$before = @'
        Phase1326ADungeonCompletionFatigueSettlementMigration.Definition,
'@
$after = @'
        Phase1326ADungeonCompletionFatigueSettlementMigration.Definition,
        new DatabaseMigrationDefinition(
            "20261217_procedural_dungeon_leader_level",
            "Optional leader class level locked per procedural dungeon admission",
            "ALTER TABLE dungeon_admissions ADD COLUMN IF NOT EXISTS scaled_level integer NULL;"),
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Infrastructure\Data\Migrations\DatabaseMigrationRunner.cs') $before $after
$before = @'
    public async Task<DungeonEntranceAdmissionOperationResult<DungeonAdmissionView>> ActivateAsync(
        AuthenticatedCharacterContext context,
        Guid dungeonThemedLayoutPublicationId,
        Guid clientActionId,
        CancellationToken cancellationToken = default)
'@
$after = @'
    public async Task<DungeonEntranceAdmissionOperationResult<DungeonAdmissionView>> ActivateAsync(
        AuthenticatedCharacterContext context,
        Guid dungeonThemedLayoutPublicationId,
        Guid clientActionId,
        CancellationToken cancellationToken = default,
        bool scaleToLeader = false)
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Infrastructure\Dungeons\DungeonEntranceAdmissionAuthority.cs') $before $after
$before = @'
            var now = timeProvider.GetUtcNow();
            var admission = new DungeonAdmissionEntity
            {
                Id = Guid.NewGuid(),
'@
$after = @'
            // Resolve only on a new, authorized start, inside the admission transaction.
            int? scaledLevel = null;
            if (scaleToLeader)
            {
                scaledLevel = await (
                    from leader in db.Characters.AsNoTracking()
                    join progress in db.CharacterClasses.AsNoTracking() on leader.Id equals progress.CharacterId
                    where leader.Id == context.Character.Id && leader.CurrentClassId == progress.ClassId
                    select (int?)progress.Level).SingleOrDefaultAsync(cancellationToken);
                if (scaledLevel is null or < 1)
                {
                    if (transaction is not null) await transaction.RollbackAsync(cancellationToken);
                    return RejectAdmission("dungeon_scaling_unavailable",
                        "Refresh your active class before starting a scaled dungeon.", 409);
                }
            }

            var now = timeProvider.GetUtcNow();
            var admission = new DungeonAdmissionEntity
            {
                Id = Guid.NewGuid(),
                ScaledLevel = scaledLevel,
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Infrastructure\Dungeons\DungeonEntranceAdmissionAuthority.cs') $before $after
$before = @'
            select member).SingleOrDefaultAsync(cancellationToken);
        if (participant is null) return markers;
'@
$after = @'
            select new { member.Status, member.CompletionEligible, admission.ScaledLevel }).SingleOrDefaultAsync(cancellationToken);
        if (participant is null) return markers;
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Dungeons.cs') $before $after
$before = @'
            var displayLevel = combatLevels.Resolve(range, row.spawn, row.definition, row.state.EncounterId);
'@
$after = @'
            var displayLevel = combatLevels.Resolve(range, row.spawn, row.definition, row.state.EncounterId,
                dungeonLevel: participant.ScaledLevel);
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Dungeons.cs') $before $after
$before = @'
        Guid? encounterId,
        int? transientLevel = null)
'@
$after = @'
        Guid? encounterId,
        int? transientLevel = null,
        int? dungeonLevel = null)
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Infrastructure\Gameplay\CreatureRangeZoneAuthority.cs') $before $after
$before = @'
        var encounterLevel = encounter?.EncounterLevel ?? viewer.ActiveClassLevel;
        var projectedLevel = encounter?.CreatureLevel
'@
$after = @'
        var encounterLevel = encounter?.EncounterLevel ?? dungeonLevel ?? viewer.ActiveClassLevel;
        var projectedLevel = encounter?.CreatureLevel ?? dungeonLevel
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Infrastructure\Gameplay\CreatureRangeZoneAuthority.cs') $before $after
$before = @'
        IResult? Error)
    {
'@
$after = @'
        IResult? Error)
    {
        public int? DungeonLevel { get; init; }

'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.cs') $before $after
$before = @'
        if (dungeonSpawn)
        {
            var participation = await dungeonRuntime.ValidateCharacterForSpawnAsync(
'@
$after = @'
        int? dungeonLevel = null;
        if (dungeonSpawn)
        {
            var participation = await dungeonRuntime.ValidateCharacterForSpawnAsync(
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Access.cs') $before $after
$before = @'
                    message = participation.Allowed ? "This dungeon enemy is unavailable." : participation.Message
                }));
        }
'@
$after = @'
                    message = participation.Allowed ? "This dungeon enemy is unavailable." : participation.Message
                }));
            dungeonLevel = await db.DungeonAdmissions.AsNoTracking()
                .Where(item => item.Id == participation.DungeonAdmissionId.Value)
                .Select(item => item.ScaledLevel).SingleAsync(cancellationToken);
        }
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Access.cs') $before $after
$before = @'
            resolution.Context.Character.CurrentClassId,
            distance.Value,
            now);
'@
$after = @'
            resolution.Context.Character.CurrentClassId,
            distance.Value,
            now) with { DungeonLevel = dungeonLevel };
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Access.cs') $before $after
$before = @'
        var inspectionLevel = combatLevels.Resolve(
            rangeZoneContext, row.Spawn, row.Definition, row.State.EncounterId, transientLevel);
'@
$after = @'
        var inspectionLevel = combatLevels.Resolve(
            rangeZoneContext, row.Spawn, row.Definition, row.State.EncounterId, transientLevel, access.DungeonLevel);
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Access.cs') $before $after
$before = @'
        encounterLevel = Math.Max(1, encounterLevel);
'@
$after = @'
        encounterLevel = access.DungeonLevel ?? Math.Max(1, encounterLevel);
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Encounters.cs') $before $after
$before = @'
        var lockedCreatureLevel = CreatureRangeZoneAuthority.Project(
'@
$after = @'
        var lockedCreatureLevel = access.DungeonLevel ?? CreatureRangeZoneAuthority.Project(
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Api\Endpoints\CreatureEndpoints.Encounters.cs') $before $after
$before = @'
            new[] { nameof(DungeonEntranceActivationRequest.ClientActionId) },
'@
$after = @'
            new[] { nameof(DungeonEntranceActivationRequest.ClientActionId), nameof(DungeonEntranceActivationRequest.ScaleToLeader) },
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Tests\Phase139DungeonEntranceReadinessAdmissionTests.cs') $before $after
$before = @'
    [Fact]
    public async Task ActivationReevaluatesCurrentAuthoritativePresenceInsteadOfTrustingEarlierReadiness()
'@
$after = @'
    [Fact]
    public async Task ScaledAdmissionFreezesTheStartingLeadersActiveClassOnReplay()
    {
        await using var fixture = await Fixture.CreateAsync(humanCount: 3);
        var leader = fixture.Contexts[0];
        leader.Character.CurrentClassId = "warrior";
        var progress = new CharacterClassEntity
        {
            Id = Guid.NewGuid(), CharacterId = leader.Character.Id, ClassId = "warrior", Level = 50
        };
        fixture.Db.CharacterClasses.Add(progress);
        await fixture.Db.SaveChangesAsync();
        var action = Guid.NewGuid();
        var first = await fixture.Authority.ActivateAsync(leader, fixture.PublicationId, action, scaleToLeader: true);
        Assert.True(first.Success, first.Message);
        progress.Level = 12;
        await fixture.Db.SaveChangesAsync();
        var replay = await fixture.Authority.ActivateAsync(leader, fixture.PublicationId, action);
        Assert.True(replay.Success, replay.Message);
        Assert.Equal(50, (await fixture.Db.DungeonAdmissions.AsNoTracking().SingleAsync()).ScaledLevel);
    }

    [Fact]
    public async Task ActivationReevaluatesCurrentAuthoritativePresenceInsteadOfTrustingEarlierReadiness()
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Tests\Phase139DungeonEntranceReadinessAdmissionTests.Admission.cs') $before $after
$before = @'
        Assert.Equal(12, levels.Resolve(viewer, spawn, dungeonElite, null));
'@
$after = @'
        Assert.Equal(12, levels.Resolve(viewer, spawn, dungeonElite, null));
        Assert.Equal(50, levels.Resolve(viewer, spawn, dungeonElite, null, dungeonLevel: 50));
        Assert.Equal(12, levels.Resolve(viewer, spawn, dungeonElite, null));
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Tests\CreatureMapCombatLevelTests.cs') $before $after
$before = @'
        Assert.Equal(firstLevel, levels.Resolve(helper, ordinarySpawn, ordinary, ordinaryLock.Id));
'@
$after = @'
        Assert.Equal(firstLevel, levels.Resolve(helper, ordinarySpawn, ordinary, ordinaryLock.Id));
        Assert.Equal(firstLevel, levels.Resolve(helper, ordinarySpawn, ordinary, ordinaryLock.Id, dungeonLevel: 50));
'@
Set-SourceFragment (Join-Path $Root 'server\IRLMMO.Tests\CreatureMapCombatLevelTests.cs') $before $after
$pending = @($changes.Keys | Where-Object { $changes[$_] -cne $originals[$_].Replace([string][char]13,'') })
Write-Host "Source checks passed. Files to change = $($pending.Count)"
if ($CheckOnly) { return }
if (!$SkipDeploy) {
    Get-Command docker -ErrorAction Stop | Out-Null
    if (!(Test-Path -LiteralPath $deploy -PathType Container)) { throw "Missing $deploy" }
}
$backup = Join-Path (Split-Path -Parent $Root) ('DungeonScaling-backup-' + [Guid]::NewGuid().ToString('N'))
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
