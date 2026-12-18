using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

// A reconnect hint is only a lookup key. Never resume a run from cached state.
internal sealed class DungeonHint(Uri server,string owner,string? directory=null)
{
    readonly string file=Path.Combine(directory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IRLMMO.Desktop","Dungeons"),Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(server.AbsoluteUri+"\n"+owner.ToLowerInvariant())))+".txt");
    internal string Read(){
        try{return File.Exists(file)&&Guid.TryParse(File.ReadAllText(file),out var id)?id.ToString():"";}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return "";}
    }
    internal void Save(string id){
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp=file+".tmp";File.WriteAllText(temp,id);File.Move(temp,file,true);
    }
    internal void Forget(string id){if(Read().Equals(id,StringComparison.OrdinalIgnoreCase))File.Delete(file);}
}

public sealed partial class MainWindow
{
    ProceduralSession? procedural;
    bool InProcedural=>procedural?.Inside==true;

    sealed partial class ProceduralSession(MainWindow host,GameApi client,string owner,CancellationToken token,DungeonHint hint)
    {
        const string Base="/api/game/world/dungeons/";
        const string Admissions=Base+"admissions/";
        bool Live=>host.procedural==this&&!token.IsCancellationRequested&&host.MyCharacterId==owner;
        bool Outdoor=>Live&&!host.InRoom&&host.run==null&&!host.AtBoss&&!host.VillageMode&&!host.changingFloor;
        WorldMap Map=>host.map!;
        static bool Same(string a,string b)=>a!=""&&a.Equals(b,StringComparison.OrdinalIgnoreCase);
        static string Site(JsonNode? row)=>row.Str("dungeonSiteId");
        static string Publication(JsonNode? row)=>row.Str("dungeonThemedLayoutPublicationId");
        static bool Identity(JsonNode? a,JsonNode? b)=>new[]{"dungeonSiteId","dungeonThemedLayoutPublicationId","dungeonLayoutPlacementPlanId","dungeonLayoutId"}
            .All(k=>Same(a.Str(k),b.Str(k)))&&a.Int("publicationVersion")==b.Int("publicationVersion")&&
            a.Str("displayName")!=""&&a.Str("displayName")==b.Str("displayName")&&a.Str("themeId")!=""&&a.Str("themeId")==b.Str("themeId");
        string Party=>host.partyState.At("party").Str("partyId",ready.Str("partyId"));
        internal bool Inside=>admission!=""&&!Away;
        internal bool Active=>admission!="";
        internal string Name=>identity.Str("displayName","Dungeon");
        bool Away=>recovery.Str("status")=="departure_warning";
        bool Guidance=>Away||recovery.Bool("requiresPhysicalRecovery")||recovery.Str("status")=="recovering";
        string admission="",party="",site="",watched="",error="";
        bool scaleToLeader;
        readonly Dictionary<string,(string Publication,string Key,bool Scaled)> attempts=new(StringComparer.OrdinalIgnoreCase);
        JsonNode? marker,ready,identity,recovery,candidate;
        bool discovering,starting,refreshing,reading,writing,restoring;
        int revision,readSerial;
        long nextRead,nextSignal=long.MaxValue,lastSignal,nextDiscovery,nextRecovery,deadline;
        internal Task Pending {get;private set;}=Task.CompletedTask;
        internal void Connect(){
            if(!Outdoor)return;
            watched="";Watch(ready.Str("partyId"));
            if(Active||hint.Read()!="")Pending=Recover();
        }
        internal void Presence(){
            if(!Outdoor||completion!=null||starting||restoring||host.CombatOwnsInput)return;
            long now=Environment.TickCount64;
            if(now>=nextRecovery&&(Active||hint.Read()!="")){Pending=Recover();return;}
            if(!Active&&!discovering&&now>=nextDiscovery)Pending=Discover();
        }
        internal async Task Discover(){
            if(!Outdoor||discovering||Active||completion!=null)return;
            discovering=true;nextDiscovery=Environment.TickCount64+5000;
            try{
                var data=await client.GetAsync(Base+"nearby",token);
                if(!Outdoor||Active||completion!=null||!Same(data.Str("characterId"),owner))return;
                var sites=data.Str("presenceStatus").Equals("current",StringComparison.OrdinalIgnoreCase)
                    ?data.Rows("dungeons").Where(m=>Site(m)!=""&&WorldMap.Entrance(m).Valid).ToArray():[];
                Map.Entrances=sites;Map.InvalidateVisual();
                if(!starting&&site!=""&&!sites.Any(m=>Same(Site(m),site)))Close();
            }catch(Exception){/* Optional discovery. Keep the last successful projection. */}
            finally{discovering=false;}
        }
        internal void Select(JsonNode entrance){
            if(!Outdoor||Active||completion!=null||starting||restoring||host.tradePrompt!=null||host.CombatOwnsInput)return;
            marker=entrance;site=Site(entrance);revision++;ready=null;error="";
            scaleToLeader=attempts.GetValueOrDefault(site).Scaled;
            Pending=Refresh(true);
        }
        internal void Tick(long now){
            if(!Live)return;
            if(!Outdoor){
                if(site!="")Close();
                if(Map.Entrances.Length!=0){Map.Entrances=[];Map.InvalidateVisual();}
                return;
            }
            if(host.CombatOwnsInput)return;
            if(completion!=null){PresentCompletion();return;}
            if((refreshRecovery||deadline>0&&now>=deadline)&&!reading&&!writing){
                refreshRecovery=false;deadline=Away?now+15000:0;Pending=Recover();
            }
            if(site!=""&&!starting&&!refreshing&&(now>=nextRead||now>=nextSignal)){
                lastSignal=now;nextSignal=long.MaxValue;Pending=Refresh(false);
            }
            if(Inside&&settleAt!=0&&now>=settleAt&&!reading&&!writing){
                settleAt=0;nextContent=0;Pending=Recover();
            }
            if(Inside&&now>=nextContent&&!LoadingContent&&(!Map.DungeonPaused||Map.DungeonDefinition==null))Pending=Content();
        }
        void Close(){if(site!="")host.CloseTradePrompt();}
        void Dismiss(){
            revision++;site="";marker=ready=null;refreshing=false;nextSignal=long.MaxValue;Watch("");
        }
        void Watch(string id){
            if(host.socialHub is not {State:HubConnectionState.Connected} hub||id==watched)return;
            async Task Send(string command,Guid value){
                try{await hub.InvokeAsync(command,value,token);}catch(Exception){/* Fall back to polling. */}
            }
            if(Guid.TryParse(watched,out var old))_=Send("UnwatchDungeonEntrance",old);
            watched=id;
            if(Guid.TryParse(id,out var current))_=Send("WatchDungeonEntrance",current);
        }
        internal void Signal(string name,JsonNode data){
            if(!Outdoor)return;
            if(name=="DungeonAdmissionStarted"){
                var a=data.At("admission");
                if(Same(a.Str("partyId"),Party)&&!Active&&a!=null)Admit(a);
            }else if(name=="DungeonProgressionChanged"){
                string signaled=data.Str("dungeonAdmissionId").Trim();
                if(!Active||!Same(Publication(data).Trim(),Publication(identity))||
                    signaled!=""&&!Same(signaled,admission))return;
                // The broadcast invalidates both reads. Only recovery can close an admission.
                failures=0;nextContent=0;refreshRecovery=true;
            }else if(site!=""&&(name=="PartyStateChanged"||Same(data.Str("partyId"),ready.Str("partyId",Party)))){
                var due=Math.Max(Environment.TickCount64+350,lastSignal+1500);
                nextSignal=Math.Min(nextSignal,due);
            }
        }
        async Task Refresh(bool visible){
            if(!Outdoor||site==""||starting||refreshing)return;
            int rev=revision;refreshing=true;
            if(visible){error="";Render();}
            try{
                var result=await client.GetAsync(Base+Enc(site)+"/readiness",token);
                if(!Outdoor||revision!=rev||starting)return;
                if(!Same(Site(result.At("dungeon")),site)||Publication(result.At("dungeon"))==""||result.At("members") is not JsonArray)
                    throw new InvalidDataException("Readiness belongs to a different entrance.");
                if(!Retry&&ready.Str("partyId")!=result.Str("partyId"))scaleToLeader=false;
                ready=result;error="";Watch(result.Str("partyId"));
                if(!Retry&&(!Leader||!ready.Bool("supportsLevelScaling")))scaleToLeader=false;
            }catch(Exception e){if(Live&&revision==rev&&(visible||ready==null))error="Readiness refresh failed: "+e.Message;}
            finally{
                if(Live&&revision==rev){
                    refreshing=false;nextRead=Environment.TickCount64+15000;
                    if(Outdoor&&!starting)Render();
                }
            }
        }

        JsonNode? Me=>ready.Rows("members").FirstOrDefault(m=>m.Bool("isActivator"));
        static bool Exhausted(JsonNode? m)=>m.Str("readinessCode")=="dungeon_fatigue_exhausted";
        bool Leader=>Me.Str("partyRole")=="leader"&&!Exhausted(Me);
        bool CanStart=>Leader&&ready.Bool("canActivate")&&!starting&&!refreshing;
        bool Retry=>attempts.ContainsKey(site);
        async Task Start(){
            if(!Outdoor||Active||completion!=null||site==""||!CanStart)return;
            if(!Retry)attempts[site]=(Publication(ready.At("dungeon")),Guid.NewGuid().ToString(),scaleToLeader&&ready.Bool("supportsLevelScaling"));
            var (publication,key,scaled)=attempts[site];
            var expectedSite=site;var expectedParty=ready.Str("partyId");
            starting=true;error="";Render();
            bool rejected=false;
            try{
                if(host.tether==null&&!host.preview){
                    if(host.world is not {Connected:true} world||host.movement is not {} movement)
                        throw new InvalidOperationException("World connection lost.");
                    await world.SendPresenceAsync(movement.Position,movement.Heading,token);
                }
                if(!Outdoor||Active||site!=expectedSite)return;
                object intent=scaled?new{clientActionId=key,scaleToLeader=true}:new{clientActionId=key};
                var data=await client.PostAsync(Base+Enc(publication)+"/activate",intent,token);
                if(!Live||Active||attempts.GetValueOrDefault(expectedSite).Key!=key)return;
                var result=data.At("admission");
                if(result==null||!Same(result.Str("clientActionId"),key)||!Same(result.Str("partyId"),expectedParty)||
                    !Same(Site(result.At("dungeon")),expectedSite)||!Same(Publication(result.At("dungeon")),publication)||!Admit(result))
                    throw new InvalidDataException("The returned admission did not match this party and attempt.");
            }catch(ApiException e) when((int)e.Status is >=400 and <500){
                rejected=true;attempts.Remove(expectedSite);error="Activation rejected: "+e.Message;
                if(Live)host.ShowInteractionNotice(error);
            }catch(Exception e){error="Activation response interrupted: "+e.Message+" Retry Start to resolve the same attempt.";}
            finally{
                starting=false;
                if(Outdoor&&site==expectedSite&&!Active){
                    if(rejected)await Refresh(false);else Render();
                }
            }
        }
        bool Admit(JsonNode a){
            string id=a.Str("dungeonAdmissionId");var dungeon=a.At("dungeon");
            if(!Outdoor||Active||completion!=null||restoring||ended.Contains(id)||!Guid.TryParse(id,out _)||!Identity(dungeon,dungeon)||a.At("members") is not JsonArray)return false;
            string source=Site(dungeon);
            if(attempts.TryGetValue(source,out var pending)&&Same(pending.Key,a.Str("clientActionId")))attempts.Remove(source);
            if(!a.Rows("members").Any(m=>Same(m.Str("characterId"),owner))){
                candidate=a;Close();host.ShowInteractionNotice("Dungeon run is active. Reach the entrance to request late join.");return true;
            }
            SetActive(a,null);
            Pending=LoadAdmission();
            return true;
        }
        async Task LoadAdmission(){
            await Content();
            if(Outdoor&&Active)await Recover();
        }

        void SetActive(JsonNode a,JsonNode? state){
            bool entering=!Active,wasInside=Inside,wasPaused=Map.DungeonPaused;
            admission=a.Str("dungeonAdmissionId");identity=a.At("dungeon");party=a.Str("partyId");recovery=state;
            candidate=null;Close();Map.Entrances=[];Map.DungeonTitle=Inside?Name:"";
            if(entering){
                try{hint.Save(admission);}catch(Exception e){host.ShowInteractionNotice("Could not save reconnect key. "+e.Message);}
                Map.ClearSelection();Map.CenterCamera();host.held.Clear();
            }
            Map.SetDungeonZoom(Inside,reset:entering);
            Map.DungeonRecovery=Guidance?state?.At("recoveryPoint"):null;
            Map.DungeonPaused=Guidance||state?.At("canParticipate")!=null&&!state.Bool("canParticipate");
            if(wasInside!=Inside||wasPaused!=Map.DungeonPaused||entering){
                contentRevision++;nextContent=0;failures=0;
                population.Hide();Map.SetDungeonActors([]);
                if(!host.CombatOwnsInput)host.audio.Music(Inside?"music_necropolis":"music_reborn");
            }
            deadline=0;
            if(Away){
                // The server may still report a warning at the deadline. Only a fresh
                // recovery result may end the run, even after a failed deadline read.
                long delay=15000;
                if(DateTimeOffset.TryParse(state.Str("departureWarningExpiresAtUtc"),out var expires)&&
                    DateTimeOffset.TryParse(state.Str("serverTimeUtc"),out var now)&&expires>now)
                    delay=(long)Math.Ceiling((expires-now).TotalMilliseconds);
                deadline=Environment.TickCount64+delay;
            }
            Map.InvalidateVisual();host.RefreshStatus();
        }
        void Clear(string id,bool keepHint=false){
            bool terminal=Active||keepHint;
            if(terminal)ended.Add(id);
            if(!keepHint){
                try{hint.Forget(id);}catch(Exception e){host.ShowInteractionNotice(e.Message);}
            }
            if(site!="")Close();
            Map.ClearSelection();host.held.Clear();
            Map.Entrances=[];nextContent=0;nextRecovery=0;
            reading=writing=restoring=false;recovery=identity=candidate=null;admission=party="";deadline=0;readSerial++;
            Map.DungeonTitle=Map.DungeonError="";Map.DungeonPaused=false;
            Map.DungeonRecovery=Map.DungeonDefinition=Map.DungeonProgress=null;
            contentRevision++;population.Reset();refreshRecovery=false;Map.SetDungeonActors([]);failures=0;settleAt=0;
            if(!host.CombatOwnsInput)host.audio.Music("music_reborn");
            Map.SetDungeonZoom(false,reset:terminal);Map.InvalidateVisual();nextDiscovery=0;host.RefreshStatus();
        }
        internal Task Command(string op)=>Pending=Recover(op,true);
        async Task Recover(string op="recovery",bool manual=false){
            if(!Outdoor||completion!=null||writing||starting&&!Active)return;
            bool mutate=op!="recovery",late=op=="late-join";
            if(late&&(Active||candidate==null||!Same(Party,candidate.Str("partyId"))))return;
            string id=late?candidate.Str("dungeonAdmissionId"):Active?admission:hint.Read();
            if(!Guid.TryParse(id,out _)||ended.Contains(id)||reading&&!mutate)return;
            bool fromHint=!Active&&!late;
            if(fromHint&&mutate)return;
            int serial=++readSerial;
            reading=true;writing=mutate;restoring=fromHint;nextRecovery=Environment.TickCount64+15000;
            bool Current()=>Outdoor&&serial==readSerial&&(late?!Active&&Same(Party,candidate.Str("partyId")):
                fromHint?!Active&&Same(hint.Read(),id):Same(admission,id));
            bool reread=false;
            try{
                string path=Admissions+Enc(id)+"/"+op;
                var data=mutate?await client.SendAsync(HttpMethod.Post,path,ct:token):await client.GetAsync(path,token);
                if(!Current())return;
                var state=data.At("recovery");var point=state.At("recoveryPoint");var dungeon=state.At("dungeon");
                if(state==null||!Same(state.Str("characterId"),owner)||!Same(state.Str("dungeonAdmissionId"),id)||
                    !Same(point.Str("kind"),"entrance")||!Same(Site(point),Site(dungeon))||!Identity(dungeon,dungeon)||
                    state.Str("partyId")==""||(!fromHint&&(!Same(state.Str("partyId"),late?Party:party)||
                    !Identity(dungeon,late?candidate.At("dungeon"):identity)))){
                    if(fromHint)hint.Forget(id);
                    throw new InvalidDataException("The server returned a different character, entrance or admission.");
                }
                if(state.Long("stateVersion")<0||state.Long("stateVersion")<recovery.Long("stateVersion"))return;
                if(!bool.TryParse(state.Str("canParticipate"),out _)||!bool.TryParse(state.Str("completionEligible"),out _))
                    throw new InvalidDataException("Missing dungeon participation status.");
                if(DungeonSettlement.Read(state) is {} result){
                    if(late){
                        try{hint.Save(id);}catch(Exception e){host.ShowInteractionNotice(e.Message);}
                    }
                    if(host.CombatOwnsInput){refreshRecovery=true;return;}
                    Complete(result);return;
                }
                if(state.Str("status")=="abandoned"&&!state.Bool("completionEligible",true)){
                    Clear(id);host.ShowInteractionNotice("Dungeon attempt ended. Previously earned credit is kept.");return;
                }
                if(state.Str("status") is not ("active" or "recovering" or "departure_warning"))return;
                bool reload=!Active||Away||op=="recovery/entrance";
                SetActive(state,state);
                if(manual)host.ShowInteractionNotice(Away?"Back on the world map. Return within 15 minutes to keep this dungeon attempt.":
                    op=="recovery/entrance"&&Inside?"Back in "+Name+".":data.Str("resultCode","Dungeon status updated").Replace('_',' '));
                if(reload&&!Away)await Content();
                reread=op=="recovery/entrance";
            }catch(ApiException ex) when(fromHint&&(int)ex.Status is 403 or 404 or 409){
                if(Current())Clear(id);
            }catch(Exception ex){if(Current()&&(manual||fromHint))host.ShowInteractionNotice(ex.Message);}
            finally{
                if(serial==readSerial){reading=writing=restoring=false;}
            }
            if(reread&&Current())await Recover();
        }
        readonly DungeonPopulation population=new();
        int contentRevision,failures;
        long nextContent,settleAt;
        internal void Victory(string spawn,int cycle){
            if(!Inside)return;
            population.Defeat(spawn,cycle);Map.SetDungeonActors(population.Actors);
        }
        internal void Returning(){
            if(!Inside)return;
            contentRevision++;nextContent=Environment.TickCount64+50;settleAt=Environment.TickCount64+1750;
            nextRecovery=0;deadline=nextContent;
        }
        internal void RefreshEnemies()=>nextContent=0;
        internal async Task<JsonNode> Engage(WorldActor target,bool assist){
            var current=Map.FindActor("creature",target.Id);
            if(!Outdoor||!Inside||Map.DungeonPaused||current?.Creature is not {} info||
                info.DungeonCycle<0||info.DungeonCycle!=target.Creature?.DungeonCycle||!info.CanFight(current,Map.Position)||
                info.CanAssist!=assist||info.ActiveEncounter!=target.Creature.ActiveEncounter)
                throw new InvalidOperationException("This dungeon encounter has changed.");
            string id=admission;
            var result=await client.PostAsync("/api/game/creatures/"+Enc(target.Id)+(assist?"/assist":"/engage"),ct:token);
            if(!Outdoor||!Inside||!Same(id,admission)||!Same(result.Str("characterId",owner).Trim(),owner)||
                !Same(result.Str("creatureSpawnId",target.Id).Trim(),target.Id)||
                !Same(result.At("activeEncounter").Str("creatureSpawnId",target.Id).Trim(),target.Id))
                throw new InvalidDataException("Dungeon encounter identity changed.");
            return result;
        }
        int loadingRevision=-1;
        bool LoadingContent=>loadingRevision==contentRevision;
        bool refreshRecovery;
        async Task Content(){
            if(!Outdoor||!Inside||LoadingContent)return;
            string id=admission;
            int revision=contentRevision;
            bool Valid()=>Outdoor&&Inside&&Same(id,admission)&&revision==contentRevision;
            loadingRevision=revision;nextContent=long.MaxValue;Map.DungeonError="";
            try{
                var path=Admissions+Enc(id)+"/";
                if(Map.DungeonDefinition==null){
                    var def=await client.GetAsync(path+"presentation-definition",token);
                    if(!Valid())return;
                    if(!Same(def.Str("dungeonAdmissionId"),id)||!Identity(def.At("dungeon"),identity)||!def.Rows("regions").Any())
                        throw new InvalidDataException("Dungeon layout identity mismatch.");
                    Map.DungeonDefinition=def;Map.InvalidateVisual();
                }
                if(Map.DungeonPaused)return;
                var progress=await client.GetAsync(path+"progression",token);
                if(!Valid())return;
                if(!Same(progress.Str("dungeonAdmissionId"),id)||!Same(progress.Str("callerCharacterId"),owner)||
                    !Same(progress.Str("partyId"),party)||!Identity(progress.At("dungeon"),identity))
                    throw new InvalidDataException("Dungeon progression identity mismatch.");
                population.Update(Map.DungeonDefinition,progress);
                Map.DungeonProgress=progress;Map.SetDungeonActors(population.Actors);
                failures=0;nextContent=Math.Min(nextContent,Environment.TickCount64+6000);
            }catch(Exception e){
                if(Valid()){
                    if(Map.DungeonProgress==null)Map.DungeonError=e.Message;
                    nextContent=Math.Min(nextContent,Environment.TickCount64+(failures++ switch{0=>12000,1=>25000,_=>45000}));
                }
            }finally{
                if(loadingRevision==revision){
                    loadingRevision=-1;
                    if(Valid())Map.InvalidateVisual();
                    else if(revision==contentRevision)nextContent=0;
                }
            }
        }
        internal IEnumerable<(string Title,string Icon,Action Run)> Menu(){
            const string icon="hud_gui_location";
            if(completion!=null)yield break;
            if(Active){
                yield return ("Refresh Dungeon Status",icon,()=>Command("recovery"));
                if(Guidance)yield return ("Recover at Entrance",icon,()=>Command("recovery/entrance"));
                if(recovery==null||recovery.Str("status")=="active")
                    yield return ("Leaving Dungeon Area",icon,()=>Command("departure-warning"));
                yield return ("Leave Dungeon",icon,()=>{
                    string expected=admission;
                    host.ShowInteractionNotice("Leaving permanently removes completion eligibility for this dungeon attempt.");
                    host.DungeonLeaveMenu(()=>{if(Same(expected,admission))Command("leave");});
                });
            }else if(candidate!=null&&Same(Party,candidate.Str("partyId")))
                yield return ("Join Active Dungeon at Entrance",icon,()=>Command("late-join"));
            else if(hint.Read()!="")yield return ("Refresh Dungeon Status",icon,()=>Command("recovery"));
        }
    }
}
