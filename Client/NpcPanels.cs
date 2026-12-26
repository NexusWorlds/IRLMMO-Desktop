using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private WorldActor? npcTarget;
    private bool npcBusy;
    private string? npcObjective;
    private void HandleActorAction(WorldActor actor,string action)
    {
        if(npcBusy||gameplayBusy||worldLifetime==null||map==null)return;
        if(actor.Kind=="resource"){gathering?.Action(actor.Id,action);return;}
        var current=map.FindActor(actor.Kind,actor.Id);
        if(current==null||!(current.Kind=="player"?RemoteActions(current):ActorRadialMenu.Actions(current,map.Position)).Any(a=>a.Id==action&&a.Enabled))return;
        if(villageBusy||villageWalk?.Paused==true)return;
        if(action is not ("engage" or "assist")&&!preview&&villageWalk==null&&(world?.Connected!=true||!presenceHealthy||world.MovementBlock!=null)){ShowInteractionNotice(world?.MovementBlock??"Waiting for server position synchronization. Try again shortly.");return;}
        if(current.Kind=="training"){if(action=="engage"&&CanTrain(current))TrainingModes(current);return;}
        if(current.Keeper!=null){if(map.Spectral)_=KeeperActionAsync(current,action);return;}
        if(map.Spectral&&current.Kind is "npc" or "creature"||map.Protected&&current.Kind=="creature")return;
        if(current.Kind=="player"&&action!="inspect"){HandlePlayerAction(current,action);return;}
        if(action is "engage" or "assist"){_=BeginCreatureCombatAsync(current,action=="assist");return;}
        ClosePanel("NPC");OpenPanel("NPC");npcTarget=current;npcObjective=null;held.Clear();
        if(action=="talk"&&current.VillageNpc?.DirectService==true){if(current.VillageNpc.DefinitionId=="village_auctioneer")GreetAuctioneer(current);else _=OpenNpcServiceAsync(false);}
        else if(action=="talk")_=RequestNpcAsync(null,null,true,null);
        else if(action=="inspect")_=InspectActorAsync();
    }
    private string Dialogue(string text)=>ActorInteractionApi.DialogueText(text,character.Str("name"),sheet.At("currentClass").Str("className",character.Str("currentClassName")),sheet.At("currentClass").Int("level",character.Int("level",1)));
    private SharedUi NpcUi(string name,string role,string scene)
    {
        var ui=PanelUi("NPC",scene);ui.Values["npc.name"]=name;ui.Values["npc.role"]=role;
        ui.Actions["npc.exit"]=()=>ClosePanel("NPC");return ui;
    }
    private void NpcStatus(string message,bool retry=false,bool inspect=false,Action? repeatOrder=null,Action? browse=null)
    {
        if(npcTarget==null||!panels.ContainsKey("NPC"))return;
        var ui=NpcUi(npcTarget.Name,npcTarget.Npc?.Role??"Adventurer","NPC status");
        ui.Values["npc.message"]=message;ui.Heights["noticeBody"]=Math.Max(88,36+message.Length/38*17);
        ui.Values["npc.back"]="Close";ui.Actions["npc.back"]=()=>ClosePanel("NPC");
        if(browse!=null){ui.Values["npc.back"]="Back to shop";ui.Actions["npc.back"]=browse;}
        if(repeatOrder!=null){ui.Values["npc.retry"]="Retry same transaction";ui.Actions["npc.retry"]=repeatOrder;}
        else if(retry){ui.Values["npc.retry"]=inspect?"Try Again":"Back to NPC";ui.Actions["npc.retry"]=()=>{if(inspect)_=InspectActorAsync();else _=RequestNpcAsync(null,null,true,null);};}
        else ui.Hidden.Add("retry");
        ShowSharedPanel("NPC",ui);
    }
    private async Task<bool> NpcReachAsync(WorldActor actor,CancellationToken ct)
    {
        if(actor.Npc==null)return actor.Kind=="player";
        for(int i=0;i<25;i++){
            if(map==null||map.FindActor(actor.Kind,actor.Id) is not {} current||current.Npc is not {} info||!info.InReach(current,map.Position))return false;
            if(preview)return true;
            if(villageWalk is {} village){
                if(current.VillageNpc==null||village.Paused)return false;
                if(info.InReach(current,village.ServerPosition))return true;
                await Task.Delay(100,ct);continue;
            }
            if(world?.Connected!=true||!presenceHealthy||world.MovementBlock!=null)return false;
            if(info.InReach(current,lastSent))return true;
            await Task.Delay(100,ct);
        }
        return false;
    }
    private async Task RequestNpcAsync(string? dialogue,string? choice,bool landing,string? objective)
    {
        if(npcBusy||gameplayBusy||npcTarget is not {Kind:"npc"} actor||!panels.TryGetValue("NPC",out var frame)||worldLifetime==null)return;
        if(run!=null){run.Converse(actor.Id,choice,landing,objective);return;}
        npcBusy=true;var gen=worldGeneration;var ct=worldLifetime.Token;
        bool Current()=>gen==worldGeneration&&panels.TryGetValue("NPC",out var current)&&ReferenceEquals(current,frame);
        NpcStatus(landing?"Approaching "+actor.Name+"…":"Continuing conversation…");
        try{
            if(!await NpcReachAsync(actor,ct))throw new InvalidOperationException("Move closer to the NPC and try again.");
            if(!Current())return;
            JsonNode result=preview?PreviewNpc(actor,landing,choice,objective):await new ActorInteractionApi(api!).TalkAsync(actor.Id,dialogue,choice,landing,objective,ct);
            if(!preview&&gen==worldGeneration&&(choice!=null||result.At("objective")!=null||result.At("reward")!=null)){
                lastQuestRefresh=DateTime.MinValue;_=RefreshQuestsAsync(true);lastActors=lastVillageRoster=DateTime.MinValue;
            }
            if(!Current())return;
            npcObjective=landing?null:objective??result.At("objective").Str("objectiveDefinitionKey",npcObjective??"");
            RenderNpcTalk(result);
        }catch(OperationCanceledException){}catch(Exception ex){if(Current())NpcStatus(ex.Message,true);}
        finally{if(gen==worldGeneration)npcBusy=false;}
    }
    private void RenderNpcTalk(JsonNode r,Action? browse=null,string serviceLabel="Browse goods")
    {
        if(npcTarget==null)return;bool landing=r.Bool("isLanding");
        var ui=NpcUi(r.Str("displayName",npcTarget.Name),r.Str("role",npcTarget.Npc?.Role??"NPC"),"NPC dialogue");
        var rows=new List<JsonNode>();var doc=PanelDocument("NPC");
        void Add(string id,string? value=null,Action? click=null)
        {
            var node=catalog.Node(doc,id)!;rows.Add(node);
            if(value!=null){ui.Values[id]=value;if(node.Str("kind")=="Text"&&value.Length>100)ui.Heights[id]=Math.Max(node.Num("h"),24+value.Length/38.0*17);}
            if(click!=null)ui.Actions[id]=click;
        }
        void Repeat(string template,string id,string value,Action? action)
        {
            var node=(JsonObject)catalog.Node(doc,template)!.DeepClone();
            if(run!=null&&action!=null){
                var scope=new SharedUi(catalog,doc,"Phone",ui.Scene);
                scope.Actions[template]=action;scope.Values[template]=value;
                ui.RowScopes[node]=scope;rows.Add(node);return;
            }
            node["id"]=id;node["binding"]=id;rows.Add(node);ui.Values[id]=value;
            if(action!=null)ui.Actions[id]=action;
            else{
                var b=new Button{Content=value,IsEnabled=false};
                ui.Controls[id]=b;
            }
        }
        var speech=Dialogue(r.Str("speakerText"));
        if(landing){
            Add("greeting");ui.Values["npc.greeting"]=speech;
            ui.Factories["npc.portrait"]=(w,h)=>new AnimatedAvatar(r.At("effectiveAppearance")??npcTarget.Appearance??new JsonObject(),"sheet");
            if(speech.Length>220){double height=Math.Max(158,24+speech.Length/30.0*17);ui.Heights["greeting"]=height;ui.Heights["greetingBody"]=height-18;}
            if(browse!=null){
                Add("serviceTitle","SERVICES");Add("visitShop",serviceLabel,browse);
                ui.Collections["dialogue"]=()=>rows;ShowSharedPanel("NPC",ui);return;
            }
            void Quests(string key,string title,string heading,string template,bool active)
            {
                var entries=r.Rows(key).Where(q=>q.Str("objectiveKey").Length>0).ToArray();if(entries.Length==0)return;
                Add(heading,title);
                for(int i=0;i<entries.Length;i++){
                    var q=entries[i];string objective=q.Str("objectiveKey");
                    string label=q.Bool("ready")?"?    "+q.Str("title")+"   •   Ready":active?q.Str("title")+"   •   "+q.Int("progressCurrent")+" / "+q.Int("progressRequired",1):"!    "+q.Str("title");
                    Repeat(template,template+"."+i,label,()=>_=RequestNpcAsync(null,null,false,objective));
                }
            }
            Quests("availableQuests","AVAILABLE QUESTS","questsTitle","quest0",false);
            Quests("activeQuests","ACTIVE QUESTS","activeTitle","active0",true);
            if(r.Bool("canTrade")||r.Bool("canTrainRecipes")||r.Rows("choices").Any())Add("serviceTitle","SERVICES");
            if(r.Bool("canTrade"))Repeat("visitShop","npc.shop.runtime","Visit shop",()=>_=OpenNpcServiceAsync(false));
            if(r.Bool("canTrainRecipes"))Repeat("trainRecipes","npc.trainer.runtime","Train recipes",()=>_=OpenNpcServiceAsync(true));
        }else{
            Add("speechBody",speech);
            if(!r.Bool("isReplay")&&r.At("reward").At("classUnlock") is {} unlock&&!unlock.Bool("alreadyUnlocked")&&
                unlock.Str("classId")!=""&&r.Rows("availableQuests").FirstOrDefault(q=>q.Str("status")=="available"&&
                    q.Str("objectiveKey")=="training_"+unlock.Str("classId")) is {} lesson){
                Add("quest0",lesson.Str("title"),()=>_=RequestNpcAsync(null,null,false,lesson.Str("objectiveKey")));
            }
            if(r.At("objective") is {} o){
                Add("objective",o.Str("title")+(o.Bool("isTracked")?"   •   Tracked":""));Add("progressBody",QuestSnapshot.Progress(o)+"   •   "+o.Str("status"));
                Add("progressTrack");
                ui.Factories["progressTrack"]=(w,h)=>{
                    var fill=catalog.Node(doc,"progressFill")!;
                    var bar=new Canvas{Width=w,Height=h};
                    double ratio=Math.Clamp(o.Num("progressCurrent")/Math.Max(1,o.Num("progressRequired",1)),0,1);
                    if(ratio>0)SharedUi.Put(bar,ui.Build(fill,w*ratio,h),new Rect(0,0,w*ratio,h));return bar;
                };
            }
            if(r.At("reward") is {} reward){
                Add("rewardLabel",r.Bool("isReplay")?"REWARD   •   REPLAY":"REWARD");
                var rewards=new List<string>();if(reward.Num("classExperienceAwarded")>0)rewards.Add(reward.Num("classExperienceAwarded").ToString("N0")+" class XP");
                if(reward.Num("goldAwarded")>0)rewards.Add(reward.Num("goldAwarded").ToString("N0")+" gold");
                rewards.AddRange(reward.Rows("grantedItems").Select(i=>i.Str("displayName")+" x "+i.Int("quantity")));
                if(reward.At("classUnlock") is {} unlocked)rewards.Add(unlocked.Str("className")+(unlocked.Bool("alreadyUnlocked")?" already unlocked":" unlocked"));
                rewards.AddRange(reward.Rows("starterClassEquipment").Select(i=>i.Str("displayName")));
                if(reward.Str("starterEquipmentOverflowMailId").Length>0)rewards.Add("Overflow sent by System Mail");
                Add("rewardBody",rewards.Count>0?string.Join("\n",rewards):r.Str("message","Reward processed by server."));
            }
            if(r.Str("clientAction").Length>0){ui.Values["speechBody"]=speech+"\n\nThis desktop build does not yet support the requested follow-up action.";ui.Heights["speechBody"]=Math.Max(110,24+ui.Values["speechBody"].Length/38.0*17);}
        }
        int choiceIndex=0;
        foreach(var item in r.Rows("choices").Where(x=>x.Str("id").Length>0)){
            string choice=item.Str("id"),d=r.Str("dialogueId");
            Repeat("choice0","npc.choice.runtime."+choiceIndex++,Dialogue(item.Str("label","Continue")),npcTarget.Id=="merrick_copperkeg"&&choice=="explore_dungeons"?()=>RenderNpcTalk(new JsonObject{["speakerText"]="See the Wanted Board on the wall to the left of the bar? Pick your role and a dungeon you've unlocked. If you fancy a surprise, choose Random Dungeon. The board will find your group and send you in together."}):choice=="bramble_village_story"?(!preview&&npcTarget.VillageNpc?.IsBramble==true?()=>_=RequestVillageDialogueAsync(null,null):null):()=>_=RequestNpcAsync(d,choice,false,landing?null:npcObjective));
        }
        if(!landing)Add("dialogueReturn","Back to NPC",npcTarget.Id=="merrick_copperkeg"&&indoor is {} tavern?()=>TalkStaff(tavern,"merrick"):()=>_=RequestNpcAsync(null,null,true,null));
        ui.Collections["dialogue"]=()=>rows;
        ShowSharedPanel("NPC",ui);
    }
    private async Task RequestVillageDialogueAsync(JsonNode? previous,string? choice)
    {
        if(npcBusy||gameplayBusy||npcTarget is not {VillageNpc:{} identity} actor||worldLifetime==null||!panels.TryGetValue("NPC",out var frame))return;
        npcBusy=true;var gen=worldGeneration;var ct=worldLifetime.Token;
        bool Current()=>gen==worldGeneration&&panels.TryGetValue("NPC",out var current)&&ReferenceEquals(current,frame);
        NpcStatus("Approaching "+actor.Name+".");
        try{
            if(!await NpcReachAsync(actor,ct))throw new InvalidOperationException("Move closer to "+actor.Name+" and try again.");
            if(!Current())return;
            JsonNode? quest=null,r=null;
            if(identity.IsBramble&&choice==null){
                try{quest=await api!.GetAsync(HomeSeedApi,ct);}catch(ApiException){}
                if(!Current())return;
            }
            try{r=await new ActorInteractionApi(api!).VillageDialogueAsync(identity,previous,choice,ct);}
            catch(ApiException) when(quest.Bool("canClaimReward")){}
            if(choice!=null&&gen==worldGeneration){lastActors=lastVillageRoster=DateTime.MinValue;lastQuestRefresh=DateTime.MinValue;_=RefreshQuestsAsync(true);}
            if(Current())RenderVillageStory(actor,r,quest);
        }catch(OperationCanceledException){}catch(Exception ex){if(Current())NpcStatus(ex.Message,true);}
        finally{if(gen==worldGeneration)npcBusy=false;}
    }
    private async Task InspectActorAsync()
    {
        if(npcBusy||gameplayBusy||npcTarget is not {} actor||!panels.TryGetValue("NPC",out var frame)||worldLifetime==null)return;
        npcBusy=true;var gen=worldGeneration;var ct=worldLifetime.Token;
        bool Current()=>gen==worldGeneration&&panels.TryGetValue("NPC",out var current)&&ReferenceEquals(current,frame);
        NpcStatus("Loading inspection…");
        try{
            if(!await NpcReachAsync(actor,ct))throw new InvalidOperationException("Move closer to the selected actor.");
            if(!Current())return;
            var result=preview?PreviewInspection(actor):await new ActorInteractionApi(api!).InspectAsync(actor,ct);
            if(Current())RenderInspection(actor,result);
        }catch(OperationCanceledException){}catch(Exception ex){
            if(Current())NpcStatus(actor.Kind=="player" && ex is ApiException failure && (int)failure.Status is >=500 and <=599
                ? $"The server couldn't load this player's inspection (HTTP {(int)failure.Status}). Select the player on the map for party invitations."
                : ex.Message,true,true);
        }
        finally{if(gen==worldGeneration)npcBusy=false;}
    }
    // Android's inspection Activities are native, not editor documents.
    // Reuse their original panel colors, visual hierarchy and public fields.
    private void RenderInspection(WorldActor actor,JsonNode r)
    {
        if(!panelHosts.TryGetValue("NPC",out var host)||!panels.TryGetValue("NPC",out var window))return;
        bool npc=actor.Kind=="npc";var box=PanelBox("NPC");
        Brush B(string hex)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        var bg=B(npc?"#0D1214":"#0B1216");var panel=B(npc?"#1B211F":"#182227");var line=B(npc?"#636E53":"#485B56");
        var light=B(npc?"#EFECDC":"#EBF2EE");var accent=B(npc?"#C5DF8B":"#AEDCB2");var dim=B(npc?"#B5BAA5":"#A6B5AD");
        var body=new StackPanel{Background=bg,Margin=new Thickness(14,12,14,24)};
        TextBlock Txt(string value,double size,Brush brush,bool bold=false)=>new(){Text=value,FontSize=size,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,Foreground=brush,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,4),TextAlignment=TextAlignment.Center};
        StackPanel Section(){var inner=new StackPanel();body.Children.Add(new Border{Background=panel,BorderBrush=line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(12),Margin=new Thickness(0,0,0,10),Child=inner});return inner;}
        var header=new DockPanel{Margin=new Thickness(0,0,0,12)};
        var close=Button("< World",()=>ClosePanel("NPC"));DockPanel.SetDock(close,Dock.Left);header.Children.Add(close);
        var refresh=Button("Refresh",()=>_=InspectActorAsync());DockPanel.SetDock(refresh,Dock.Right);header.Children.Add(refresh);
        var title=Txt("Inspection",17,light,true);header.Children.Add(title);body.Children.Add(header);AttachDrag("NPC",window,title);
        var identity=Section();identity.Children.Add(Txt(r.Str("displayName",actor.Name),npc?24:27,light,true));
        identity.Children.Add(Txt(npc?r.Str("role"):$"Level {r.Int("level",actor.Level)} {r.Str("currentClassName")}   •   {r.Str("role")}",15,accent));
        if(npc)identity.Children.Add(Txt(r.Str("description"),14,dim));
        var appearance=Section();appearance.Children.Add(Txt("Appearance",15,accent,true));
        var stage=new Grid{Height=248,ClipToBounds=true,Background=UiCatalog.Brush(null,"fill","#070C12")};
        if(catalog.Art("character_backdrop_dungeon_placeholder") is {} backdrop)stage.Children.Add(new Image{Source=backdrop,Stretch=Stretch.UniformToFill});
        stage.Children.Add(new AnimatedAvatar(r.At("effectiveAppearance")??actor.Appearance??new JsonObject(),"sheet"));appearance.Children.Add(stage);
        var info=Section();
        if(npc){
            info.Children.Add(Txt("Available Interactions",15,accent,true));
            info.Children.Add(Txt((r.Bool("canTalk")?"Talk available":"Talk unavailable")+"   •   "+(r.Bool("canInspect")?"Inspection available":"Inspection unavailable")+$"   •   talk within {r.Num("interactionRadiusMeters"):0} m",13,light));
        }else{
            info.Children.Add(Txt("Visible Equipped Gear",15,accent,true));
            foreach(var item in r.Rows("equipment").OrderBy(e=>e.Int("displayOrder"))){
                var row=new DockPanel{Margin=new Thickness(0,3,0,3)};
                var icon=new Image{Source=catalog.Art(item.Str("iconKey")),Width=42,Height=42,Margin=new Thickness(4)};
                DockPanel.SetDock(icon,Dock.Left);row.Children.Add(icon);
                var labels=new StackPanel();labels.Children.Add(Txt(item.Str("name"),15,light,true));labels.Children.Add(Txt(item.Str("slotName")+"   •   "+item.Str("rarity"),12,dim));row.Children.Add(labels);
                info.Children.Add(new Border{Child=row,Background=UiCatalog.Brush(null,"fill","#121C21"),BorderBrush=line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Margin=new Thickness(0,0,0,6)});
            }
            if(!r.Rows("equipment").Any())info.Children.Add(Txt("No publicly visible equipment is currently equipped.",13,dim));
        }
        host.Children.Clear();host.Children.Add(new Border{Width=box.Width,Height=box.Height,Background=bg,CornerRadius=new CornerRadius(12),Child=new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}});
    }
    private static JsonNode PreviewInspection(WorldActor actor)=>new JsonObject{
        ["npcSpawnId"]=actor.Id,["characterId"]=actor.Id,["displayName"]=actor.Name,["role"]=actor.Npc?.Role??"Adventurer",["description"]=actor.Npc?.Description??"",
        ["canTalk"]=true,["canInspect"]=true,["interactionRadiusMeters"]=actor.Npc?.Reach??12,["effectiveAppearance"]=actor.Appearance?.DeepClone(),["level"]=actor.Level,["currentClassName"]="Warrior",["equipment"]=new JsonArray()
    };
    internal static JsonNode PreviewNpc(WorldActor actor,bool landing,string? choice,string? objective)
    {
        var result=new JsonObject{["npcSpawnId"]=actor.Id,["displayName"]=actor.Name,["role"]=actor.Npc?.Role??"NPC",["isLanding"]=landing,["dialogueId"]="preview-dialogue",["effectiveAppearance"]=actor.Appearance?.DeepClone()};
        result["speakerText"]=landing?"Welcome, [name]. If you're ready to begin, I can tell you about your training.":choice!=null?"Keep practicing your skills. Return when you're ready.":"Practice your movement and learn about the world around you.";
        result["choices"]=landing?JsonNode.Parse("""[{"id":"preview-intro","label":"Tell me about my training."}]"""):new JsonArray();
        if(landing){result["canTrade"]=true;result["canTrainRecipes"]=true;}if(landing)result["availableQuests"]=JsonNode.Parse("""[{"objectiveKey":"preview-training","title":"Training grounds","status":"available"}]""");
        if(objective!=null){result["objective"]=JsonNode.Parse("""{"objectiveDefinitionKey":"preview-training","title":"Training grounds","progressCurrent":0,"progressRequired":1,"progressText":"Speak with the training instructor","status":"available"}""");}
        return result;
    }
}




