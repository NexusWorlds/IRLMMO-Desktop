using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// WorldPartyAssistantAdminController and PartyAssistantAdminPresentationPolicy.
// Windows uses the server's normal authenticated desktop session, never a mobile launch key.
internal readonly record struct AssistantAccess(bool Summon,bool Dismiss,bool Reports=false,bool Buffs=false,bool WorldBosses=false,bool Sky=false)
{
    internal bool Any=>Summon||Dismiss||Buffs||WorldBosses||Sky;
    // Verified staff may open the lobby. The server separately gates spawning and starting.
    internal static bool VerifiedStaff(JsonNode account,string session)=>
        !string.IsNullOrWhiteSpace(session)&&account.Str("currentSessionId")==session&&account.Bool("isPrivileged")&&
        account.Bool("authenticatorEnabled")&&account.Bool("currentSessionMfaSatisfied")&&
        account.At("roles") is JsonArray roles&&roles.OfType<JsonValue>().Any(role=>{
            string name=role.ToString().ToLowerInvariant();
            return name is "support" or "moderator" or "administrator" or "owner"||
                name.Length==38&&name.StartsWith("staff_")&&name.AsSpan(6).IndexOfAnyExcept("0123456789abcdef")<0;
        });
    internal static AssistantAccess From(JsonNode me,string session){
        if(session==""||session!=me.Str("currentSessionId")||!me.Bool("authenticatorEnabled")||!me.Bool("currentSessionMfaSatisfied"))return default;
        bool staff=VerifiedStaff(me,session);
        if(me.At("gameAccess") is {} flags)return new(flags.Bool("canSummonPartyAssistants"),flags.Bool("canDismissPartyAssistants"),flags.Bool("canViewRaidReports"),flags.Bool("canManageWorldBuffs"),staff,staff);
        bool legacy=me.At("roles") is JsonArray roles&&roles.Any(r=>r?.ToString().ToLowerInvariant() is "administrator" or "owner");
        return new(legacy,legacy,Buffs:legacy,WorldBosses:staff,Sky:staff);
    }
    internal List<MapAction> Actions(JsonNode? party,string character,bool busy){
        bool leader=party==null||party.Str("leaderCharacterId").Equals(character,StringComparison.OrdinalIgnoreCase);
        bool capacity=(party==null?1:party.Rows("members").Count())<party.Int("maximumMembers",5);
        bool canAdd=leader&&capacity&&!busy;
        List<MapAction> result=[];
        if(Summon)result.AddRange([new("tank","Summon Tank\n(Warrior)",canAdd),new("healer","Summon Healer\n(Priest)",canAdd),
            new("dps","Summon DPS\n(Mage)",canAdd),new("support","Summon Support\n(Bard)",canAdd)]);
        if(WorldBosses)result.Add(new("world_bosses","World Bosses",!busy));
        if(Sky)result.Add(new("day_night",WorldSky.Moving?"Changing sky":WorldSky.ToNight?"Start Night":"Start Day",!busy&&!WorldSky.Moving));
        if(Buffs)result.Add(new("world_buffs","World Buffs",!busy));
        if(Dismiss)result.Add(new("dismiss_all","Dismiss All",leader&&!busy&&party.Rows("members").Any(m=>m.Str("memberKind")=="party_assistant")));
        result.Add(new("back","Back",!busy));
        return result;
    }
}

public sealed partial class MainWindow
{
    string assistantSession="";
    AssistantAccess assistantAccess;
    bool assistantBusy;
    bool CanManageAssistants=>assistantAccess.Any&&api?.SessionId==assistantSession&&indoor==null&&map is {Spectral:false}&&!CombatOwnsInput;
    bool CanOpenGameTools=>CanManageAssistants||indoor!=null&&(assistantAccess.Buffs||assistantAccess.Sky)&&api?.SessionId==assistantSession&&
        !changingRoom&&SelfAnchor()!=null;
    // An indoor staff ring may manage world settings without enabling indoor assistant commands.
    AssistantAccess SelfAccess=>indoor==null?assistantAccess:assistantAccess with {Summon=false,Dismiss=false,WorldBosses=false};
    void SelfActions(){
        if(SelfAnchor()!=null&&PetDown&&map?.ActiveClassPet is {} down&&FieldPolicy.CompanionClass(ActiveClassKey)){
            OpenField(down,true);return;
        }
        bool support=FieldPolicy.Support(ActiveClassKey).Length>0;
        if(!CanOpenGameTools&&support){OpenField(null,false);return;}
        if(!CanOpenGameTools&&(effects.Length==0||SelfAnchor()==null)){OpenPanel("Character");return;}
        List<MapAction> actions=[new("character","Character",true)];
        if(support)actions.Add(new("support","Support",true));
        if(CanOpenGameTools)actions.Add(new("admin","Admin",true));
        actions.Add(new("close","Close",true));
        ShowRing(SelfAnchor,actions,
            id=>{if(id=="character")OpenPanel("Character");else if(id=="support")OpenField(null,false);else if(id=="admin")permissionRequest=AssistantRequest(null);},self:true);
    }
    void ShowAssistantActions(bool hint=true){
        if(!CanOpenGameTools||tradePrompt!=null)return;
        var party=partyState.At("party");
        var actions=SelfAccess.Actions(party,MyCharacterId,assistantBusy||socialBusy);
        long skyStart=WorldSky.Current?.Phase.StartedMs??0;
        bool toNight=WorldSky.ToNight;
        if(hint&&(SelfAccess.Summon||SelfAccess.Dismiss)&&party!=null&&!party.Str("leaderCharacterId").Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase))
            ShowInteractionNotice("Party leader authority is required to manage AI Players.");
        else if(hint&&party==null&&SelfAccess.Summon)ShowInteractionNotice("Summoning an AI Player starts a party.");
        else if(hint&&SelfAccess.Summon&&party.Rows("members").Count()>=party.Int("maximumMembers",5))
            ShowInteractionNotice($"Party is full ({party.Rows("members").Count()}/{party.Int("maximumMembers",5)}).");
        ShowRing(()=>CanOpenGameTools?SelfAnchor():null,actions,
            id=>{
                if(id=="back")SelfActions();
                else if(id=="day_night")permissionRequest=ChangeSky(skyStart,toNight);
                else if(id=="world_buffs")OpenWorldBuffs();
                else if(id=="world_bosses"){
                    if(CanOpenGameTools&&SelfAccess.WorldBosses&&!changingRoom&&!assistantBusy&&!socialBusy)
                        finder?.Notice(true);
                }
                else _=AssistantRequest(id);
            },self:true);
    }
    internal static async Task<JsonNode> AssistantCommand(GameApi client,string id,CancellationToken ct){
        bool dismiss=id=="dismiss_all";
        if(!dismiss&&id is not ("tank" or "healer" or "dps" or "support"))throw new ArgumentException("Invalid AI role.");
        var request=new JsonObject{["clientActionId"]=Guid.NewGuid().ToString()};
        if(!dismiss)request["roleKey"]=id;
        var data=await client.PostAsync("/admin/testing/party-assistants/"+(dismiss?"dismiss-all":"summon"),request,ct);
        GameplayActions.CheckResult(data,null);
        var snapshot=SocialApi.Snapshot(data);
        if(snapshot.At("error")!=null||snapshot is not JsonObject obj||!obj.ContainsKey("party")||
            !dismiss&&snapshot.At("party").At("members") is not JsonArray)
            throw new InvalidOperationException(snapshot.Str("error","Refresh your party before trying again."));
        return snapshot;
    }
    async Task AssistantRequest(string? role){
        if(assistantBusy||socialBusy||changingRoom){ShowInteractionNotice("Wait for the current party or travel action to finish.");return;}
        if(!CanOpenGameTools||preview&&api?.IsOfflineFixture!=true||worldLifetime==null||api==null){
            ShowInteractionNotice("Game tools are unavailable for this session.");return;
        }
        var ct=worldLifetime.Token;string characterId=MyCharacterId,session=api.SessionId;
        bool Valid()=>!ct.IsCancellationRequested&&characterId==MyCharacterId&&session==api.SessionId;
        assistantBusy=true;
        try{
            if(role==null){
                var me=await api.GetAsync("/api/auth/me",ct);
                if(!Valid())return;
                assistantAccess=AssistantAccess.From(me,session);
                if(!assistantAccess.Any||!me.Str("selectedCharacterId",characterId).Equals(characterId,StringComparison.OrdinalIgnoreCase)){
                    assistantAccess=default;
                    ShowInteractionNotice("Game tools are unavailable for this session.");return;
                }
                if(!preview&&(SelfAccess.Summon||SelfAccess.Dismiss)){
                    ShowInteractionNotice("Checking your party…");
                    await RefreshRosterAsync(worldGeneration,socialRevision,true,ct);
                }
            }else{
                if(!SelfAccess.Actions(partyState.At("party"),characterId,false).Any(a=>a.Id==role&&a.Enabled)){
                    ShowInteractionNotice("Check party leadership, free slots and AI permissions.");return;
                }
                bool dismiss=role=="dismiss_all";
                var before=partyState.At("party").Rows("members").Select(m=>m.Str("characterId")).ToHashSet(StringComparer.OrdinalIgnoreCase);
                bool Confirmed(JsonNode state){
                    var bots=state.At("party").Rows("members").Where(m=>m.Str("memberKind")=="party_assistant");
                    return dismiss?!bots.Any():bots.Any(m=>m.Str("characterId")!=""&&!before.Contains(m.Str("characterId"))&&
                        m.Str("assistantRoleKey").Equals(role,StringComparison.OrdinalIgnoreCase)&&
                        m.Str("assistantSummonerCharacterId").Equals(characterId,StringComparison.OrdinalIgnoreCase));
                }
                socialBusy=true;socialRevision++;
                ShowInteractionNotice(role=="dismiss_all"?"Dismissing AI Players.":"Summoning an AI Player.");
                var snapshot=await AssistantCommand(api,role,ct);
                if(!Valid())return;
                if(!CanApplyParty(snapshot,characterId)||!Confirmed(snapshot)){
                    // A mutation reply can include the previous roster. Reconcile once, never replay the POST.
                    ShowInteractionNotice("Checking the updated party roster…");
                    var fresh=SocialApi.Snapshot(await api.GetAsync("/api/game/party",ct));
                    if(!Valid())return;
                    if(!CanApplyParty(fresh,characterId))throw new InvalidOperationException("Unable to confirm the party change. Check Social → Party.");
                    snapshot=fresh;
                }
                partyState=snapshot;RenderPartyHud();LayoutHud();chat?.Changed();
                if(panels.ContainsKey("Social")&&socialScene=="Party roster")RenderSocial(socialScene);
                var party=snapshot.At("party");
                var label=role=="dps"?"DPS":EquipmentRequirements.Humanize(role);
                ShowInteractionNotice(!Confirmed(snapshot)?"The server has not confirmed the AI change. Check Social → Party.":
                    dismiss?"AI Players dismissed.":$"AI {label} joined · {party.Rows("members").Count()}/{party.Int("maximumMembers",5)} in party.");
                mercs?.Sync();
            }
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
        catch(Exception ex){if(Valid())ShowInteractionNotice(ex.Message);return;}
        finally{
            if(!ct.IsCancellationRequested){
                assistantBusy=false;
                if(role!=null){socialBusy=false;nextSocialRefresh=DateTime.MinValue;}
            }
        }
        if(Valid()&&(IsActive||preview))ShowAssistantActions(hint:role==null);
    }

    // Both the admin and Contract rings use the existing editor theme and hit test.
    void ShowRing(Func<Point?> anchor,IReadOnlyList<MapAction> actions,Action<string> invoke,bool self=false){
        if(tradePrompt!=null||CombatOwnsInput)return;
        map?.ClearSelection();held.Clear();
        var ring=new ContractRing(catalog,anchor,actions,id=>{CloseTradePrompt();if(id!="close")invoke(id);});
        if(self)ring.AttachEffects(effects,BuffNow);
        tradePrompt=ring;root.Children.Add(ring);Panel.SetZIndex(ring,1570);
    }
    sealed partial class ContractRing(UiCatalog catalog,Func<Point?> anchor,IReadOnlyList<MapAction> actions,Action<string> select):Canvas
    {
        readonly ActorRadialMenu radial=new(catalog);
        int pressed=-1;
        bool armed;
        internal Point Center {get;private set;}
        internal void Follow(){
            if(ActualWidth<=0||ActualHeight<=0)return;
            var point=anchor();
            if(point==null||point.Value.X<0||point.Value.Y<0||point.Value.X>ActualWidth||point.Value.Y>ActualHeight){select("close");return;}
            if(point.Value!=Center){Center=point.Value;InvalidateArrange();InvalidateVisual();}
        }
        double Radius=>radial.Radius(Center,ActualWidth,ActualHeight);
        protected override void OnRender(DrawingContext dc){
            dc.DrawRectangle(UiCatalog.Brush(null,"","#33000000"),null,new Rect(RenderSize));
            if(anchor() is not {} point)return;
            Center=point;
            radial.Draw(dc,Center,Radius,actions,pressed,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        internal int Hit(Point p)=>radial.Hit(p,Center,Radius,actions.Count);
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
            e.Handled=true;
            if(CaptureMouse())BeginPress(e.GetPosition(this));
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
            e.Handled=true;EndPress(e.GetPosition(this));
        }
        protected override void OnLostMouseCapture(MouseEventArgs e){
            armed=false;pressed=-1;InvalidateVisual();base.OnLostMouseCapture(e);
        }
        internal void BeginPress(Point point){
            pressed=Hit(point);armed=true;InvalidateVisual();
        }
        internal void EndPress(Point point){
            // The avatar opens the ring on mouse-down. Its release belongs to the avatar.
            if(!armed)return;
            int i=Hit(point);bool same=i==pressed;
            armed=false;pressed=-1;
            if(IsMouseCaptured)ReleaseMouseCapture();
            InvalidateVisual();
            if(same)Activate(i);
        }
        internal void Activate(int i){
            if(i<0||anchor()==null)select("close");else if(actions[i].Enabled)select(actions[i].Id);
        }
    }
    sealed partial class MercenarySession
    {
        void Radial(string role,string? assistant){
            Point? Locate(){
                if(!Available)return null;
                if(host.indoor is {} room)return room.StaffCenter(role);
                if(assistant!=null&&host.map?.FindActor("assistant",assistant) is {} actor)return host.map.RadialScreenCenter(actor);
                return null;
            }
            if(Locate() is not {} point||!new Rect(host.root.RenderSize).Contains(point)){Open(role);return;}
            MapAction contract=new("contract","Contract",true),close=new("close","Close",true);
            host.ShowRing(Locate,point.X<host.root.ActualWidth/2?[close,contract]:[contract,close],_=>Open(role));
        }
    }
}

