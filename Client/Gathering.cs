using System.Net;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    Gathering? gathering;

    sealed partial class Gathering
    {
        readonly MainWindow host;
        readonly WorldMap map;
        readonly string character;
        readonly CancellationToken ct;
        readonly GameApi? api;
        readonly GatherJournal? journal;
        readonly Dictionary<string,(long Due,int Failures)> pendingRetries=[];
        bool connected;
        string cell="",message="",messageId="";
        long nextRead,nextSkills,revision,nextDetails;
        bool reading,skillsLoading,skillsAgain,storageError;
        HashSet<string> unlocks=[];
        string? observed;
        internal bool Busy=>map.GatherBusy;
        bool Current=>host.gathering==this&&host.map==map&&character==host.MyCharacterId&&!ct.IsCancellationRequested;
        bool Outdoors=>Current&&host.indoor==null&&!host.VillageMode&&!host.AtBoss&&!host.InProcedural&&!host.changingRoom&&!map.Spectral;
        bool Eligible=>Outdoors&&api!=null&&(!host.preview||api.IsOfflineFixture)&&!host.CombatOwnsInput&&!host.tetherBusy&&!host.tetherMoving;

        internal Gathering(MainWindow host,WorldMap map,string? directory=null){
            this.host=host;this.map=map;api=host.api;character=host.MyCharacterId;
            ct=host.worldLifetime!.Token;
            if(api!=null&&(!host.preview||directory!=null&&api.IsOfflineFixture)){
                journal=new(api.BaseUri,api.UserId,character,directory);
                try{
                    map.PendingSites.Clear();
                    foreach(var request in journal.Read())map.PendingSites.Add(request.Spawn,request);
                }
                catch{storageError=true;}
            }
        }

        internal void Tick(){
            map.HideSites=!Outdoors;
            if(Environment.TickCount64>=nextDetails){ShowDetails();nextDetails=Environment.TickCount64+100;}
            bool healthy=host.world?.Connected==true&&host.presenceHealthy;
            if(healthy&&!connected){pendingRetries.Clear();nextRead=0;nextSkills=0;}
            connected=healthy;
            if(!Outdoors||host.CombatOwnsInput||host.preview||!healthy||
                host.acceptedCell is not {Length:>0} key)return;
            long now=Environment.TickCount64;
            if(cell!=key){
                cell=key;revision++;nextRead=0;map.Sites=[];
            }
            if(!skillsLoading&&now>=nextSkills)_=ReadSkills();
            if(!Busy&&!reading&&now>=nextRead)_=ReadCell(key);
            if(CanOpen&&!reading&&map.PendingSites.Count>0){
                foreach(var request in map.PendingSites.Values){
                    if(map.Site(request.Spawn) is not {} site||pendingRetries.GetValueOrDefault(request.ActionId).Due>now)continue;
                    map.SelectActor(WorldMap.GatherMarker(site));_=Submit(site,request,true);
                    break;
                }
            }
        }
        internal async Task ReadCell(string key){
            if(reading||api==null)return;
            long ticket=revision;
            reading=true;
            try{
                var data=await api.GetAsync($"/api/game/world/cells/{Uri.EscapeDataString(key)}/resources",ct);
                if(!Outdoors||ticket!=revision||!host.preview&&host.acceptedCell!=key||
                    !data.Str("characterId",character).Equals(character,StringComparison.OrdinalIgnoreCase)||
                    data.Str("worldCellKey",key)!=key||data.At("resources") is not JsonArray)return;
                map.Sites=GatherSite.Parse(data).ToArray();
                map.PresenceStatus=data.Str("presenceStatus","unknown");
                if(DateTimeOffset.TryParse(data.Str("serverTimeUtc"),out var server))map.GatherClock=server-DateTimeOffset.UtcNow;
                map.InvalidateVisual();
            }catch(Exception) { /* Independent of the movement and encounter state checks. */ }
            finally{if(Current)host.radar?.InvalidateVisual();reading=false;if(ticket==revision)nextRead=Environment.TickCount64+8000;}
        }
        string UnlockState(QuestSnapshot? state)=>string.Join("|",(state?.All??[]).Where(q=>unlocks.Contains(QuestSnapshot.Key(q)))
            .Select(q=>QuestSnapshot.Key(q)+":"+q.Str("status")).Order());
        internal void ObjectivesChanged(QuestSnapshot state){
            if(!state.CharacterId.Equals(character,StringComparison.OrdinalIgnoreCase))return;
            map.Objectives=state.Tracked.Where(q=>q.Str("status")!="claimed").Select(q=>q.At("target").Str("resourceDefinitionId"))
                .Where(k=>k!="").ToArray();
            var value=UnlockState(state);
            if(observed!=null&&value!=observed)nextSkills=0;
            if(skillsLoading&&observed!=value)skillsAgain=true;
            observed=value;
        }
        internal async Task ReadSkills(){
            if(api==null||skillsLoading)return;
            skillsLoading=true;
            try{
                var result=await api.GetAsync("/api/game/professions",ct);
                if(!Current||!result.Str("characterId").Equals(character,StringComparison.OrdinalIgnoreCase))return;
                var rows=result.Rows("professions").Where(n=>n.Str("professionId").ToLowerInvariant() is "mining" or "herbalism").ToArray();
                map.Learned=rows.Where(n=>n.Bool("isUnlocked")).Select(n=>n.Str("professionId")).ToHashSet(StringComparer.OrdinalIgnoreCase);
                unlocks=rows.Where(n=>!n.Bool("isUnlocked")).Select(n=>n.Str("unlockObjectiveDefinitionKey")).Where(s=>s!="").ToHashSet();
                observed=UnlockState(host.quests);
            }catch(Exception){ /* Retain this character's most recent successful response. */ }
            finally{if(Current)host.radar?.InvalidateVisual();skillsLoading=false;nextSkills=skillsAgain?0:Environment.TickCount64+30000;skillsAgain=false;}
        }
        bool CanOpen=>Eligible&&!Busy&&host.tradePrompt==null&&host.lanternDialog==null&&host.panels.Count==0;
        internal void Action(string id,string action){
            if(!Outdoors||map.SelectedSite is not {} site||site.Id!=id)return;
            if(action=="details"){map.DetailsSite=map.DetailsSite==id?"":id;ShowDetails();return;}
            if(!map.SiteActions(site).Any(a=>a.Enabled&&a.Id==action)||Busy)return;
            if(host.panels.Count!=0){host.ShowInteractionNotice("Close open windows before gathering.");return;}
            if(!CanOpen||journal==null||storageError){
                Error(site,storageError?"The saved gather could not be read. Check local storage.":"Gathering is unavailable right now.");return;
            }
            if(action=="recover"&&map.PendingSites.TryGetValue(id,out var pending))_=Submit(site,pending,true);
            else if(action=="gather")_=Begin(site);
        }
        async Task SyncPosition(){
            host.held.Clear();
            if(host.preview&&api?.IsOfflineFixture==true)return;
            while(host.sending||host.checkingReturn)await Task.Delay(15,ct);
            if(!Eligible||host.world is not {Connected:true} connection||host.movement is not {} movement)
                throw new InvalidOperationException("Waiting for the world connection.");
            if(connection.MovementBlock!=null)throw new InvalidOperationException(connection.MovementBlock);
            if(host.tether==null){
                var pos=movement.Position;
                var key=await connection.SendPresenceAsync(pos,movement.Heading,ct);
                if(!Eligible||host.world!=connection||host.tether!=null||movement.Position!=pos)throw new InvalidOperationException("Your position changed.");
                host.lastSent=pos;host.acceptedCell=key;host.moved=false;host.presenceHealthy=true;host.lastHeartbeat=DateTime.UtcNow;
            }
        }
        static string PathFor(string id)=>"/api/game/world/resources/"+Uri.EscapeDataString(id)+"/gather";
        static void Success(JsonNode result){
            if(!result.Bool("success"))throw new ApiException(HttpStatusCode.Conflict,result.Str("resultCode"),result.Str("message","Gathering failed."));
        }
        internal async Task Begin(GatherSite site){
            if(!CanOpen||journal==null||map.PendingSites.ContainsKey(site.Id)||storageError)return;
            map.GatherBusy=true;message="";
            try{
                var actionId=Guid.NewGuid().ToString();
                await SyncPosition();
                if(!Eligible||map.SelectedSite is not {} now||now.Id!=site.Id||!now.Ready(map.GatherNow)||!now.InReach(map.Position))return;
                var started=await api!.PostAsync(PathFor(site.Id)+"/interaction",new{clientActionId=actionId,inputMode="standard"},ct);
                if(!Eligible||host.tradePrompt!=null||map.SelectedSite?.Id!=site.Id||host.panels.Count!=0)return;
                Success(started);
                var session=started.Str("interactionSessionId");
                string profile=site.Mining?"mining_pickaxe_strike_v1":"herbalism_sickle_sweep_v1";
                if(session==""||!started.Str("interactionType",profile).Equals(profile,StringComparison.OrdinalIgnoreCase)||started.Int("requiredStrokeCount",3)!=3)
                    throw new InvalidOperationException("The server returned an unsupported gathering interaction.");
                Work(site,evidence=>{
                    if(!Current||map.PendingSites.ContainsKey(site.Id))return;
                    var request=new GatherRequest(site.Id,actionId,session,evidence);
                    try{journal.Save(request);}
                    catch{Error(site,"Could not save recovery data. Nothing was submitted.");return;}
                    map.PendingSites[site.Id]=request;
                    if(CanOpen)_=Submit(site,request,false);
                });
            }catch(Exception ex){if(Outdoors)Error(site,Failure(ex));}
            finally{map.GatherBusy=false;map.InvalidateVisual();if(Current)ShowDetails();}
        }
        void Forget(GatherRequest request){
            map.PendingSites.Remove(request.Spawn);pendingRetries.Remove(request.ActionId);
            try{journal!.Remove(request);}catch{storageError=true;}
        }
        internal async Task Submit(GatherSite site,GatherRequest request,bool recover){
            if(!CanOpen||journal==null||map.PendingSites.GetValueOrDefault(site.Id)!=request||request.Spawn!=site.Id)return;
            map.GatherBusy=true;message="";
            int attempts=pendingRetries.GetValueOrDefault(request.ActionId).Failures;
            pendingRetries[request.ActionId]=(long.MaxValue,attempts);
            try{
                await SyncPosition();
                if(!Eligible)return;
                var result=await api!.PostAsync(PathFor(site.Id),request.Body(),ct);
                if(!Current)return;
                Success(result);
                var reward=result.At("reward")??throw new InvalidOperationException("Waiting for your gather receipt.");
                if(reward.At("yieldItems")==null&&reward.Str("itemDefinitionId")=="")throw new InvalidOperationException("Incomplete gather receipt.");
                Forget(request);revision++;
                if(DateTimeOffset.TryParse(reward.Str("availableAt",result.Str("availableAt")),out var until))
                    map.Sites=map.Sites.Select(s=>s.Id==site.Id?s with{Until=until,Available=false,ServerRange=false}:s).ToArray();
                if(Outdoors&&!host.CombatOwnsInput&&host.tradePrompt==null){
                    map.ClearSelection();
                    Receipt(site,reward,recover||result.Bool("isReplay"));
                }
                nextSkills=0;
                if(!host.preview)_=RefreshAfterReward();
            }catch(Exception ex){
                if(!Current)return;
                if(ex is ApiException failure&&GatherRequest.Definitive(failure.Code))Forget(request);
                if(Outdoors)Error(site,Failure(ex)+(map.PendingSites.ContainsKey(site.Id)?" Saved. Click the node again to retry.":""));
            }finally{
                if(map.PendingSites.ContainsKey(request.Spawn)){
                    long now=Environment.TickCount64;
                    pendingRetries[request.ActionId]=(attempts switch{0=>now+3000,1=>now+12000,2=>now+30000,_=>long.MaxValue},attempts+1);
                }
                map.GatherBusy=false;nextRead=0;map.InvalidateVisual();if(Current)ShowDetails();
            }
        }
        internal void DungeonReward(bool mine,JsonNode reward,bool replay){
            nextSkills=0;
            if(host.tradePrompt==null)Receipt(mine,reward,replay);
            else host.ShowInteractionNotice("Gather confirmed. Check your inventory.");
            if(!host.preview)_=RefreshAfterReward();
        }
        async Task RefreshAfterReward(){
            _=host.RefreshQuestsAsync(true);
            try{
                var inventory=await api!.GetAsync(GameplayPath("Inventory"),ct);
                if(!Current)return;
                await host.RefreshGameplayAsync(host.worldGeneration,ct,null,inventory);
            }catch(Exception){if(Current)host.ShowInteractionNotice("Gather confirmed. Reopen your inventory to refresh.");}
        }
        static string Failure(Exception ex)=>(ex as ApiException)?.Code switch{
            "resource_cooldown_active"=>"This resource is still recovering.",
            "resource_out_of_range"=>"Move closer to the resource.",
            "interaction_expired"=>"The interaction expired. Start gathering again.",
            "invalid_interaction_evidence" or "interaction_conflict"=>"The interaction could not be verified. Start again.",
            _=>ex is ApiException or InvalidOperationException?ex.Message:"Could not reach the game server."
        };
    }
}
