using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    internal EnemyDeath? TestDeath(string id)=>enemyDeaths.GetValueOrDefault(id);
    internal void FinishTestDeath(string id){
        var entry=enemyDeaths[id];
        enemyDeaths[id]=entry with {Started=Environment.TickCount64-entry.Delay};
        foreach(var sprite in actors.OfType<CreatureBattleSprite>())sprite.InvalidateVisual();
        UpdateLayout();
    }
    internal int TestTombstones=>actors.OfType<CreatureBattleSprite>().Count(s=>s.ShowingTombstone);
}
public sealed partial class MainWindow
{
    async Task CheckBones(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("Bone Rising / "+why);}
        Check(preview,"offline only");
        var view=map!;var origin=view.Position;var old=view.Actors;var zoom=view.Zoom;
        var prior=api;var owner=MyCharacterId;var token=worldLifetime!.Token;
        var saved=interactionNotice;
        void Capture(string key)=>render("smoke-bone-"+key+".png",1440,900);
        const string prefix="world_event.bone_rising.skeleton.",warden=prefix+"warden",guard=prefix+"gravebound",restless=prefix+"restless";
        const string id="6cdda08a-19a1-46e0-97f9-20c7d6ae152c",receipt="99bc1bee-19f2-43f5-b861-3e8ea37bac11";
        int phase=1,arrivals=0,posts=0;
        bool down=false,reformed=false,spent=false,finished=false;
        string clicked="";
        string Name()=>phase switch{1=>"Restless Skeleton",2=>"Gravebound Skeleton",_=>"Bone Warden"};
        string Key()=>phase switch{1=>restless,2=>guard,_=>warden};
        string Spawn(int i)=>$"bone-{phase}-{i}"+(phase==1&&i==0&&reformed?"-reformed":"");
        object[] Members(){
            var xy=new[]{(7,7),(8,14),(12,-16),(5,-20),(-9,-8),(-10,6)};
            return Enumerable.Range(0,phase==1?4:phase==2?6:1).Select(i=>{
                var p=origin.Offset(xy[i].Item1,xy[i].Item2);
                return (object)new{creatureSpawnId=Spawn(i),phaseNumber=phase,groupNumber=phase==2?i/2+1:i+1,slotNumber=phase==2?i%2+1:1,
                    displayName=Name(),visualAssetKey=Key(),rank=phase==3?"world_boss":phase==2?"elite":"standard",
                    presentationScale=phase==3?1.6:1,latitude=p.Latitude,longitude=p.Longitude,level=50,
                    disposition="hostile",status=(phase==1&&down&&i==0||phase==2&&spent&&i<2)?"defeated":"active",
                    isWorldEventCreature=true,isSelectable=true,interactionRadiusMeters=13,aggroRadiusMeters=10,
                    healthPercent=100,lifeState="alive",stateVersion=phase};
            }).ToArray();
        }
        object Event()=>new{id,eventDefinitionId="world_event.minor.bone_rising.v1",displayName="The Bone Rising",status="active",
            currentPhase=phase,phaseName=phase switch{1=>"The Restless Dead",2=>"Break the Graves",_=>"The Bone Warden"},
            anchorLatitude=origin.Latitude,anchorLongitude=origin.Longitude,fogRadiusMeters=36,creatures=Members(),
            requiredGroups=phase==2?3:phase==1?4:1,completedGroups=spent?1:0,
            props=phase!=2?Array.Empty<object>():new[]{(11,10),(9,-18),(-7,-1)}.Select((xy,i)=>{
                var p=origin.Offset(xy.Item1,xy.Item2);
                return (object)new{propKey="grave-"+i,visualAssetKey=WorldMap.GraveKey,groupNumber=i+1,phaseNumber=2,
                    latitude=p.Latitude,longitude=p.Longitude,presentationScale=1.1,state=spent&&i==0?"spent":"active"};
            }).ToArray()};
        JsonNode Fight(){
            var battle=DemoData.CombatHunterSession;
            battle.Rows("participants").First()["characterId"]=owner;
            var mob=battle.Rows("participants").Single(p=>p.Str("team")=="enemies");
            mob["visualAssetKey"]=Key();mob["displayName"]=Name();mob["creatureSpawnId"]=clicked;
            mob["effectiveLevel"]=50;mob["creatureRank"]=phase==3?"world_boss":"elite";
            if(phase==2){
                var second=mob.DeepClone();second["participantId"]="guard2";second["creatureSpawnId"]=Spawn(1);
                second.AsObject().Remove("currentActionId");battle["participants"]!.AsArray().Add(second);
            }else{
                string boss=mob.Str("participantId");
                object Slot(string key,int order)=>new{slotKey="enemy_"+key,order,team="enemies",
                    prop=new{propKey="grave_"+key,visualAssetKey=WorldMap.GraveKey,state="dormant"}};
                battle["battlefield"]=JsonSerializer.SerializeToNode(new{layoutKey="enemy_three_fixed",slots=new object[]{
                    Slot("top",1),new{slotKey="enemy_middle",team="enemies",order=2,participantId=boss},Slot("bottom",3)}});
                battle["encounterMechanic"]=JsonSerializer.SerializeToNode(new{mechanicKey="bone_warden_guard_waves_v1",
                    protectionRules=new[]{new{protectedParticipantId=boss,protectorSlotKeys=new[]{"enemy_top","enemy_bottom"},
                        displayName="Bone Ward",effectKey="bone_ward",damageReductionPerLivingProtector=.25,maximumDamageReduction=.50}},
                    reinforcementWaves=new[]{new{waveKey="raise_the_fallen_70",triggerParticipantId=boss,
                        telegraphDelayMilliseconds=3000,telegraphText="Rise, my minions!",
                        spawns=new[]{new{slotKey="enemy_top"},new{slotKey="enemy_bottom"}}}}});
            }
            return battle;
        }
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async request=>{
            string path=request.RequestUri!.AbsolutePath;
            HttpResponseMessage Reply(object body)=>SelfTest.Json(JsonSerializer.Serialize(body));
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"bones"}""");
            if(path=="/api/game/world-events/nearby")return Reply(new{characterId=owner,events=finished?Array.Empty<object>():new[]{Event()},
                pendingRewards=finished?new object[]{new{participationId=receipt,worldEventInstanceId=id,phaseNumber=3,
                    classExperienceAwarded=210,goldAwarded=75}}:Array.Empty<object>()});
            if(path.EndsWith("/npcs"))return Reply(new{npcs=Array.Empty<object>()});
            if(path.EndsWith("/creatures"))return Reply(new{creatures=Members()});
            if(request.Method==HttpMethod.Post){
                Check(await request.Content!.ReadAsStringAsync()=="{}","empty command");posts++;
                if(path=="/api/game/creatures/"+Spawn(0)+"/engage"){clicked=Spawn(0);return Reply(new{activeEncounter=new{encounterId="bones"}});}
                if(path=="/api/game/encounters/bones/acknowledge")return SelfTest.Json(Fight().ToJsonString());
                if(path=="/api/game/world-events/rewards/"+receipt+"/acknowledge")return Reply(new{acknowledged=true});
            }
            if(path=="/api/game/combat/definitions")return SelfTest.Json(DemoData.CombatHunterDefinitions.ToJsonString());
            if(path=="/api/game/combat/loadout")return SelfTest.Json("{}");
            if(path=="/api/game/abilities/active")return SelfTest.Json(DemoData.HunterAbilities.ToJsonString());
            throw new InvalidOperationException(path);
        }},"offline-bones");
        await client.LoginAsync("fixture@example.invalid","fixture");
        await using var connection=new WorldConnection(client,owner);
        api=client;var session=fieldEvents=new(this,client,view,owner,token);
        view.BoneArrival=_=>arrivals++;
        int Count()=>view.RadarActors.Count(a=>a.Creature?.WorldEvent==true);
        WorldActor First()=>view.FindActor("creature",Spawn(0))!;
        async Task Read(){
            view.Actors=await connection.ActorsAsync("bones",token);
            await session.Poll();view.RefreshActorPositions(Environment.TickCount64);
        }
        async Task Engage(){
            await BeginCreatureCombatAsync(First(),false);combatTimer?.Stop();
            Check(combatView!=null&&clicked==Spawn(0)&&encounterSource?.WorldEvent==true,"encounter handoff "+interactionNotice);
            LayoutMerc();Check(await combatView!.PrimeTestActorsAsync(),"actor art");
        }
        try{
            view.ChangeZoom(20-view.Zoom);await view.PrimeTerrainAsync(1440,900);
            Check(await view.PrimeBoss(restless)&&await view.PrimeBoss(guard)&&await view.PrimeBoss(warden)&&
                catalog.Art("world_event_bone_rising_grave")!=null&&new BloomMist(catalog,true).Count==24,"Android artwork");
            await Read();
            Check(arrivals==4&&Count()==4&&session.Waking&&!session.Announcing,"initial spawn");
            await Read();Check(arrivals==4,"no repeated arrivals");
            var original=First();down=true;await session.Poll();
            Check(Count()==3&&!view.CurrentEventTarget(original,false),"fallen group");
            down=false;reformed=true;await Read();
            Check(Count()==4&&arrivals==5&&First().Id!=original.Id,"server reassembly");Capture("restless");
            phase=2;await Read();Check(Count()==6&&session.Announcing&&posts==0,"guardian pairs only");
            session.AnimatePhase(session.ObservedAt+1300);Capture("transition");session.ClearPhase();worldFeedback?.Stop();
            Capture("graves");
            await Engage();Check(combatSnapshot.Rows("participants").Count(p=>p.Str("team")=="enemies")==2,"guardians");
            Capture("guardians");
            var pair=combatSnapshot!.DeepClone();
            var minion=pair.Rows("participants").Single(p=>p.Str("participantId")=="guard2");
            var pairView=combatView!;
            var liveHealth=minion.Num("currentHealth");
            void RefreshPair(){pairView.Update(pair,"guard2","","",true,false);LayoutMerc();}
            minion["state"]="incapacitated";minion["currentHealth"]=0;
            RefreshPair();
            var initial=pairView.TestDeath("guard2");
            Check(initial is {Delay:>=430}&&pairView.TestTombstones==0&&CombatTiming.SelectedEnemy(pair,"guard2")!=minion,"death precedes RIP and excludes targeting");
            RefreshPair();Check(pairView.TestDeath("guard2")==initial,"poll preserves death clock");
            pairView.FinishTestDeath("guard2");Capture("tombstone");
            Check(pairView.TestTombstones==1,"ordinary minion replaced by RIP");
            var extra=minion.DeepClone();extra["participantId"]="guard3";extra["state"]="ready";extra["currentHealth"]=liveHealth;
            pair["participants"]!.AsArray().Add(extra);RefreshPair();Capture("reinforced");
            Check(pairView.TestTombstones==1,"reinforcements preserve the marker");
            minion["state"]="ready";minion["currentHealth"]=liveHealth;RefreshPair();Capture("revived");
            Check(pairView.TestTombstones==0&&pairView.TestDeath("guard2")==null&&CombatTiming.SelectedEnemy(pair,"guard2")==minion,"revived minion selectable again");
            minion["state"]="incapacitated";minion["currentHealth"]=0;RefreshPair();
            pair["participants"]!.AsArray().Remove(minion);RefreshPair();
            Check(pairView.TestDeath("guard2")==null,"removed actors cannot leave markers");
            await StopCombatAsync();
            spent=true;await session.Poll();
            Check(Count()==4&&EventMarkers.State(view.FieldEvents.Single()).First().EndsWith("Broken"),"spent grave");
            Capture("spent");
            spent=false;phase=3;await Read();
            Check(Count()==1&&session.Activity(First().Id,session.ObservedAt)=="BONE_RISING","warden context");
            session.AnimatePhase(session.ObservedAt+1250);Capture("arrival");worldFeedback?.Stop();
            await Engage();var cv=combatView!;
            var battle=combatSnapshot!.DeepClone();
            var boss=battle.Rows("participants").Single(p=>p.Str("team")=="enemies");
            string bossId=boss.Str("participantId");
            var wave=battle.At("encounterMechanic").Rows("reinforcementWaves").Single();
            void Update(){cv.Update(battle,bossId,"","",true,false);LayoutMerc();}
            Check(cv.GraveCount==2&&cv.Protection(bossId)=="","empty fixed slots");
            Capture("warden");
            wave["presentation"]=new JsonObject{["activeLabel"]="Encounter Mechanic"};
            wave["telegraphStartedAt"]=combatClock.Now.AddMilliseconds(-600).ToString("O");Update();
            Check(cv.VisibleMechanic=="Rise, my minions!"&&cv.WarningGraves==2,"restored telegraph");
            var labels=descendants(cv).OfType<TextBlock>().Select(label=>label.Text).ToArray();
            Check(labels.Count(label=>label.Contains("Rise, my minions!"))>=3&&
                !labels.Any(label=>label.Contains("Encounter Mechanic",StringComparison.OrdinalIgnoreCase)),"popup, header and cast text");
            Capture("warning");
            combatClock.Observe(new JsonObject{["serverTimeUtc"]=combatClock.Now.AddMilliseconds(1100).ToString("O")});
            Update();
            Check(cv.VisibleMechanic==""&&cv.WarningGraves==2,"cast outlasts announcement");
            Capture("cast");
            wave["cancelled"]=true;Update();
            Check(cv.VisibleMechanic==""&&cv.WarningGraves==0,"cancellation");
            wave["cancelled"]=false;wave["telegraphStartedAt"]=combatClock.Now.AddSeconds(-4).ToString("O");Update();
            Check(cv.WarningGraves==0&&cv.VisibleMechanic==""&&battle.Rows("participants").Count(p=>p.Str("team")=="enemies")==1,"no client spawns");
            wave["triggered"]=true;
            var guards=new List<JsonNode>();
            foreach(var slot in battle.At("battlefield").Rows("slots").Where(s=>s.At("prop")!=null)){
                var actor=boss.DeepClone();actor.AsObject().Remove("currentActionId");
                actor["participantId"]=slot.Str("slotKey");actor["displayName"]="Gravebound Guard";
                actor["visualAssetKey"]=guard;actor["creatureRank"]="standard";actor.AsObject().Remove("creatureSpawnId");
                slot["participantId"]=slot.Str("slotKey");slot["prop"]!["state"]="active";
                battle["participants"]!.AsArray().Add(actor);guards.Add(actor);
            }
            Update();Check(await cv.PrimeTestActorsAsync()&&cv.Protection(bossId)=="BONE WARD \u00b7 50% REDUCTION","two protectors");
            Capture("ward");
            guards[0]["currentHealth"]=0;guards[0]["state"]="incapacitated";Update();
            cv.FinishTestDeath(guards[0].Str("participantId"));
            Check(cv.GraveCount==2&&cv.TestTombstones==0,"authored grave suppresses ordinary RIP");
            Check(cv.Protection(bossId).Contains("25%")&&CombatTiming.SelectedEnemy(battle,"enemy_top")!=guards[0],"one protector");
            Capture("weakened");
            guards[1]["state"]="incapacitated";Update();Check(cv.Protection(bossId)=="","ward drops");
            await StopCombatAsync();
            finished=true;await session.Poll();session.OfferReward(long.MaxValue);LayoutMerc();
            Check(Count()==0&&session.RewardVisible&&descendants(tradePrompt!).OfType<TextBlock>()
                .Any(t=>t.Text=="BONE WARDEN DEFEATED"),"event cleanup and receipt");
            Capture("reward");
            MercButtons(tradePrompt!).Single(b=>Equals(b.Tag,"ui.primary")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            await session.Acknowledgement;Check(posts==5&&session.Waiting==0,"one receipt, no grave commands");
        }finally{
            if(combatOverlay!=null)await StopCombatAsync();
            session.ClearPhase();CloseTradePrompt();view.BoneArrival=null;view.ClearSelection();worldFeedback?.Stop();
            fieldEvents=null;api=prior;view.Actors=old;view.FieldEvents=[];view.ChangeZoom(zoom-view.Zoom);
            view.RefreshActorPositions(Environment.TickCount64);interactionNotice=saved;RefreshStatus();
        }
    }
}
