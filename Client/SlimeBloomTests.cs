using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckSlimeBloom(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("Slime Bloom / "+why);}
        Check(preview,"offline only");
        var view=map!;var origin=view.Position;var original=view.Actors;
        var priorApi=api;var priorZoom=view.Zoom;var owner=MyCharacterId;var token=worldLifetime!.Token;
        void Capture(string key)=>render("smoke-slime-"+key+".png",1440,900);
        const string art="enemy.slime.green",instance="78e6af5c-50b9-4888-9d48-3566da6b8556";
        const string first="13d86748-d1cf-4f78-8c04-5dee98c97907",second="cdcb0f3e-c4d4-4fda-ba86-0d06852c5c29";
        int phase=1;
        bool empty=false,grace=false,failed=false,wrong=false,failAck=true;
        string pulled="",operation="";
        object[] pending=[];
        var writes=new List<string>();var calls=new List<string>();
        var positions=new (int group,int slot,int north,int east)[]{
            (1,1,7,7),(1,2,7,25),(2,1,23,-28),(2,2,23,-10),(2,3,26,8),
            (3,1,-20,-27),(3,2,-20,-9),(3,3,-20,9)};
        object[] Cells(){
            int count=phase switch{1=>4,2=>8,_=>1};
            return Enumerable.Range(0,count).Select(i=>{
                var (g,s,n,e)=positions[i];
                if(phase==1){g=i+1;s=1;}
                if(phase==3){n=11;e=4;}
                var p=origin.Offset(n,e);
                bool busy=phase==2&&g==1;
                return (object)new{creatureSpawnId=$"slime-{phase}-{i}",phaseNumber=phase,groupNumber=g,slotNumber=s,
                    status=busy?"engaged":"active",latitude=p.Latitude,longitude=p.Longitude,visualAssetKey=art,
                    displayName=phase switch{1=>"Bloom Slime",2=>"Engorged Slime",_=>"Bloomheart"},
                    rank=phase==3?"world_boss":"standard",presentationScale=phase switch{1=>1,2=>1.18,_=>2},
                    disposition="hostile",aggroRadiusMeters=9,encounterTriggerRadiusMeters=10,
                    healthPercent=100,level=50,stateVersion=phase,lifeState="alive",isWorldEventCreature=true,
                    isSelectable=true,canAssist=busy,activeEncounterId=busy?"current":"",interactionRadiusMeters=14};
            }).ToArray();
        }
        var cells=Cells();
        object Event()=>new{id=instance,eventDefinitionId="world_event.minor.slime_bloom.v1",displayName="Slime Bloom",
            currentPhase=phase,phaseName=phase switch{1=>"The Bloom Begins",2=>"The Bloom Spreads",_=>"The Heart Emerges"},
            anchorLatitude=origin.Latitude,anchorLongitude=origin.Longitude,status=grace?"resolution_grace":"active",
            serverTimeUtc="2026-12-17T22:00:00Z",phaseEndsAt="2026-12-17T22:04:00Z",fogRadiusMeters=45,
            completedGroups=0,requiredGroups=phase switch{1=>4,2=>3,_=>1},creatures=cells};
        object Receipt(string participationId,int phaseNumber)=>new{participationId,worldEventInstanceId=instance,phaseNumber,
            rewardGrantedAt=phaseNumber==2?"2026-12-17T22:00:01Z":"2026-12-17T22:00:02Z",
            classId="hunter",classExperienceAwarded=450,bonusExperienceAwarded=50,goldAwarded=80,goldBalanceAfter=2400,
            previousLevel=21,newLevel=phaseNumber==2?21:22,progressionPointsAwarded=1,
            loot=phaseNumber==2?Array.Empty<object>():new object[]{
                new{itemDefinitionId="copper_ore",displayName="Copper Ore",iconKey="icon_inventory_copper_ore",quantity=3,delivery="inventory"},
                new{itemDefinitionId="starbloom",displayName="Starbloom",iconKey="icon_inventory_starbloom",quantity=1,delivery="mail"}}};
        JsonNode Battle(){
            var combat=DemoData.CombatHunterSession;
            combat.Rows("participants").First()["characterId"]=owner;
            var mob=combat.Rows("participants").Single(p=>p.Str("team")=="enemies");
            mob["visualAssetKey"]=art;mob["creatureSpawnId"]=pulled;mob["effectiveLevel"]=50;
            mob["creatureRank"]=phase==3?"world_boss":"standard";
            mob["displayName"]=phase switch{1=>"Bloom Slime",2=>"Engorged Slime",_=>"Bloomheart"};
            if(phase==2){
                var other=mob.DeepClone();other["participantId"]="second-slime";other["creatureSpawnId"]="slime-2-1";
                other.AsObject().Remove("currentActionId");combat["participants"]!.AsArray().Add(other);
            }
            return combat;
        }
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async request=>{
            string path=request.RequestUri!.AbsolutePath;
            HttpResponseMessage Reply(object body)=>SelfTest.Json(JsonSerializer.Serialize(body));
            HttpResponseMessage Offline(){var reply=Reply(new{message="Try again"});reply.StatusCode=HttpStatusCode.ServiceUnavailable;return reply;}
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"bloom"}""");
            if(path=="/api/game/world-events/nearby"){
                Check(request.Method==HttpMethod.Get,"read only");
                if(failed)return Offline();
                return Reply(new{characterId=wrong?"other":owner,events=empty?Array.Empty<object>():new[]{Event()},pendingRewards=pending});
            }
            if(path.EndsWith("/npcs"))return Reply(new{npcs=Array.Empty<object>()});
            if(path.EndsWith("/creatures"))return Reply(new{creatures=cells.Append(new{
                creatureSpawnId="ordinary",visualAssetKey=art,displayName="Wild slime",latitude=origin.Offset(-22,27).Latitude,
                longitude=origin.Offset(-22,27).Longitude,lifeState="alive",isWorldEventCreature=false,level=9})});
            if(request.Method==HttpMethod.Post)Check(await request.Content!.ReadAsStringAsync()=="{}","no client supplied outcomes");
            if(path.StartsWith("/api/game/world-events/rewards/")&&path.EndsWith("/acknowledge")){
                writes.Add(path.Split('/')[5]);if(failAck){failAck=false;return Offline();}
                return Reply(new{acknowledged=true});
            }
            if(path.StartsWith("/api/game/creatures/")){
                pulled=path.Split('/')[4];operation=path.Split('/')[5];calls.Add(path);
                return Reply(new{activeEncounter=new{encounterId="current",creatureSpawnId=pulled}});
            }
            if(path=="/api/game/encounters/current/acknowledge")return SelfTest.Json(Battle().ToJsonString());
            if(path=="/api/game/combat/definitions")return SelfTest.Json(DemoData.CombatHunterDefinitions.ToJsonString());
            if(path=="/api/game/combat/loadout")return SelfTest.Json("{}");
            if(path=="/api/game/abilities/active")return SelfTest.Json(DemoData.HunterAbilities.ToJsonString());
            throw new InvalidOperationException(path);
        }},"offline-bloom");
        await client.LoginAsync("fixture@example.invalid","fixture");
        await using var connection=new WorldConnection(client,owner);
        api=client;var session=fieldEvents=new(this,client,view,owner,token);
        view.SelectEvent=session.Select;
        async Task ReadCell(){
            view.Actors=await connection.ActorsAsync("bloom",token);
            view.RefreshActorPositions(Environment.TickCount64);
        }
        WorldActor Mob(int i=0)=>view.FindActor("creature",$"slime-{phase}-{i}")!;
        int Count()=>view.RadarActors.Count(a=>a.Creature?.WorldEvent==true);
        async Task Fight(string key,int enemies,bool assist=false){
            await BeginCreatureCombatAsync(Mob(),assist);
            combatTimer?.Stop();
            Check(combatView!=null&&!combatView.InDungeon&&encounterSource?.WorldEvent==true&&
                operation==(assist?"assist":"engage")&&pulled==Mob().Id,"spawn-specific "+key);
            Check(combatSnapshot!.Rows("participants").Count(p=>p.Str("team")=="enemies")==enemies,"server pack "+key);
            Check(GameAudio.BattleMusic(combatSnapshot!,true)==(phase==3?"music_battle_event_boss":"music_battle_regular"),"battle music");
            LayoutMerc();Check(await combatView!.PrimeTestActorsAsync(),"slime combat artwork");Capture(key);
            if(phase==2){
                var battle=combatSnapshot!.DeepClone();
                var rows=battle["participants"]!.AsArray();
                var source=CombatApi.Enemies(battle).First();
                foreach(int size in new[]{3,5}){
                    for(int n=CombatApi.Enemies(battle).Count();n<size;n++){
                        var extra=source.DeepClone();
                        extra.AsObject().Remove("currentActionId");
                        extra["participantId"]="extra-"+rows.Count;
                        extra["creatureSpawnId"]="spawn-"+rows.Count;
                        rows.Add(extra);
                    }
                    var enemiesById=CombatApi.Enemies(battle).ToArray();
                    for(int i=0;i<size;i++){
                        enemiesById[i]["maximumHealth"]=100;
                        enemiesById[i]["currentHealth"]=i==1?0:100-15*i;
                        enemiesById[i]["focusTargetParticipantId"]=CombatApi.Player(battle,owner).Str("participantId");
                    }
                    string Selected()=>CombatTiming.SelectedEnemy(battle,"").Str("participantId");
                    string selected=Selected();
                    void Update(){combatView.Update(battle,"","","",true,false);LayoutMerc();}
                    Update();
                    var firstActor=combatView.FirstActor;
                    var ids=enemiesById.Select(e=>e.Str("participantId")).ToArray();
                    var anchors=ids.Select(combatView.ActorAnchor).ToArray();
                    Check(anchors.All(p=>p!=null)&&anchors.Distinct().Count()==size,"all enemy slots occupied");
                    battle["participants"]=rows=new JsonArray(rows.Reverse().Select(row=>row!.DeepClone()).ToArray());
                    Update();
                    Check(ReferenceEquals(firstActor,combatView.FirstActor)&&anchors.SequenceEqual(ids.Select(combatView.ActorAnchor))&&
                        Selected()==selected&&CombatApi.Target(battle,CombatApi.Player(battle,owner)!,null,"","").Str("participantId")==selected&&
                        CombatApi.Enemies(battle).ElementAt(1).Int("currentHealth")==0,"stable actors, health and action targets after reorder");
                    battle["simulationTick"]=11;
                    var late=battle.DeepClone();late["simulationTick"]=10;
                    Check(!CombatApi.CanAccept(battle,late,owner)&&CombatApi.CanAccept(late,battle,owner),"reject late simulation ticks");
                    foreach(var portrait in descendants(combatView).OfType<AnimatedAvatar>())await portrait.PrimeAsync();
                    LayoutMerc();
                    Check(descendants(combatView).OfType<TextBlock>().Count(t=>t.Text.Contains("Engorged Slime")&&t.Text.EndsWith("Lv 50"))==size,
                        "numbered enemies retain their level in compact rows");
                    Capture(size==3?"trio":"five");
                }
            }
            await StopCombatAsync();
        }

        Button Control(string tag){LayoutMerc();return MercButtons(tradePrompt!).Single(b=>Equals(b.Tag,tag));}
        void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void ReceiptText(params string[] lines){
            LayoutMerc();
            var actual=descendants(tradePrompt!).OfType<TextBlock>().Select(t=>t.Text)
                .Concat(MercButtons(tradePrompt!).Select(b=>b.Content).OfType<string>()).ToArray();
            foreach(string line in lines)Check(actual.Contains(line),"missing "+line+" in "+string.Join(" | ",actual));
        }
        var savedNotice=interactionNotice;
        try{
            Check(new BloomMist(catalog).Count==24,"cloud manifest");Check(await view.PrimeBoss(art),"green slime");
            view.ChangeZoom(20-view.Zoom);await view.PrimeTerrainAsync(1440,900);
            await ReadCell();
            Check(Count()==0&&view.FindActor("creature","ordinary")!=null,"event spawns need membership");
            await session.Poll();
            Check(Count()==4&&session.Waking&&!session.Announcing,"baseline and wake");
            Capture("outbreak");
            Check(view.CurrentEventTarget(Mob(),false)&&!view.CurrentEventTarget(Mob(2),false),"in range only");
            await Fight("single",1);
            wrong=true;empty=true;await session.Poll();wrong=false;
            failed=true;await session.Poll();failed=false;
            var prior=Mob();
            Check(Count()==4&&view.SelectActor(prior),"foreign and failed polls preserve current state");
            await session.Poll();
            Check(Count()==0&&!view.HasSelection&&!view.CurrentEventTarget(prior,false)&&
                session.Activity(prior.Id,session.ObservedAt+15000)=="SLIME_BLOOM"&&
                session.Activity(prior.Id,session.ObservedAt+15001)==null,"stale selection and encounter expiry");
            await ResumeEncounterAsync("current");combatTimer?.Stop();
            Check(combatOverlay!=null&&encounterSource?.WorldEvent==true&&combatSpawn==prior.Id&&calls.Count==1,"automatic handoff during empty poll");
            await StopCombatAsync();
            await session.Poll();
            empty=false;phase=2;cells=Cells();
            await session.Poll();
            Check(Count()==0&&session.Announcing,"old cell ignored, transition after two gaps");
            await ReadCell();
            Check(Count()==8&&Mob().Creature!.EventScale==1.18&&view.CurrentEventTarget(Mob(),true)&&!view.CurrentEventTarget(Mob(),false),"pack and assist");
            session.AnimatePhase(session.ObservedAt+1300);await Task.Delay(240);Capture("spread");
            grace=true;await session.Poll();
            Check(Count()==8&&EventMarkers.TimeLeft(view.FieldEvents.Single(),0)=="DEADLINE REACHED","grace");
            await Fight("pack",2,true);Check(!session.Announcing,"combat clears notice");
            worldFeedback?.Stop();phase=3;grace=false;cells=Cells();
            await ReadCell();Check(Count()==0,"new cell waits for phase");
            pending=[Receipt(first,2),Receipt(first,2)];
            await session.Poll();session.OfferReward(long.MaxValue);
            Check(Count()==1&&Mob().Creature is {EventScale:2,Rank:"world_boss"}&&session.Announcing&&
                session.Waiting==1&&!session.RewardVisible,"boss and delayed receipt");
            session.AnimatePhase(session.ObservedAt+1200);await Task.Delay(270);Capture("heart");
            session.AnimatePhase(session.ObservedAt+3001);await session.Poll();
            Check(!session.Announcing,"no replay");worldFeedback?.Stop();Capture("boss");
            await Fight("final",1);
            Check(calls.Count==3&&writes.Count==0,"no automatic reward posts");
            empty=true;await session.Poll();session.OfferReward(long.MaxValue);
            ReceiptText("SLIME BLOOM","THE BLOOM SPREADS \u2014 CLEARED","+450 Class XP (+50 bonus XP)","CONTINUE");
            Capture("reward");Click(Control("ui.close"));session.OfferReward(long.MaxValue);
            Check(session.Waiting==1&&!session.RewardVisible&&writes.Count==0,"dismissal defers");
            await session.Poll();session.OfferReward(long.MaxValue);Click(Control("ui.primary"));await session.Acknowledgement;
            Check(writes.SequenceEqual([first])&&session.Waiting==0&&!session.RewardVisible,"failed confirmation");
            interactionNotice=null;RefreshStatus();
            pending=[Receipt(second,3),Receipt(first,2)];
            await session.Poll();session.OfferReward(long.MaxValue);
            ReceiptText("THE BLOOM SPREADS \u2014 CLEARED");
            var old=Control("ui.primary");Click(old);await session.Acknowledgement;
            session.OfferReward(long.MaxValue);Click(old);
            Check(session.Waiting==1&&writes.SequenceEqual([first,first]),"old action cannot accept next receipt");
            ReceiptText("BLOOMHEART DEFEATED","Copper Ore","\u00d73","Starbloom","\u00d71","Sent to Mail because your inventory was full.",
                "Level 21 \u2192 22","RETURN TO WORLD");
            var pictures=descendants(tradePrompt!).OfType<Image>().Where(i=>i.Source!=null).ToArray();
            Check(pictures.Any(i=>i.Source==catalog.Art("icon_inventory_copper_ore"))&&
                  pictures.Any(i=>i.Source==catalog.Art("icon_inventory_starbloom")),"per-item award graphics");
            Capture("loot");Click(Control("ui.primary"));await session.Acknowledgement;
            await session.Poll();session.OfferReward(long.MaxValue);
            Check(writes.SequenceEqual([first,first,second])&&session.Waiting==0&&!session.RewardVisible,"confirmed receipts stay closed");
        }finally{
            if(combatOverlay!=null)await StopCombatAsync();
            session.ClearPhase();CloseTradePrompt();view.SelectEvent=null;view.ClearSelection();
            worldFeedback?.Stop();levelUp?.Stop();fieldEvents=null;api=priorApi;
            view.Actors=original;view.FieldEvents=[];view.ChangeZoom(priorZoom-view.Zoom);
            view.RefreshActorPositions(Environment.TickCount64);interactionNotice=savedNotice;RefreshStatus();
        }
    }
}
