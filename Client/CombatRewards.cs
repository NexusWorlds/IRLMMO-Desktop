using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// CombatOutcomePresentationController, DungeonLootRollPresentation and RaidHonorsPresentation.
internal static class CombatRewards
{
    internal static JsonNode? Personal(JsonNode session,string owner)=>string.IsNullOrWhiteSpace(owner)?null:
        session.At("outcome").Rows("participantRewards").FirstOrDefault(p=>p.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase));
    internal static string Humanize(string key)=>string.Join(" ",key.Trim().Split('_',' ').Where(s=>s.Length>0)
        .Select(s=>char.ToUpperInvariant(s[0])+s[1..].ToLowerInvariant()));
    static string Xp(long total,long bonus,string name)=>$"+{total} {name} XP"+(bonus>0&&bonus<=total?$" (+{bonus:N0} bonus XP)":"");
    static IEnumerable<string> RollLines(JsonNode outcome,string owner){
        foreach(var item in outcome.Rows("dungeonLootRolls")){
            if(item.At("eligibleCharacterIds") is JsonArray ids&&ids.Count>0&&
                !ids.Any(id=>owner.Equals(id?.ToString(),StringComparison.OrdinalIgnoreCase)))continue;
            yield return $"{item.Str("itemName").Trim()} x{Math.Max(1,item.Int("quantity"))}";
            foreach(var roll in item.Rows("rolls")){
                string label=roll.Str("name").Trim()+(roll.Bool("isAssistant")?" (AI test roll)":"");
                int score=Math.Clamp(roll.Int("score"),0,100);
                yield return label+": "+(score>0?score.ToString():"Passed");
            }
            // Test scores may exceed the winning human score. Never rank players locally.
            var winner=item.Str("winnerName").Trim();
            yield return winner==""?"Everyone passed.":"Winner: "+winner;
        }
    }
    internal static string Summary(JsonNode session,string owner){
        if(session.Str("resultCode")=="combat_simulation_stalled")return "COMBAT INTERRUPTED";
        if(session.Str("status") is "defeat" or "defeated")return "COMBAT COMPLETE\nNo rewards were earned.";
        var reward=Personal(session,owner);
        if(reward==null)return session.Str("status")=="victory"?
            "VICTORY REWARDS\nRewards were granted, but the details are unavailable here.":"COMBAT COMPLETE";
        if(!reward.Bool("rewardEligible",true)){
            var reason=reward.Str("eligibilityCode") switch{
                "participation_too_brief"=>"Joined too late for reward eligibility.",
                "contribution_below_threshold"=>"Contribution was below the reward threshold.",
                var code=>Humanize(code)
            };
            return "VICTORY REWARDS\nNo rewards awarded · "+reason;
        }
        var lines=new List<string>{"VICTORY REWARDS"};
        long xp=reward.Long("classExperienceAwarded",0),gold=reward.Long("goldAwarded",0);
        if(xp>0)lines.Add(Xp(xp,reward.Long("bonusExperienceAwarded",0),Humanize(reward.Str("classId"))));
        if(gold>0)lines.Add($"+{gold} Gold");
        int points=reward.Int("progressionPointsAwarded");
        if(points>0&&reward.Int("newLevel",1)<=reward.Int("previousLevel",1))lines.Add($"+{points} Progression Point"+(points==1?"":"s"));
        void Items(string key,string title){
            var items=reward.Rows(key).Select(i=>$"{i.Str("displayName","Loot")} x{Math.Max(1,i.Int("quantity"))}"+(i.Bool("sentToMail")?" (sent to mail)":"")).ToArray();
            if(items.Length>0)lines.Add(title+": "+string.Join(" · ",items));
        }
        Items("loot","Loot");Items("skinningLoot","Skinning");
        if(reward.At("skinningProgression") is {} skill)
            lines.Add("Skinning: "+Xp(skill.Long("experienceAwarded",0),skill.Long("bonusExperienceAwarded",0),skill.Str("professionName","Skinning")));
        foreach(var update in reward.Rows("objectiveUpdates"))
            lines.Add($"{update.Str("title","Objective")}: {update.Int("progressCurrent")}/{update.Int("progressRequired")}"+(update.Bool("justCompleted")?" · COMPLETE":""));
        if(lines.Count==1)lines.Add("No additional rewards.");
        var rolls=RollLines(session.At("outcome")!,owner).ToArray();
        if(rolls.Length>0)lines.InsertRange(0,["GROUP LOOT ROLLS",..rolls,""]);
        return string.Join("\n",lines);
    }
    internal static string? Boss(JsonNode session){
        if(session.Str("status")!="victory")return null;
        var outcome=session.At("outcome");
        if(outcome.Str("bossName").Trim() is {Length:>0} name)return name;
        var rank=outcome.Str("creatureRank").Trim().ToLowerInvariant().Replace(' ','_').Replace('-','_');
        if(rank is "boss" or "world_boss" or "dungeon_boss" or "raid_boss" or "miniboss" or "mini_boss"||
            session.At("raidEnrageAt")!=null||outcome.Rows("raidHonors").Any())
            return session.Rows("participants").FirstOrDefault(p=>p.Str("team")=="enemies").Str("displayName","Boss");
        return null;
    }
    internal static IEnumerable<(string Title,string[] Names)> Honors(JsonNode session){
        foreach(var honor in session.At("outcome").Rows("raidHonors")){
            if(honor.Num("amount")<=0||honor.At("names") is not JsonArray people)continue;
            var names=people.OfType<JsonValue>().Select(v=>v.ToString()).Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray();
            string title=honor.Str("category") switch{
                "top_damage"=>"Top Damage","top_healer"=>"Top Healer","top_damage_taken"=>"Most Damage Taken","most_interrupts"=>"Most Interrupts",_=>""
            };
            if(names.Length>0&&title!="")yield return (title,names);
        }
    }
}
