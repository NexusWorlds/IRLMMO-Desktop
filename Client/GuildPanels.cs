using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string GuildDoc="Guild.editor.json";
    private JsonNode? guildState;
    private string guildScene="",guildStatus="";
    private bool guildBusy,guildLoading;
    private long nextGuild;
    private int guildRevision;
    private static string Enc(string id)=>Uri.EscapeDataString(id);
    private static string SocialTime(JsonNode? n,string key)=>Veilkeeper.Date(n,key)?.LocalDateTime.ToString("g")??"";
    internal static string RosterPresence(JsonNode member,string local){
        var state=member.Str("connectionState").ToLowerInvariant();
        if(state=="offline"&&local.Length>0&&member.Str("characterId").Equals(local,StringComparison.OrdinalIgnoreCase))return "Online";
        return state switch{"online"=>"Online","offline"=>"Offline",_=>"Live status hidden"};
    }
    private void OpenGuild(){
        if(bank?.Busy==true)return;
        bank=null;
        if(!panels.ContainsKey("Guild"))OpenPanel("Guild");else BringFront(panels["Guild"]);
        guildStatus="";RenderGuild();nextGuild=0;
    }
    private async Task ReadGuild(){
        if(guildLoading||guildBusy||preview||worldLifetime==null)return;
        var ct=worldLifetime.Token;var revision=guildRevision;guildLoading=true;nextGuild=Environment.TickCount64+15000;
        try{
            var data=SocialApi.Snapshot(await api!.GetAsync("/api/game/guild",ct));
            if(ct.IsCancellationRequested||revision!=guildRevision)return;
            var changed=guildState==null||!JsonNode.DeepEquals(data.At("guild"),guildState.At("guild"))||!JsonNode.DeepEquals(data.At("capabilities"),guildState.At("capabilities"))||
                !JsonNode.DeepEquals(data.At("incomingInvites"),guildState.At("incomingInvites"))||!JsonNode.DeepEquals(data.At("outgoingInvites"),guildState.At("outgoingInvites"))||
                !JsonNode.DeepEquals(data.At("pendingOwnershipTransfer"),guildState.At("pendingOwnershipTransfer"));
            guildState=data;
            if(changed){
                chat?.Changed();
                if(panels.ContainsKey("Guild")&&guildScene is "Join guild" or "Guild overview" or "Guild management" or "Guild roster" or "Guild invitations" or "Guild perks")RenderGuild(guildScene);
            }
        }catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested&&guildState==null&&bank==null&&panels.ContainsKey("Guild")){guildStatus=ex.Message;RenderGuild();}}
        finally{if(!ct.IsCancellationRequested)guildLoading=false;}
    }
    static GameplayRequest GuildRequest(string path,object? body=null){
        var verb=path is "motd" or "perks/active"?HttpMethod.Put:HttpMethod.Post;
        body??=path.StartsWith("invites/")?new{}:new{clientActionId=Guid.NewGuid()};
        return new(verb,"/api/game/guild"+(path.Length==0?"":"/"+path),body);
    }
    async Task GuildMutation(string path,object? body=null,string after="Guild overview"){
        if(worldLifetime==null||guildBusy)return;
        if(preview){ShowInteractionNotice("Local preview. No guild action sent.");return;}
        var ct=worldLifetime.Token;guildBusy=true;guildRevision++;
        try{
            var req=GuildRequest(path,body);
            var data=await api!.SendAsync(req.Method,req.Path,req.Body,ct:ct);
            if(ct.IsCancellationRequested)return;
            guildState=SocialApi.Snapshot(data);remotePolicy=null;guildStatus=data.Str("message","Guild updated.");chat?.Changed();
        }catch(OperationCanceledException){return;}
        catch(Exception ex){if(ct.IsCancellationRequested)return;guildStatus=ex.Message;}
        finally{if(!ct.IsCancellationRequested){guildBusy=false;nextGuild=0;nextSocialRefresh=DateTime.MinValue;}}
        if(panels.ContainsKey("Guild"))RenderGuild(after);
        ShowInteractionNotice(guildStatus);
    }
    private SharedUi GuildUi(string scene,string title){
        var ui=PanelUi("Guild",scene);
        var g=guildState.At("guild");
        ui.Values["guild.title"]=title;ui.Values["guild.subtitle"]=g==null?"Guild invitations":$"[{g.Str("tag")}] {SafeName(g.Str("name"))}   •   {g.Int("memberCount")} / {g.Int("maximumMembers")}";
        ui.Values["guild.status"]=guildStatus;ui.Hidden.Add("bankTabs");
        if(scene is "Guild overview" or "Guild management" or "Guild roster" or "Guild perks" or "Join guild" or "Bank items" or "Bank gold" or "Bank log" or "Bank donors")ui.Hidden.Add("back");
        ui.Values["guild.back"]="Close";ui.Actions["guild.back"]=ui.Actions["guild.exit"]=()=>ClosePanel("Guild");
        if(g==null||scene is not ("Guild overview" or "Guild management" or "Guild roster" or "Guild perks"))ui.Hidden.Add("guildTabs");
        foreach(var (key,label,page) in new[]{("home","Guild","Guild overview"),("roster","Roster","Guild roster"),("perks","Perks","Guild perks"),("manage","Manage","Guild management")}){
            ui.Values["guild."+key]=key=="manage"&&guildState.At("pendingOwnershipTransfer")!=null?"Manage •":label;ui.Actions["guild."+key]=()=>RenderGuild(page);
            if(scene==page)ui.Selected.Add("guild."+key);
        }
        return ui;
    }
    void GuildConfirm(string warning,string path,object? body=null,string after="Guild overview"){
        var back=guildScene;guildScene="Confirm action";var ui=GuildUi(guildScene,"Confirm action");
        ui.Values["guild.warning"]=warning;ui.Values["guild.back"]="Cancel";ui.Actions["guild.back"]=()=>RenderGuild(back);
        EnableAction(ui,"guild.confirm","Confirm",!guildBusy,()=>_=GuildMutation(path,body,after));ShowSharedPanel("Guild",ui);
    }
    async Task GuildHistory(){
        if(worldLifetime==null)return;
        var ct=worldLifetime.Token;guildScene="Guild history";
        try{
            var data=preview?new JsonObject():await api!.GetAsync("/api/game/guild/audit?limit=50",ct);
            if(!ct.IsCancellationRequested&&guildScene=="Guild history")RenderGuild(guildScene,data);
        }catch(OperationCanceledException){}catch(Exception ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
    }
    void RenderGuild(string scene="Guild overview",JsonNode? selected=null,int slot=0){
        if(!panels.ContainsKey("Guild"))return;
        var g=guildState.At("guild");var caps=guildState.At("capabilities");
        if(g==null&&scene!="Create guild")scene="Join guild";
        if(g!=null&&scene is "Create guild" or "Join guild")scene="Guild overview";
        if(scene=="Guild member"&&selected==null)scene="Guild roster";
        if(scene=="Choose perk"&&slot==0)scene="Guild perks";
        guildScene=scene;
        var ui=GuildUi(scene,scene);
        var members=g.Rows("members").OrderBy(m=>m.Str("role") switch{"owner"=>0,"officer"=>1,_=>2}).ThenBy(m=>m.Str("displayName"),StringComparer.OrdinalIgnoreCase);var me=members.FirstOrDefault(m=>m.Str("characterId")==MyCharacterId);
        var p=g.At("progression");var perks=p.Rows("perks");var transfer=guildState.At("pendingOwnershipTransfer");
        var identity=$"[{SafeName(g.Str("tag"))}] {SafeName(g.Str("name"))}";
        var viewerRole=EquipmentRequirements.Humanize(me.Str("role",g.Str("status")));
        var (heading,subtitle)=scene switch{
            "Join guild"=>("Guild","Membership is shared across characters"),
            "Create guild"=>("Create a Guild","Choose a permanent name and tag"),
            "Guild invitations"=>("Pending invitations",identity),
            "Guild member"=>(SafeName(selected.Str("displayName")),identity),
            "Guild message"=>("Message of the day",identity),
            "Guild history"=>("Guild history",identity),
            "Choose perk"=>($"Perk slot {slot}",identity),
            _=>(identity,$"{viewerRole}   ·   {g.Int("memberCount")}/{g.Int("maximumMembers")} members")
        };
        ui.Values["guild.title"]=heading;ui.Values["guild.subtitle"]=subtitle;
        if(guildStatus=="")ui.Values["guild.status"]=guildState.Str("message");
        bool Can(string flag)=>caps.Bool("can"+flag);
        void Field(string k,string v)=>ui.Values["guild."+k]=v;
        void ButtonFor(string key,string label,Action run,bool show=true){
            if(!show){ui.Hidden.Add("guild."+key);return;}
            EnableAction(ui,"guild."+key,label,!guildBusy,run);
        }
        void Back(string page)=>ButtonFor("back",page switch{"Join guild"=>"Back to invitations","Guild management"=>"Back to management","Guild perks"=>"Back to perks","Guild roster"=>"Back to roster",_=>"Cancel"},()=>RenderGuild(page));
        string Perk(JsonNode? perk)=>perk==null?"Empty":$"{perk.Str("name")}   {perk.Num("valuePercent"):0.##}%";
        List<JsonNode> rows=[];
        void Repeat(string template,string label,Action? action=null){
            string suffix=".runtime."+rows.Count;rows.Add(RepeatNode(GuildDoc,template,suffix,ui,action));ui.Values[template+suffix]=label;
        }
        void Member(JsonNode m,string kind,string suffix){
            var prefix=kind=="profile"?"profile":"member";
            ui.Values[prefix+"Name0"+suffix]=(kind=="profile"?"":SafeName(m.Str("displayName"))+"   ·   ")+EquipmentRequirements.Humanize(m.Str("role"));
            ui.Values[prefix+"Info0"+suffix]=ClassLevel(m)+"   ·   "+RosterPresence(m,MyCharacterId);
            if(kind=="profile")ui.Hidden.Add("profileArrow0");
            ui.Images[prefix+"Art0"+suffix]=ClassArt(GuildDoc,m);
        }
        switch(scene){
            case "Join guild":case "Guild invitations":{
                bool sent=scene=="Guild invitations";string k=sent?"sent":"request";
                var invites=guildState.Rows(sent?"outgoingInvites":"incomingInvites");
                if(!sent){rows.Add(catalog.Node(GuildDoc,"incoming")!);Field("incoming","Incoming invitations");}else Back("Guild management");
                foreach(var inv in invites){
                    string suffix=".runtime."+rows.Count;
                    var id="invites/"+Enc(inv.Str("inviteId"))+"/";
                    rows.Add(RepeatNode(GuildDoc,k+"Card0",suffix,ui));
                    ui.Values[k+"Name0"+suffix]=sent?"Pending guild invitation":"["+inv.Str("guildTag")+"] "+SafeName(inv.Str("guildName"));
                    ui.Values[k+"Note0"+suffix]=inv.Str("inviterDisplayName")+"   •   "+SocialTime(inv,"expiresAt");
                    foreach(var verb in new[]{"Accept","Decline","Cancel"}){
                        var key=k+verb+"0"+suffix;if(sent!=(verb=="Cancel")){ui.Hidden.Add(key);continue;}
                        EnableAction(ui,key,verb,!guildBusy,()=>_=GuildMutation(id+verb.ToLowerInvariant(),after:sent?scene:"Guild overview"));
                    }
                }
                if(!sent){
                    Field("joinNote",guildState==null?"Loading guild…":invites.Any()?"Choose an invitation above.":"No pending invitations.");
                    rows.Add(catalog.Node(GuildDoc,"joinNoteBody")!);rows.Add(catalog.Node(GuildDoc,"create")!);
                    ButtonFor("create","Create a Guild",()=>RenderGuild("Create guild"),Can("Create"));
                }else{rows.Add(catalog.Node(GuildDoc,"privateNoteBody")!);Field("privateNote","Invitations expire automatically.");}
                ui.Collections[sent?"guildInvites":"joinPage"]=()=>rows;break;
            }
            case "Create guild":{
                Back("Join guild");var name=new TextBox();var tag=new TextBox{MaxLength=5,CharacterCasing=CharacterCasing.Upper};
                ui.Controls["guild.guildName"]=name;ui.Controls["guild.guildTag"]=tag;Field("guildName","Guild name");Field("guildTag","Tag");Field("createHelp","Choose a name and a 2–5 character tag using letters or numbers.");
                ButtonFor("createNow","Create Guild",()=>{
                    var n=name.Text.Trim();var t=tag.Text.Trim().ToUpperInvariant();
                    if(n==""||!Regex.IsMatch(t,"^[A-Z0-9]{2,5}$")){ShowInteractionNotice("Enter a name and a valid tag.");return;}
                    GuildConfirm($"Create [{t}] {n}? The name and tag cannot be edited.","",new{name=n,tag=t,clientActionId=Guid.NewGuid()});
                },Can("Create"));break;
            }
            case "Guild overview":{
                var xp=p.Num("currentLevelExperience");var max=p.Num("experienceRequiredForNextLevel");
                Field("level",p==null?"Guild":$"Level {p.Int("level",1)} / {p.Int("maximumLevel",50)}");Field("xp",p==null?"Progression unavailable":p.Bool("atMaximumLevel")?"Maximum level":$"{xp:N0} / {max:N0} XP");
                ui.Factories["guild.track"]=(w,h)=>MeterContent(w,h,max>0?Math.Clamp(xp/max,0,1):p.Bool("atMaximumLevel")?1:0,"#84D6A1");
                Field("lifetime",$"{p.Num("lifetimeExperience"):N0} lifetime XP");
                if(g.Str("status")!="pending_disband")ui.Hidden.Add("warningHomeBody");else Field("warningHome","Disband scheduled for "+SocialTime(g,"pendingDisbandAt"));
                Field("motdHeader","MESSAGE OF THE DAY");Field("motd",string.IsNullOrWhiteSpace(g.Str("motd"))?"No message of the day.":SafeName(g.Str("motd")));
                ButtonFor("editMotd","Edit message",()=>RenderGuild("Guild message"),Can("EditMotd"));
                Field("activeHeader","ACTIVE PERKS");
                for(int i=0;i<2;i++){
                    if(i>=p.Int("activePerkSlots")){ui.Hidden.Add("active"+i);continue;}
                    int number=i+1;
                    var perk=perks.FirstOrDefault(x=>x.Int("activeSlot")==number);
                    ButtonFor("active."+i,$"Slot {number}   ·   "+(perk==null?"No active perk":Perk(perk)),()=>{
                        bool ready=Can("ManagePerks")&&!(Veilkeeper.Date(p,"perkConfigurationCooldownEndsAt")>DateTimeOffset.UtcNow);
                        RenderGuild(ready?"Choose perk":"Guild perks",null,number);
                    });
                }
                Field("contribution",$"Eligible base XP adds {p.Num("contributionPercent"):0.##}% to Guild progress without reducing your XP."+
                    (p.Int("activePerkSlots")==1?" A second perk unlocks at level 20.":""));
                if(!CanEnterHall(guildState,MyCharacterId))ui.Hidden.Add("guild.hallTip");
                else Field("hallTip","Enter the Guild Hall from Social on the outdoor map.");
                break;
            }
            case "Guild roster":{
                foreach(var member in members){
                    var suffix=".runtime."+rows.Count;
                    rows.Add(RepeatNode(GuildDoc,"memberRow0",suffix,ui,()=>RenderGuild("Guild member",member)));Member(member,"member",suffix);
                }
                ui.Collections["guildRoster"]=()=>rows;break;
            }
            case "Guild member":{
                Back("Guild roster");var m=selected!;Member(m,"profile","");
                Field("joined","Joined "+SocialTime(m,"joinedAt"));ButtonFor("visit","Visit Home",()=>{ClosePanel("Guild");_=OpenHousing(friend:m.Str("characterId"));},!InRoom&&tether==null&&m.Str("characterId")!=""&&m.Str("characterId")!=MyCharacterId);
                var name=SafeName(m.Str("displayName"));bool other=me!=null&&m.Str("membershipId")!=me.Str("membershipId")&&m.Str("role")!="owner";
                var path="members/"+Enc(m.Str("membershipId"));bool officer=m.Str("role")=="officer";
                ButtonFor("tell","Send Tell",()=>StartTell(TellAddress.From(m)),m.Str("connectionState")=="online"&&m.Str("characterId")!=""&&m.Str("characterId")!=MyCharacterId);
                string role=officer?"member":"officer";
                ButtonFor("role",officer?"Demote to Member":"Promote to Officer",()=>GuildConfirm($"Change {name} to {role}?",path+"/role",new{role,clientActionId=Guid.NewGuid()},"Guild roster"),other&&Can("ChangeRoles"));
                ButtonFor("offer","Offer ownership",()=>GuildConfirm("Offer guild ownership to "+name+"?","ownership-transfers",new{targetMembershipId=m.Str("membershipId"),clientActionId=Guid.NewGuid()},"Guild management"),other&&Can("InitiateOwnershipTransfer"));
                ButtonFor("remove","Remove from Guild",()=>GuildConfirm("Remove "+name+" from this guild?",path+"/remove",after:"Guild roster"),other&&Can(officer?"RemoveOfficers":"RemoveMembers"));break;
            }
            case "Guild message":{
                Back("Guild overview");var box=new TextBox{Text=g.Str("motd"),MaxLength=240,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true};
                Field("motdHelp","Visible to all members. Up to 240 characters.");Field("detailsInput","Message of the day");ui.Controls["guild.detailsInput"]=box;
                ButtonFor("saveMotd","Save message",()=>_=GuildMutation("motd",new{motd=box.Text.Trim(),clientActionId=Guid.NewGuid()}),Can("EditMotd"));break;
            }
            case "Guild perks":{
                bool cooling=Veilkeeper.Date(p,"perkConfigurationCooldownEndsAt")>DateTimeOffset.UtcNow;
                Field("cooldown",cooling?"Changes available "+SocialTime(p,"perkConfigurationCooldownEndsAt"):"Guild perks");Field("slotsTitle","Active perks");
                rows.Add(catalog.Node(GuildDoc,"cooldownBody")!);rows.Add(catalog.Node(GuildDoc,"slotsTitle")!);
                for(int n=1;n<=Math.Clamp(p.Int("activePerkSlots",1),1,2);n++){
                    int number=n;Repeat("slot0",number+"  "+Perk(perks.FirstOrDefault(x=>x.Int("activeSlot")==number)),Can("ManagePerks")&&!cooling?()=>RenderGuild("Choose perk",null,number):null);
                }
                Field("catalogue","PERK CATALOGUE");rows.Add(catalog.Node(GuildDoc,"catalogue")!);
                foreach(var perk in perks)Repeat("perk0Body",Perk(perk)+(perk.Bool("isUnlocked")?"":"   •   Level "+perk.Int("unlockLevel"))+"\n"+perk.Str("description"));
                Field("unlocks","PERMANENT UNLOCKS");rows.Add(catalog.Node(GuildDoc,"unlocks")!);
                foreach(var feature in p.Rows("features"))Repeat("feature0Body",feature.Str("name")+"   •   "+(feature.Bool("isUnlocked")?"Unlocked":"Level "+feature.Int("unlockLevel"))+"\n"+feature.Str("description"));
                ui.Collections["perkList"]=()=>rows;break;
            }
            case "Choose perk":{
                Back("Guild perks");var current=perks.FirstOrDefault(x=>x.Int("activeSlot")==slot);
                foreach(var item in perks.Where(x=>x.Bool("isUnlocked")&&(x.At("isEnabled")==null||x.Bool("isEnabled"))&&(x.Int("activeSlot")==0||x.Int("activeSlot")==slot)).OrderBy(x=>x.Int("unlockLevel")).ThenBy(x=>x.Str("name")).Cast<JsonNode?>().Prepend(null)){
                    string title=item==null?"Clear slot":Perk(item);
                    var change=new{slotNumber=slot,perkKey=item?.Str("key"),expectedPerkConfigurationRevision=long.TryParse(p.Str("perkConfigurationRevision"),out var rev)?rev:1,clientActionId=Guid.NewGuid()};
                    Repeat("option0",title+(item==current?"   ✓":""),item==current?null:()=>GuildConfirm($"Slot {slot}   •   {title}?","perks/active",change,"Guild perks"));
                }
                ui.Collections["choosePerk"]=()=>rows;break;
            }
            case "Guild management":{
                ButtonFor("invite","Invite a player",()=>RenderFindPlayer(true),Can("Invite"));
                ButtonFor("pending","Pending invitations",()=>RenderGuild("Guild invitations"),guildState.Rows("outgoingInvites").Any());
                ButtonFor("audit","Guild history",()=>_=GuildHistory(),Can("ViewAudit"));
                if(transfer==null)ui.Hidden.Add("transferNoteBody");else Field("transferNote","Ownership offered to "+transfer.Str("targetDisplayName")+" until "+SocialTime(transfer,"expiresAt"));
                var path="ownership-transfers/"+Enc(transfer.Str("transferId"))+"/";
                ButtonFor("acceptOwner","Accept ownership",()=>GuildConfirm("Accept ownership of this guild?",path+"accept"),transfer!=null&&Can("AcceptOwnershipTransfer"));
                ButtonFor("declineOwner","Decline",()=>_=GuildMutation(path+"decline"),transfer!=null&&Can("AcceptOwnershipTransfer"));
                ButtonFor("cancelTransfer","Cancel transfer",()=>GuildConfirm("Cancel the ownership transfer?",path+"cancel"),transfer!=null&&Can("CancelOwnershipTransfer"));
                Field("notice",g.Str("status")=="pending_disband"?"Disband scheduled for "+SocialTime(g,"pendingDisbandAt"):me.Str("role")=="owner"?"Transfer ownership before leaving the guild.":"Guild membership");
                ButtonFor("cancelDisband","Cancel pending disband",()=>GuildConfirm("Cancel the pending disband?","disband/cancel"),Can("CancelDisband"));
                var warning=g.Int("memberCount")==1?"Disband Guild now":"Begin 24-hour disband";
                ButtonFor("disband",warning,()=>GuildConfirm(warning+" for "+g.Str("name")+"?","disband"),Can("InitiateDisband"));
                ButtonFor("leave","Leave Guild",()=>GuildConfirm("Leave "+g.Str("name")+"?","leave"),Can("Leave")&&me.Str("role")!="owner");break;
            }
            case "Guild history":
                Back("Guild management");Field("auditNote","Recent guild activity");rows.Add(catalog.Node(GuildDoc,"auditNoteBody")!);
                foreach(var e in selected.Rows("events"))Repeat("event0Body",SocialTime(e,"createdAt")+"   "+EquipmentRequirements.Humanize(e.Str("eventType"))+"\n"+SafeName(e.Str("actorDisplayName")+"  "+e.Str("targetDisplayName")));
                ui.Collections["history"]=()=>rows;break;
        }
        ShowSharedPanel("Guild",ui);
    }
}
