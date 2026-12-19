using System.Reflection;
using IRLMMO.Core.Combat;
using IRLMMO.Core.Entities;
using IRLMMO.Infrastructure.Gameplay;

namespace IRLMMO.Tests;

public sealed class CombatStrikeReachTests
{
    // Use the same validator for submitted and queued actions without exposing a new public API.
    private static string? Validate(CombatParticipantEntity actor, CombatParticipantEntity? target,
        AbilityDefinitionEntity ability, params CombatParticipantEntity[] group) =>
        (string?)typeof(CombatSessionService).GetMethod("ValidateTarget", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object?[] { actor, target, ability, group });

    private static CombatParticipantEntity Fighter(string team, string line) => new()
    {
        Id = Guid.NewGuid(), Team = team, FormationLine = line,
        CurrentHealth = 100, MaximumHealth = 100, State = CombatParticipantState.Ready
    };

    [Fact]
    public void PlayerStrikesCanPickEitherSkeletonInEitherOrder()
    {
        var now = DateTimeOffset.UnixEpoch;
        var strikes = CombatDefinitionCatalog.StarterAbilities(now)
            .Concat(PaladinProductionAbilityCatalog.Abilities(now))
            .Concat(WarriorProductionAbilityCatalog.Abilities(now))
            .Concat(DarkKnightProductionAbilityCatalog.Abilities(now))
            .Where(a => a.ActionFamily == "strike" && a.TargetRule == "enemy_single" && a.FormationReach == "front")
            .ToArray();
        foreach (var id in new[] { "paladin_steady_strike", "paladin_valiant_strike", "warrior_plain_measure", "dark_knight_sever" })
            Assert.Contains(strikes, a => a.Id == id);
        var actor = Fighter("players", "front");
        var front = Fighter("enemies", "front");
        var rear = Fighter("enemies", "rear");
        front.DisplayName = rear.DisplayName = "Restless Skeleton";
        foreach (var strike in strikes)
        {
            actor.ClassId = strike.ClassId;
            Assert.Equal("any", CombatStrikeReach.For(strike));
            Assert.Null(Validate(actor, rear, strike, actor, rear, front));
            Assert.Null(Validate(actor, front, strike, actor, front, rear));
            Assert.Null(Validate(actor, rear, strike, actor, front, rear));
            Assert.Equal("front", strike.FormationReach);
        }
        var attack = strikes.First(a => a.Id == "paladin_steady_strike");
        actor.ClassId = "paladin";
        front.State = CombatParticipantState.Incapacitated;
        front.CurrentHealth = 0;
        Assert.Null(Validate(actor, rear, attack, actor, front, rear));
        Assert.Equal("target_ineligible", Validate(actor, front, attack, actor, front, rear));
        Assert.Equal("enemy_target_required", Validate(actor, actor, attack, actor, front, rear));
        Assert.Equal("target_required", Validate(actor, null, attack, actor, front, rear));
    }

    [Fact]
    public void ExplicitRearTargetAndRequestedLineStayPaired()
    {
        var actor = Fighter("players", "front");
        actor.ClassId = "paladin";
        var front = Fighter("enemies", "front");
        var rear = Fighter("enemies", "rear");
        var group = new[] { actor, front, rear };
        var strike = PaladinProductionAbilityCatalog.Abilities(DateTimeOffset.UnixEpoch)
            .Single(a => a.Id == "paladin_steady_strike");
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var resolve = typeof(CombatSessionService).GetMethod("ResolveRequestedTarget", flags)!;
        var line = typeof(CombatSessionService).GetMethod("ValidateRequestedLine", flags)!;
        var selected = (CombatParticipantEntity)resolve.Invoke(null, new object[] { actor, strike, rear.Id, group })!;
        Assert.Equal(rear.Id, selected.Id);
        Assert.Null(Validate(actor, selected, strike, group));
        Assert.Null(line.Invoke(null, new object[] { actor, selected, strike, "rear" }));
        Assert.Equal("requested_line_mismatch", (string?)line.Invoke(null, new object[] { actor, selected, strike, "front" }));
        var hint = typeof(AbilityCurrentValueProjectionPolicy).GetMethod("TargetLine", flags)!;
        Assert.Contains("any formation line", (string)hint.Invoke(null, new object[] { strike })!);
    }

    [Fact]
    public void LineAttacksPetsAndEnemyAttacksKeepTheirReach()
    {
        var actor = Fighter("players", "front");
        var front = Fighter("enemies", "front");
        var rear = Fighter("enemies", "rear");
        var ability = new AbilityDefinitionEntity { ClassId = "warrior", ActionFamily = "strike",
            TargetRule = "enemy_line", FormationReach = "front" };
        Assert.Equal("front", CombatStrikeReach.For(ability));
        Assert.Equal("front_line_blocks_target", Validate(actor, rear, ability, actor, front, rear));
        ability.TargetRule = "enemy_single";
        ability.ClassId = "hunter_pet";
        ability.ActionFamily = "pet_attack";
        Assert.Equal("front", CombatStrikeReach.For(ability));
        var back = Fighter("players", "rear");
        ability.ClassId = "enemy";
        ability.ActionFamily = "attack";
        Assert.Equal("front_line_blocks_target", Validate(front, back, ability, actor, front, back));
        ability.ActionFamily = "strike";
        ability.ClassId = "warrior";
        Assert.Equal("front_line_blocks_target", Validate(front, back, ability, actor, front, back));
    }
}
