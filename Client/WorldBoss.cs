using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    bool AtBoss=>finder?.AtBoss==true;
    bool BlockBossTravel(){
        if(!AtBoss)return false;
        ShowInteractionNotice("Leave the World Boss encounter before travelling.");return true;
    }
    sealed partial class FinderSession
    {
        string stageId="",lastLeft="",startAllowed="",priorEvent="",priorState="",announced="";
        long nextStage,nextMarker,lastMove,stageReceived,markerReceived,nextRender;
        bool readingStage,readingMarker,acting,arrival;
        JsonNode? stage,marker;
        Vector? offset;
        internal bool AtBoss=>stageId!="";
        internal bool Positioned=>offset!=null;
        internal static bool Ritual(JsonNode item)=>item.Str("itemDefinitionId") is
            "world_boss.ritual.cinder_lure" or "world_boss.ritual.hollow_standard" or "world_boss.ritual.skyward_seal" or "frostlight.idol";

        const string RitualDoc="WorldPrompts.editor.json";
        void RitualMessage(string title,string message){
            if(!Current)return;
            if(host.tradePrompt!=null||host.CombatOwnsInput){host.ShowInteractionNotice(message);return;}
            Prompt("ui1069",message,host.CloseTradePrompt,doc:RitualDoc,title:title);
        }
        bool CanSummon(){
            if(Active&&!AtBoss&&host.indoor==null&&!acting&&!host.gameplayBusy)return true;
            RitualMessage("Cannot summon yet",acting||host.gameplayBusy
                ?"Another action is still in progress. Wait for it to finish."
                :"Return to the open world before summoning a World Boss.");
            return false;
        }
        internal void ConfirmRitual(JsonNode item){
            if(host.tradePrompt!=null||!Ritual(item)||!CanSummon())return;
            host.CloseHudMenu(false);
            string itemId=item.Str("inventoryItemId"),name=item.Str("name");
            long itemRevision=item.Long("rowVersion");
            var bag=host.panels.GetValueOrDefault("Inventory");
            FrameworkElement? confirmation=null;
            void Accept(){
                // A queued click must never submit a second ritual or dismiss another prompt.
                if(!Open||window!=confirmation)return;
                host.CloseTradePrompt();
                if(!CanSummon())return;
                if(bag==null||host.panels.GetValueOrDefault("Inventory")!=bag||string.IsNullOrWhiteSpace(itemId)){
                    RitualMessage("Check your bag","Reopen your bag and select the summoning item again.");
                    return;
                }
                Pending=SubmitRitual(new{itemId,itemRevision},bag);
            }
            Prompt("ui1059","This calls a World Boss at your location and alerts online players. Groups have five minutes to assemble.",
                host.CloseTradePrompt,Accept,RitualDoc,"Use "+name+"?");
            confirmation=window;
        }
        async Task SubmitRitual(object payload,Border bag){
            acting=host.gameplayBusy=true;
            RitualMessage("Summoning World Boss","Waiting for the server. Closing this message will not cancel the summon.");
            var waiting=window;
            void FinishWaiting(){if(Open&&window==waiting)host.CloseTradePrompt();}
            try{
                var result=await client.PostAsync(Bosses+"/ritual-summon",payload,token);
                if(!Current)return;
                var evt=result.At("activeEvent");
                if(evt.Str("id")=="")throw new InvalidDataException("Missing ritual confirmation.");
                FinishWaiting();
                if(host.panels.GetValueOrDefault("Inventory")==bag)host.ClosePanel("Inventory");
                host.ShowInteractionNotice(evt.At("boss").Str("name","World Boss")+" summoned.");
                nextMarker=0;
                var notice=LoadNotice(++noticeSerial,false);
                try{await client.GetAsync(BagApi,token);}
                catch(Exception){ /* A failed refresh cannot undo an accepted ritual. */ }
                await notice;
            }catch(Exception ex){
                if(!Current)return;
                FinishWaiting();
                if(ex is ApiException api && (int)api.Status is >=400 and <500 && api.Status!=HttpStatusCode.RequestTimeout)
                    RitualMessage("Cannot summon",api.Message);
                else{
                    if(host.panels.GetValueOrDefault("Inventory")==bag)host.ClosePanel("Inventory");
                    RitualMessage("Summon unconfirmed","Check your bag and the World Boss notice before trying again. The server may have used the item.");
                    nextMarker=0;
                    await LoadNotice(++noticeSerial,false);
                }
            }finally{acting=false;if(Current)host.gameplayBusy=false;}
        }
        async Task Summon(string route,object payload){
            if(!Active||acting||AtBoss||host.indoor!=null)return;
            acting=true;
            try{
                await client.PostAsync(Bosses+"/"+route,payload,token);
                if(!Current)return;
                nextMarker=0;acting=false;
                await LoadNotice(++noticeSerial,true);
            }catch(Exception ex){if(Current)host.ShowInteractionNotice(ex.Message);}
            finally{acting=false;}
        }
        async Task TestOptions(int serial){
            bool Valid()=>Active&&noticeSerial==serial&&host.tradePrompt==null&&host.indoor==null&&!AtBoss;
            try{
                var data=await client.GetAsync(Bosses+"/testing",token);
                if(!Valid())return;
                var choices=data.Rows("bosses").Where(b=>b.Str("key")!="").ToArray();
                if(choices.Length==0){host.ShowInteractionNotice("No World Boss is currently gathering groups.");return;}
                void Pick(string key){
                    host.CloseTradePrompt();
                    var origin=host.movement!.Position;
                    Pending=Summon("testing",new{bossKey=key,origin=new{latitude=origin.Latitude,longitude=origin.Longitude,
                        accuracyMeters=20,capturedAt=DateTimeOffset.UtcNow}});
                }
                Options("ui1327",choices.Select(b=>(b.Str("name"),(Action)(()=>Pick(b.Str("key"))))),host.CloseTradePrompt);
            }catch(ApiException e)when(e.Status is HttpStatusCode.Forbidden or HttpStatusCode.NotFound){
                if(Valid())host.ShowInteractionNotice("No World Boss is currently gathering groups.");
            }
        }
        void StaffOptions(string id,string name,int count,bool join){
            if(host.tradePrompt!=null)return;
            // GameplayPromptDialog appends conditional controls from Window · Form controls.
            var frame=host.catalog.Node(Prompts,"ui1322")!.DeepClone();
            var ui=new SharedUi(host.catalog,Prompts,"Phone",frame.Str("when"));
            ui.Values["ui.title"]=name;ui.Values["ui.message"]=$"{count} at the boss. Starting now locks the roster.";
            ui.Actions["ui.negative"]=host.CloseTradePrompt;
            var extra=new SharedUi(host.catalog,TradeDoc,"Phone");
            var rows=frame.Rows("children").ToList();
            double y=frame.Num("h")-6;
            void Append(string nodeId,string text,Action click){
                var button=host.catalog.Node(TradeDoc,nodeId)!.DeepClone();
                button["y"]=y;y+=button.Num("h")+10;
                rows.Add(button);ui.ChildDocuments[nodeId]=extra;
                extra.Values[button.Str("binding")]=text;
                extra.Actions[button.Str("binding")]=()=>{host.CloseTradePrompt();click();};
            }
            if(join)Append("ui329Body","Group Finder",()=>Pending=OpenLobby(id));
            Append("ui331Body","Start Now",()=>Pending=StartNow(id));
            frame["h"]=y+6;ui.Collections["ui.frame"]=()=>rows;
            Present("ui1322",ui,frame,host.CloseTradePrompt);
        }
        async Task StartNow(string id){
            if(!Active||acting||startAllowed!=id||id==""||AtBoss&&(stageId!=id||!Staging||stage.Int("atSite")<1))return;
            acting=true;RenderStage();
            try{
                await client.SendAsync(HttpMethod.Post,Bosses+"/"+Enc(id)+"/start-now",ct:token);
                if(!Current)return;
                startAllowed="";nextMarker=0;
            }catch(Exception ex){if(Current)host.ShowInteractionNotice(ex.Message);}
            finally{acting=false;if(Active){nextStage=0;RenderStage();if(!AtBoss)Notice();}}
        }
        void BossTick(long now){
            if(now>=nextMarker&&!readingMarker)_=ReadMarker();
            if(now>=nextRender){nextRender=now+250;ShowMarker();RenderStage();}
            if(AtBoss&&!acting&&!readingStage&&now>=nextStage)Pending=SyncStage();
        }
        internal async Task ReadMarker(){
            readingMarker=true;
            try{
                var data=await client.GetAsync(Bosses+"/map",token);
                if(!Active||host.indoor!=null)return;
                marker=data;markerReceived=Environment.TickCount64;
                ShowMarker();
                var evt=data.At("marker").At("event");
                if(!AtBoss&&boss==""&&evt.Str("id")!=""&&evt.Str("id")!=announced&&evt.Str("id")!=lastLeft&&
                    Time(evt,"closesAt")>Time(data,"serverTimeUtc"))Notice();
            }catch(Exception){ /* Optional public overlay. Retry on the next marker poll. */ }
            finally{readingMarker=false;nextMarker=Environment.TickCount64+4000;}
        }
        string played="",releasedCombat="";
        void ShowMarker(){
            if(!Current||host.map==null)return;
            var fight=stage.At("fight");
            bool useStage=stage!=null&&(fight==null||fight.Str("state")=="active");
            var source=useStage?stage:marker.At("marker");
            var evt=useStage?stage.At("activeEvent"):source.At("event");
            var timing=useStage?stage:marker;
            if(evt==null||host.indoor!=null||host.VillageMode&&!Positioned||!Site(source,out var site)||
                !useStage&&evt.Str("id")==stageId){host.map.BossMarker(null);return;}
            var clock=Time(timing,"serverTimeUtc").AddMilliseconds(Environment.TickCount64-(useStage?stageReceived:markerReceived));
            if(evt.At("endsAt")!=null&&Time(evt,"endsAt")<=clock){host.map.BossMarker(null);return;}
            var hp=useStage?fight:source;
            var info=new BossMapMarker(evt,site,clock,Positioned?stage.Num("radiusMeters"):0,
                hp.At("health")==null?null:hp.Int("health"),hp.Int("maximumHealth"));
            host.map.BossMarker(info);
            if(played!=evt.Str("id")&&info.Age is >=0 and <=4&&host.map.Position.Distance(site)<=100){
                played=evt.Str("id");host.audio.WorldEffect(info.Frost?"ritual_frostlight":info.Cinder?"ritual_cinder_awakening":"ritual_hollow_muster");
            }
        }
        static bool Site(JsonNode? source,out GeoPoint point){
            var site=source.At("site");
            point=new(site.Num("latitude",double.NaN),site.Num("longitude",double.NaN));
            return point.Valid;
        }
        internal async Task EnterStage(string id,bool teleport){
            if(!Active||host.indoor!=null||AtBoss||id==""||id==lastLeft)return;
            if(host.villageWalk!=null)await host.ChangeVillage(false);
            if(!Active||host.indoor!=null||AtBoss||host.VillageMode)return;
            if(host.tether!=null||host.tetherBusy){host.ShowInteractionNotice("Return from the party visit to enter the encounter.");return;}
            stageId=id;lastLeft="";arrival=teleport;invitation=null;noticeSerial++;
            host.ClearSocialNotice();host.held.Clear();host.tetherRevision++;
            await SyncStage();
            if(Active&&AtBoss&&priorEvent!=id)Notice();
        }
        internal async Task SyncStage(){
            if(!Active||!AtBoss||readingStage||acting)return;
            string id=stageId;
            bool Valid()=>Active&&stageId==id&&!acting;
            var sent=offset;
            var body=new JsonObject();
            if(sent is {} point)body["position"]=new JsonObject{["east"]=point.X,["north"]=point.Y};
            readingStage=true;
            try{
                var data=await client.PostAsync(Bosses+"/"+Enc(id)+"/stage",body,token);
                if(!Valid())return;
                if(data.At("activeEvent").Str("id")!=id||!Site(data,out var site)||data.Num("radiusMeters")<=0)
                    throw new InvalidOperationException("Invalid World Boss site.");
                var fight=data.At("fight");
                if(stage.At("fight") is {} previous&&(fight==null||fight.Long("revision")<previous.Long("revision")))return;
                var local=data.At("position");
                bool inside=Positioned;
                if(local==null)offset=null;
                else if(offset==sent)offset=new Vector(local.Num("east"),local.Num("north"));
                stageReceived=Environment.TickCount64;stage=data;
                if(offset is {} pos){
                    offset=Clamp(pos,data.Num("radiusMeters"));
                    if(!inside){
                        host.map!.ClearSelection();host.map.Position=BossMapMarker.At(site,offset.Value);host.map.CenterCamera();
                        if(arrival){
                            host.audio.Play("TELEPORT");host.worldFeedback?.Show("ASTRAL",host.map.PlayerEffectPoint,false);
                            host.worldFeedback?.Show("HEALING",host.map.PlayerEffectPoint,false,delay:180);
                        }
                        arrival=false;
                    }
                    host.lastHeartbeat=DateTime.MinValue;
                }else if(inside)RestoreMap();
                ShowMarker();RenderStage();
                if(fight.Str("state")=="active"&&fight.Str("combatSessionId") is {Length:>0} session)
                    await OpenRaid(id,session);
            }catch(ApiException ex)when(ex.Status==HttpStatusCode.NotFound){
                if(Valid()){FinishStage();host.ShowInteractionNotice(ex.Message);}
            }catch(Exception ex){
                if(Valid()){
                    // No coordinates have been accepted. Keep travel available if initial entry fails.
                    if(stage==null){stageId="";arrival=false;priorEvent="";nextMarker=0;}
                    host.ShowInteractionNotice(ex.Message);RenderStage();
                }
            }
            finally{
                readingStage=false;
                long now=Environment.TickCount64;
                nextStage=now+(now-lastMove<750?460:950);
            }
        }
        static Vector Clamp(Vector p,double radius)=>p.Length>radius?p*(radius/p.Length):p;
        internal void MoveBoss(Vector input,double dt){
            if(offset is not {} pos||!Site(stage,out var site)||acting)return;
            if(input.Length>1)input.Normalize();
            // Android uses half a 2.4 m joystick step every 180 ms in staging.
            var next=Clamp(pos+input*(1.2/.180*dt),stage.Num("radiusMeters"));
            if(next!=pos){
                offset=next;lastMove=Environment.TickCount64;
                host.map!.SetInputFacing(input.X);
                if(!readingStage&&nextStage>lastMove+460)nextStage=lastMove;
            }
            host.map!.FollowWalk(BossMapMarker.At(site,next),dt);
        }
        async Task OpenRaid(string id,string session){
            if(!Active||session==releasedCombat)return;
            host.combatStarting=true;
            try{
                var data=CombatApi.Snapshot(await client.GetAsync(CombatApi.Path(session),token));
                if(!Current||id!=stageId||host.combatOverlay!=null)return;
                if(data.Str("combatSessionId")!=session||!CombatApi.CanAccept(null,data,owner))
                    throw new InvalidOperationException("Waiting for your World Boss combat session.");
                if(CombatProgress.Departure(data!,owner) is {} notice){
                    host.combatStarting=false;releasedCombat=session;
                    await LeaveStage();
                    if(Current&&!AtBoss)host.ShowInteractionNotice(notice);
                    return;
                }
                host.combatSpawn=id;
                await host.OpenCombatAsync(data!,host.worldGeneration,token);
            }catch(Exception ex){if(Current)host.ShowInteractionNotice(ex.Message);}
            finally{if(Current){host.combatStarting=false;RenderStage();}}
        }
        internal async Task AfterCombat(string status){
            if(status is "victory" or "defeat" or "defeated" or "abandoned" or "withdrawn" or "retreated"){
                releasedCombat=stage.At("fight").Str("combatSessionId");
                await LeaveStage();
            }
            else nextStage=0;
        }
        internal async Task LeaveStage(){
            if(!Current||!AtBoss||acting||host.CombatOwnsInput)return;
            acting=true;host.held.Clear();RenderStage();
            try{
                await client.SendAsync(HttpMethod.Delete,Bosses+"/"+Enc(stageId)+"/stage",ct:token);
                if(Current)FinishStage();
            }catch(ApiException ex)when(ex.Status==HttpStatusCode.NotFound){if(Current)FinishStage();}
            catch(Exception ex){if(Current)host.ShowInteractionNotice(ex.Message);}
            finally{acting=false;if(Current)RenderStage();}
        }
        void RestoreMap(){
            host.held.Clear();host.map!.Position=host.movement!.Position;host.map.CenterCamera();
            host.lastHeartbeat=host.lastActors=DateTime.MinValue;host.moved=true;host.RefreshStatus();
        }
        void FinishStage(){
            bool restore=Positioned;
            lastLeft=stageId;stageId="";
            if(restore)RestoreMap();
            stage=null;offset=null;startAllowed=releasedCombat="";nextMarker=0;
            host.nextTether=0;host.nextSocialRefresh=DateTime.MinValue;
            ShowMarker();RenderStage();
        }
    }
}
