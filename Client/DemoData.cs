using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal static class DemoData
{
    // Regression fixture for the reported Hunter screenshot; deliberately mix
    // blank, stale and explicit icon keys, like live server definitions.
    internal static JsonNode HunterAbilities=>JsonNode.Parse("""
    {"classId":"hunter","className":"Hunter","classLevel":50,"loadout":{"combatAbilityIds":["hunter_read_the_sign","hunter_take_the_gap","hunter_snareline"],"utilityAbilityIds":["hunter_pet_commands","hunter_pack_ward"],"fallbackAbilityId":"hunter_loose_arrow","version":1},"abilities":[
    {"id":"hunter_snareline","displayName":"Snareline","category":"combat","iconKey":"invalid_server_alias","isLearned":true,"canEquipCombat":true,"rank":1,"unlockLevel":2,"currentValues":{"cooldownMilliseconds":19000,"resourceCost":15,"resourceName":"Focus"}},
    {"id":"hunter_read_the_sign","displayName":"Read the Sign","category":"combat","iconKey":"","isLearned":true,"canEquipCombat":true,"rank":1,"unlockLevel":1,"acquisitionSource":"baseline","summary":"Create an Opening","description":"Focus your companion and create an Opening.","tacticalHint":"Use before Take the Gap.","currentValues":{"cooldownMilliseconds":11000,"resourceCost":0,"resourceName":"Focus","timingLine":"Cooldown: 11 seconds","targetLine":"Enemy target","valueBasis":"Current effective class stats","effectLines":["Creates Opening"],"conditionalLines":["Bonus with active companion"]}},
    {"id":"hunter_take_the_gap","displayName":"Take the Gap","category":"combat","isLearned":true,"canEquipCombat":true,"rank":1,"unlockLevel":2,"currentValues":{"cooldownMilliseconds":12000,"resourceCost":25,"resourceName":"Focus"}},
    {"id":"hunter_pin_the_trail","displayName":"Pin the Trail","category":"combat","iconKey":"@drawable/ability_art_hunter_pin_the_trail","isLearned":true,"canEquipCombat":true,"rank":1,"unlockLevel":4,"currentValues":{"cooldownMilliseconds":14000,"resourceCost":20,"resourceName":"Focus"}},
    {"id":"hunter_scattershot","displayName":"Scattershot","category":"combat","isLearned":false,"canEquipCombat":true,"acquisitionSource":"level","unlockLevel":45,"currentValues":{"cooldownMilliseconds":18000,"resourceCost":20,"resourceName":"Focus"}},
    {"id":"hunter_pet_commands","displayName":"Pet Commands","category":"utility","isLearned":true,"isReservedUtility":true,"rank":1,"unlockLevel":1,"currentValues":{"cooldownMilliseconds":0,"resourceCost":0}},
    {"id":"hunter_pack_ward","displayName":"Pack Ward","category":"utility","isLearned":true,"canEquipUtility":true,"rank":1,"unlockLevel":6,"currentValues":{"cooldownMilliseconds":16000,"resourceCost":10,"resourceName":"Focus"}},
    {"id":"hunter_loose_arrow","displayName":"Loose Arrow","category":"fallback","isLearned":true,"isFallback":true,"rank":1,"unlockLevel":1,"currentValues":{"cooldownMilliseconds":0,"resourceCost":0}}]}
    """)!;
    internal static JsonNode CombatHunterDefinitions=>JsonNode.Parse("""
    {"globalCooldownMilliseconds":1500,"abilities":[
    {"id":"hunter_read_the_sign","displayName":"Read the Sign","targetRule":"enemy_any","actionFamily":"ranged","commitmentMilliseconds":500,"cooldownMilliseconds":11000},
    {"id":"hunter_take_the_gap","displayName":"Take the Gap","targetRule":"enemy_any","actionFamily":"ranged","commitmentMilliseconds":600,"cooldownMilliseconds":12000},
    {"id":"hunter_snareline","displayName":"Snareline","targetRule":"enemy_any","actionFamily":"ranged","cooldownMilliseconds":19000},
    {"id":"hunter_pet_commands","displayName":"Pet Commands","targetRule":"self","actionFamily":"command"},
    {"id":"hunter_tend_companion","displayName":"Tend Companion","targetRule":"ally_any","actionFamily":"command"},
    {"id":"hunter_revive_companion","displayName":"Revive Companion","targetRule":"ally_downed","actionFamily":"command"},
    {"id":"hunter_focus_target","displayName":"Focus Target","targetRule":"enemy_any","actionFamily":"command"},
    {"id":"hunter_recall_companion","displayName":"Recall Companion","targetRule":"self","actionFamily":"command"},
    {"id":"hunter_pack_ward","displayName":"Pack Ward","targetRule":"ally_any","actionFamily":"command"},
    {"id":"hunter_trick_shot","displayName":"Trick Shot","targetRule":"enemy_any","actionFamily":"ranged","commitmentMilliseconds":100},
    {"id":"hunter_loose_arrow","displayName":"Loose Arrow","targetRule":"enemy_any","actionFamily":"ranged","commitmentMilliseconds":400},
    {"id":"enemy_basic_strike","displayName":"Basic Strike","canBeInterrupted":true}],"effects":[{"id":"opening_exposed","displayName":"Exposed Opening"}]}
    """)!;
    internal static JsonNode CombatHunterSession
    {
        get{
            var s=JsonNode.Parse("""
            {"combatSessionId":"preview-combat","encounterId":"preview-encounter","status":"active","stateVersion":1,"participants":[
                {"participantId":"local","participantKind":"character","team":"players","characterId":"hunter-local","displayName":"Hunter","visualAssetKey":"avatar.player.humanoid","classId":"hunter","formationLine":"rear","effectiveLevel":50,"currentHealth":1400,"maximumHealth":1600,"currentResource":0,"maximumResource":0,"classEngineState":{"fieldcraft":"ready"},"activeCompanion":{"displayName":"Pug","visualAssetKey":"pet.pug"},"loadout":{"combatAbilityIds":["hunter_read_the_sign","hunter_take_the_gap","hunter_snareline"],"utilityAbilityIds":["hunter_pet_commands","hunter_trick_shot"],"fallbackAbilityId":"hunter_loose_arrow"}},
                {"participantId":"wolf","participantKind":"class_pet","ownerParticipantId":"local","team":"players","displayName":"Wolf","visualAssetKey":"enemy.wolf.gray","formationLine":"front","currentHealth":240,"maximumHealth":300},
                {"participantId":"bird","participantKind":"creature","team":"enemies","displayName":"Bird Snow","effectiveLevel":3,"visualAssetKey":"enemy.bird.snow","formationLine":"front","currentHealth":140,"maximumHealth":200,"currentActionId":"bird-strike"}],
                "actions":[{"actionId":"bird-strike","actorParticipantId":"bird","targetParticipantId":"local","abilityId":"enemy_basic_strike","status":"committed"}],
                "statusEffects":[{"targetParticipantId":"bird","effectDefinitionId":"opening_exposed","stackCount":1}],
                "recentEvents":[{"sequence":1,"eventType":"action_committed","actorParticipantId":"bird","targetParticipantId":"local","abilityId":"enemy_basic_strike","payload":{"actionId":"bird-strike","canBeInterrupted":true}}]}
            """)!;
            var now=DateTimeOffset.UtcNow;var action=s.Rows("actions").First();action["committedAt"]=now.ToString("O");action["resolvesAt"]=now.AddSeconds(10).ToString("O");
            s.Rows("participants").First()["cooldowns"]=new JsonObject{["hunter_take_the_gap"]=now.AddSeconds(9).ToString("O")};return s;
        }
    }
    public static JsonNode Character => JsonNode.Parse("""
    {"character":{"name":"Preview adventurer"},"currentClass":{"classId":"warrior","className":"Warrior","level":12,"experience":1900,"experienceIntoCurrentLevel":1900,"experienceNeededWithinCurrentLevel":3000},"vitals":{"health":{"current":485,"maximum":520},"classResource":{"current":35,"maximum":100}},"equipment":[{"slotKey":"main_hand","displayName":"Main hand","item":{"name":"Training sword","iconKey":"icon_equipment_training_sword","category":"weapon","rarity":"common","allowedClassNames":["Warrior"],"minimumClassLevel":1,"canEquipForCurrentClass":true}},{"slotKey":"off_hand","displayName":"Off hand","item":{"name":"Iron shield","iconKey":"icon_bs_warrior_iron_shield","category":"equipment"}},{"displayName":"Head"},{"slotKey":"chest","displayName":"Chest","item":{"name":"Iron breastplate","iconKey":"icon_bs_warrior_iron_chest","category":"equipment"}},{"displayName":"Hands"},{"displayName":"Legs"},{"displayName":"Feet"}],"stats":[{"name":"Strength","group":"primary","totalValue":42},{"name":"Agility","group":"primary","totalValue":25},{"name":"Stamina","group":"primary","totalValue":37},{"name":"Attack power","group":"combat","totalValue":65}],"classes":[{"classId":"warrior","className":"Warrior","isCurrentClass":true,"level":12,"experience":1900},{"classId":"mage","className":"Mage","canSwitch":true,"level":5,"experience":800}]}
    """)!;
    public static JsonNode For(string name) => name == "Character" ? Character : JsonNode.Parse(name switch
    {
        "Inventory" => """
        {"grid":{"capacitySlots":24,"columnCount":4,"layoutRevision":1,"contentRevision":1,"rowVersion":1},"entries":[{"inventoryItemId":"preview-tonic","itemDefinitionId":"minor_healing_tonic","itemType":"consumable","category":"potion","containerSlot":0,"rowVersion":1,"name":"Major Healing Tonic","quantity":5,"stackLimit":20,"bindingStatus":"unbound","iconKey":"inv_major_healing_tonic","rarity":"Common","description":"Restores health."},{"inventoryItemId":"preview-ore","itemDefinitionId":"copper_ore","itemType":"material","containerSlot":1,"rowVersion":1,"name":"Copper Ore","quantity":16,"iconKey":"inv_copper_ore","rarity":"Common","description":"A crafting material."},{"inventoryItemId":"preview-leaf","containerSlot":2,"rowVersion":1,"name":"Moonleaf","quantity":4,"iconKey":"inv_moonleaf","rarity":"Uncommon"},{"inventoryItemId":"preview-linen","containerSlot":3,"rowVersion":1,"name":"Linen Cloth","quantity":7,"iconKey":"inv_linen_cloth"},{"inventoryItemId":"preview-pick","containerSlot":4,"rowVersion":1,"name":"Basic Pickaxe","quantity":1,"iconKey":"inv_basic_pickaxe"},{"inventoryItemId":"preview-root","containerSlot":5,"rowVersion":1,"name":"Brightroot","quantity":2,"iconKey":"inv_brightroot"}]}
        """,
        "Quests" => """
        {"characterId":"preview","maximumTrackedObjectives":5,"trackedObjectiveDefinitionKeys":["training"],"objectives":[{"objectiveDefinitionKey":"training","title":"Training grounds","description":"Meet the instructor and learn about combat.","status":"active","isTracked":true,"progressText":"0 / 1","target":{"kind":"npc","displayName":"Training instructor"},"npcTurnIn":{"grantDisplayName":"Training instructor","turnInDisplayName":"Training instructor","requiresNpcTurnIn":true},"reward":{"classExperience":150,"gold":10}},{"objectiveDefinitionKey":"gathering","title":"Gathering materials","description":"Collect crafting supplies for the instructor.","status":"active","isTracked":false,"progressText":"3 / 10","target":{"displayName":"Copper Ore"},"requiredItems":[{"displayName":"Copper Ore","currentQuantity":3,"requiredQuantity":10,"satisfied":false}],"reward":{"classExperience":200,"gold":25,"items":[{"displayName":"Healing Tonic","quantity":2}]}},{"objectiveDefinitionKey":"ready","title":"A useful discovery","description":"Report your discovery. This is a sample ready-to-claim objective.","status":"completed","canClaim":true,"progressText":"1 / 1","reward":{"classExperience":80}},{"objectiveDefinitionKey":"intro","title":"A new adventure","description":"Complete your introduction.","status":"claimed","progressText":"1 / 1","reward":{"classExperience":50}}]}
        """,
        "Talents" => """
        {"className":"Warrior","availablePoints":2,"spentPoints":1,"revision":1,"trees":[{"displayName":"Example tree","iconKey":"ability_warrior_call_the_line","nodes":[{"id":"training_talent","iconKey":"talent_passive_scroll","rowIndex":0,"columnIndex":0,"displayName":"Training talent","rank":1,"maxRank":3,"canAllocate":true,"canRefund":true,"description":"Sample talent entry."},{"id":"training_talent2","iconKey":"ability_warrior_break_step","rowIndex":1,"columnIndex":0,"displayName":"Training talent II","rank":0,"maxRank":3,"canAllocate":true,"prerequisites":[{"nodeId":"training_talent","requiredRank":1}]}]}]}
        """,
        "Abilities" => """
        {"className":"Warrior","loadout":{"combatAbilityIds":["training_strike","training_guard","training_third"],"utilityAbilityIds":[],"version":1},"abilities":[{"id":"training_strike","isLearned":true,"canEquipCombat":true,"displayName":"Training strike","iconKey":"ability_warrior_measured_cut","description":"Sample ability entry.","cooldownSeconds":4,"equippedSlot":"1"},{"id":"training_guard","isLearned":true,"canEquipCombat":true,"displayName":"Training guard","iconKey":"ability_warrior_call_the_line","description":"Sample defensive ability.","cooldownSeconds":8,"equippedSlot":"2"},{"id":"training_third","isLearned":true,"canEquipCombat":true,"displayName":"Training bash","iconKey":"ability_warrior_break_step"},{"id":"training_utility","isLearned":true,"canEquipUtility":true,"displayName":"Training utility","iconKey":"ability_warrior_call_the_line"}]}
        """,
        _ => "{}"
    })!;
}

