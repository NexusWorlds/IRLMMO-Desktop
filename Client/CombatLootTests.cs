using System.Text.Json;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal static class CombatLootTests
{
    internal static JsonNode Pending(string owner,DateTimeOffset start){
        JsonNode Offer(string id,string character)=>JsonSerializer.SerializeToNode(new{
            id,itemName="Keeper's Signet",itemId="ring",iconKey="equipment.armor.ring",quantity=1,rarity="epic",
            description="A silver band from the flooded halls.",opensAt=start,deadline=start.AddSeconds(10),
            choices=new[]{new{characterId=character}}
        })!;
        return new JsonObject{["groupLootOffers"]=new JsonArray(Offer("private","Other"),Offer("ring",owner),Offer("gem",owner))};
    }
    internal static JsonNode Rewards(string owner)=>JsonSerializer.SerializeToNode(new{
        bossName="Bob",raidHonors=new[]{new{category="top_healer",amount=200,names=new[]{"River"}}},
        participantRewards=new[]{new{characterId=owner,characterName="Hunter",classId="hunter",rewardEligible=true,classExperienceAwarded=700,bonusExperienceAwarded=150,goldAwarded=35,
            loot=new[]{new{displayName="Keeper's Signet",quantity=1,sentToMail=true}},
            objectiveUpdates=new[]{new{title="Find Bob",progressCurrent=1,progressRequired=1,justCompleted=true}}}},
        dungeonLootRolls=new[]{
            new{itemName="Keeper's Signet",quantity=1,eligibleCharacterIds=new[]{owner},winnerName="Hunter",
                rolls=new[]{new{name="Hunter",score=77,isAssistant=false},new{name="Sage",score=99,isAssistant=true},new{name="River",score=0,isAssistant=false}}},
            new{itemName="Gem",quantity=2,eligibleCharacterIds=new[]{owner},winnerName="",
                rolls=new[]{new{name="Hunter",score=0,isAssistant=false},new{name="River",score=0,isAssistant=false}}},
            new{itemName="Private",quantity=1,eligibleCharacterIds=new[]{"Other"},winnerName="Other",rolls=new[]{new{name="Other",score=80,isAssistant=false}}}
        }
    })!;
    internal static void Run(Action<bool,string> check,UiCatalog catalog){
        var now=DateTimeOffset.UtcNow;
        const string owner="hunter-local";
        var s=DemoData.CombatHunterSession;
        check(GameAudio.BattleMusic(s,dungeon:true)=="music_battle_dungeon"&&GameAudio.BattleMusic(s,boss:true,dungeon:true)=="music_battle_dungeon_boss","Dungeon music uses location");
        var stale=s.DeepClone();
        s["status"]="victory";s["stateVersion"]=3;s["resultCode"]="loot_roll_pending";s["outcome"]=Pending(owner,now);
        var control=new CombatLoot(owner);
        control.Update(s,now.AddSeconds(-1),0);
        check(control.Blocking&&control.Visible==null&&!control.StartAnswer("ring",now),"No early loot");
        control.Update(s,now.AddSeconds(.01),10);
        check(control.Visible?.Id=="ring"&&control.Visible.Seconds(now.AddSeconds(.001))==10&&control.Visible.Seconds(now.AddSeconds(9.99))==1,"Only assigned human choices and ceiling seconds");
        check(!control.StartAnswer("private",now)&&!control.StartAnswer("ring",now.AddSeconds(10))&&control.StartAnswer("ring",now)&&!control.StartAnswer("ring",now)&&!control.StartPoll(10),"No expired, foreign or duplicate submission");
        control.EndAnswer(false);
        check(control.Feedback!=""&&control.StartAnswer("ring",now),"Explicit retry after lost answer");
        control.EndAnswer(true);
        check(control.StartPoll(10)&&!control.StartPoll(900),"One outstanding loot poll");
        control.EndPoll();
        check(!control.StartPoll(659)&&control.StartPoll(660),"650ms loot poll interval");
        var choice=s["outcome"]!["groupLootOffers"]![1]!["choices"]![0]!;
        choice["score"]=77;
        control.Update(s,now.AddSeconds(11),11000);
        check(control.Visible?.Score==77&&!control.StartAnswer("ring",now),"Late score receipt is read only");
        stale["stateVersion"]=5;
        check(!CombatLoot.Accepts(s,stale,owner),"Active session cannot overwrite pending outcome");
        stale["status"]="victory";stale["stateVersion"]=2;
        check(!CombatLoot.Accepts(s,stale,owner),"Stale closed session rejected");
        stale["stateVersion"]=3;stale["outcome"]=Rewards(owner);
        check(CombatLoot.Accepts(s,stale,owner)&&!CombatLoot.Accepts(stale,s,owner),"Equal-version settlement is one way");
        control.Update(stale,now.AddSeconds(12),12999);
        check(control.Blocking&&control.Visible?.Score==77,"Settlement preserves score for two seconds");
        control.Update(stale,now.AddSeconds(13),13000);
        check(!control.Blocking&&control.Visible==null,"Release after reveal");
        var text=CombatRewards.Summary(stale,owner);
        check(text.Contains("AI test roll): 99")&&text.Contains("Winner: Hunter")&&text.Contains("Everyone passed.")&&!text.Contains("Private"),"Server winner, AI test label, passes, private rolls");
        check(text.Contains("150 bonus XP")&&text.Contains("sent to mail")&&text.Contains("Find Bob: 1/1"),"Personal reward and progress");
        var r=CombatRewards.Personal(stale,owner)!;r["rewardEligible"]=false;r["eligibilityCode"]="participation_too_brief";
        check(CombatRewards.Summary(stale,owner).Contains("Joined too late")&&!CombatRewards.Summary(stale,owner).Contains("Gold"),"Late join has no personal award");
        var noSeat=new CombatLoot(owner);
        choice["isAssistant"]=true;s["outcome"]!["groupLootOffers"]![2]!["choices"]=new JsonArray();
        noSeat.Update(s,now,0);
        check(noSeat.Blocking&&noSeat.Visible==null,"AI choice and empty choices offer no action");
        check(catalog.Art("ic_group_loot_pass")!=null&&catalog.Art("ic_group_loot_dice")!=null&&catalog.Graphic("WorldPrompts.editor.json","ic_boss_victory_trophy")!=null,"Shared loot and victory art");
    }
}
