using IRLMMO.Core.Entities;

namespace IRLMMO.Core.Combat;

public static class CombatStrikeReach
{
    // Keep authored lines for line attacks, NPCs and pets. A player-class strike
    // selects one enemy by participant ID even when another enemy stands in front.
    public static string For(AbilityDefinitionEntity ability) =>
        ability is { FormationReach: "front", TargetRule: "enemy_single", ActionFamily: "strike" }
        && CombatDefinitionCatalog.FallbackAbilityByClass.ContainsKey(ability.ClassId)
            ? "any"
            : ability.FormationReach;
}
