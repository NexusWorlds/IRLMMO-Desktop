using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

// Imported Android v5 layout, with runtime instances of the two actor templates.
internal sealed partial class CombatView : Canvas, IDisposable
{
    const string Doc="Combat.layout.json";const double W=440,H=840;
    readonly UiCatalog catalog;readonly string owner;readonly JsonNode? definitions;
    readonly Action<JsonNode> select;readonly Action<int> use;readonly Action finish;readonly Func<JsonNode> fallbackAppearance;readonly Action<string> useAbility;
    readonly Func<DateTimeOffset> clock;readonly Func<JsonNode?> learned;readonly Func<JsonNode?> loadout;
    readonly List<Action> update=[];readonly CreatureSprites sprites;
    readonly Canvas stage=new();readonly List<FrameworkElement> actors=[];readonly Dictionary<string,Point> anchors=new(StringComparer.OrdinalIgnoreCase);readonly CombatFeedback feedback=new();readonly CombatSound sounds;long lastEvent=-1;
    JsonNode snapshot=new JsonObject();string enemy="",ally="",message="",roster="",slotKey="";bool connected,busy;FrameworkElement? actionPanel,resultPanel;
    readonly Button?[] actionButtons=new Button?[8];
    HashSet<string> allyTargets=[];
    internal void SetAllyTargets(IEnumerable<string> ids){allyTargets=ids.ToHashSet();foreach(var change in actorChanges)change();}
    internal static int HotkeySlot(Key key)=>key switch
    {
        Key.D1 or Key.NumPad1=>0,Key.D2 or Key.NumPad2=>1,Key.D3 or Key.NumPad3=>2,
        Key.D4 or Key.NumPad4=>3,Key.D5 or Key.NumPad5=>4,Key.D6 or Key.NumPad6=>5,
        Key.D7 or Key.NumPad7=>6,_=>-1
    };
    internal bool TryUseHotkey(int slot)
    {
        foreach(var change in actionChanges)change();
        if(slot<0||slot>=7||PromptOpen||busy||CombatApi.Terminal(snapshot)||actionButtons[slot]?.IsEnabled!=true)return false;
        use(slot);return true;
    }
    readonly DispatcherTimer animation=new(){Interval=TimeSpan.FromMilliseconds(33)};
    public CombatView(UiCatalog catalog,string owner,JsonNode? definitions,Action<JsonNode> select,Action<int> use,Action finish,Func<JsonNode> fallbackAppearance,Action<string> useAbility,Func<DateTimeOffset>? clock=null,Func<JsonNode?>? learned=null,Func<JsonNode?>? loadout=null,GameAudio? audio=null)
    {
        sounds=new CombatSound(audio,owner);this.catalog=catalog;this.owner=owner;this.definitions=definitions;this.select=select;this.use=use;this.finish=finish;this.fallbackAppearance=fallbackAppearance;this.useAbility=useAbility;this.clock=clock??(()=>DateTimeOffset.UtcNow);this.learned=learned??(()=>null);this.loadout=loadout??(()=>null);
        Width=W;Height=H;ClipToBounds=true;Background=Brushes.Black;sprites=new CreatureSprites(()=>stage.InvalidateVisual());
        var ui=Ui();PutRoot(ui,"background");PutRoot(ui,"shade");var box=ui.Box(Node("stage"),W,H)!.Value;SharedUi.Put(this,stage,box);SharedUi.Put(this,feedback,box);Panel.SetZIndex(feedback,4);
        BindAnnouncement(ui);
        DynamicText(ui,"network",()=>connected?"●":"○");PutRoot(ui,"header");RememberPractice(ui);
        if(ui.Elements.TryGetValue("stunNotice",out var stun))update.Add(()=>stun.Visibility=CombatTiming.Stun(snapshot,CombatApi.Player(snapshot,owner),this.clock())>0?Visibility.Visible:Visibility.Collapsed);
        BindInspection();
        animation.Tick+=(_,_)=>{foreach(var child in actors)if(child is CreatureBattleSprite)child.InvalidateVisual();};animation.Start();
    }
    SharedUi Ui(string scene="Always")=>new(catalog,Doc,"Phone",scene);
    JsonNode Node(string id)=>catalog.Node(Doc,id)!;
    FrameworkElement? backdrop;
    bool frost;
    void PutRoot(SharedUi ui,string id){
        var box=ui.Box(Node(id),W,H)!.Value;
        var element=ui.Render(id,box.Width,box.Height);
        SharedUi.Put(this,element,box);
        if(id=="background")backdrop=element;
    }
    void Battlefield(){
        var goat=snapshot.Rows("participants").FirstOrDefault(p=>p.Str("creatureRank")=="world_boss"&&p.Str("visualAssetKey")=="enemy.boss.demon_goat");
        if(frost!=(goat!=null)){
            frost=goat!=null;
            var ui=Ui();
            if(frost)ui.Images["background"]=catalog.Graphic(Doc,"combat_battleback_frostlight");
            if(backdrop!=null)Children.Remove(backdrop);
            PutRoot(ui,"background");
            Panel.SetZIndex(backdrop!,-1);
        }
        if(frost&&backdrop!=null){
            double hp=goat.Num("currentHealth")/Math.Max(1,goat.Num("maximumHealth"));
            backdrop.Opacity=hp<=0?1:hp<=.35?.68:hp<=.7?.84:1;
        }
    }
    void DynamicText(SharedUi ui,string id,Func<string> value,List<Action>? changes=null)
    {
        var list=changes??update;ui.Factories[id]=(w,h)=>{var label=SharedUi.Text(Node(id),value());list.Add(()=>{var v=value();if(label.Text!=v){label.Text=v;}});return label;};
    }
    void BindEnemyName(SharedUi ui,JsonNode node,Func<JsonNode?> participant,bool dense)
    {
        ui.Factories["enemyName"]=(width,height)=>{
            var label=SharedUi.Text(node,"");
            label.TextWrapping=TextWrapping.NoWrap;
            label.Margin=default;
            string previous="";
            actorChanges.Add(()=>{
                var actor=participant();
                string name=NameOf(actor);
                string suffix=actor.Int("effectiveLevel")>0?$" · Lv {actor.Int("effectiveLevel")}":"";
                if(previous==name+suffix)return;
                label.ToolTip=previous=name+suffix;
                label.Text=previous;
                label.FontSize=node.Num("font",10);
                if(dense)label.FontSize=Math.Min(9.5,label.FontSize);
                // Keep the level readable even when duplicate numbering consumes part of the row.
                bool Fits(){
                    label.Measure(new Size(double.PositiveInfinity,height));
                    return label.DesiredSize.Width<=width-2;
                }
                while(!Fits()&&label.FontSize>8.5)label.FontSize-=.5;
                if(!Fits()){
                    var chars=System.Globalization.StringInfo.ParseCombiningCharacters(name);
                    for(int i=chars.Length-1;i>=0&&!Fits();i--)label.Text=name[..chars[i]]+"…"+suffix;
                }
            });
            return label;
        };
    }
    void Meter(SharedUi ui,string id,Func<double> value,List<Action> changes)
    {
        ui.Factories[id]=(w,h)=>{var grid=new Grid();var foreground=new Border{Background=UiCatalog.Brush(Node(id),"ink","#FFFFFF"),CornerRadius=new CornerRadius(Node(id).Num("radius")),HorizontalAlignment=HorizontalAlignment.Left};
            grid.Children.Add(foreground);changes.Add(()=>foreground.Width=Math.Clamp(value(),0,1)*w);return grid;};
    }
    readonly List<Action> actorChanges=[],actionChanges=[];
    JsonNode? ById(string id)=>snapshot.Rows("participants").FirstOrDefault(p=>p.Str("participantId").Equals(id,StringComparison.OrdinalIgnoreCase));
    double Ratio(JsonNode? p,string x,string max){
        double value=p.Num(x);
        if(x==heldMeter&&p.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase))value=Math.Min(value,heldValue);
        return value/Math.Max(1,p.Num(max));
    }
    JsonNode? ActiveAction(JsonNode? p)=>snapshot.Rows("actions").FirstOrDefault(a=>a.Str("actionId")==p.Str("currentActionId")&&a.Str("status")=="committed");
    string AbilityName(string id)=>Definition(id).Str("displayName",EquipmentRequirements.Humanize(id));
    double Remaining(JsonNode? a)=>CombatTiming.Until(a,"resolvesAt",clock());
    string Cast(JsonNode? p)=>ActorCast(p.Str("participantId")) is {} cast?cast.Label+" • "+cast.Countdown(castNow):"";
    JsonNode? Definition(string id)=>definitions.Rows("abilities").FirstOrDefault(x=>x.Str("id")==id);
    AvatarMotion Pose(JsonNode? p)
    {
        if(p.Str("state") is "downed" or "incapacitated")return new("Die","down",false);
        string pid=p.Str("participantId");
        if(ActiveAction(p) is {} a&&Remaining(a)>0&&Definition(a.Str("abilityId")) is {} ability&&ability.Num("commitmentMilliseconds")>0){
            oneShots.Remove(pid);return new(AttackPose(p,ability),a.Str("actionId"));
        }
        return oneShots.GetValueOrDefault(pid,new AvatarMotion("Idle"));
    }
    static string AttackPose(JsonNode? p,JsonNode? ability)
    {
        string cls=p.Str("classId");
        if(ability.Str("actionFamily") is "guard" or "command")return "Attack2";
        return cls=="hunter"?"Attack_Bow":cls is "mage" or "priest" or "bard" or "necromancer" or "chloromancer" or "warlock"||cls=="paladin"&&ability.Str("actionFamily")=="spell"?"Attack_Magic":"Attack1";
    }
    string CreaturePose(JsonNode? p)=>p.Str("state") is "downed" or "incapacitated"?"dead":Reacting(p,"skill")?"skill":Reacting(p,"hit")?"hit":Reacting(p,"attack")?"attack":"idle";
    internal static (double Width,double Height,double Step,double Bottom,bool Compact) ActorLayout(int count,double stageHeight,bool foe)
    {
        count=Math.Clamp(count,1,5);bool compact=count>=4;
        double width=foe?190:count<=2?170:count==3?154:140;
        double preferred=foe?count==1?210:count==2?200:count==3?170:150:count<=2?208:count==3?184:156;
        double bottom=foe?18:stageHeight<=560?10:18;double top=foe?10:stageHeight<=560?0:10;
        if(count==1)return(width,preferred,0,bottom,false);
        double maximumStep=Math.Max(0,Math.Floor((stageHeight-preferred-bottom-top)/(count-1)));
        double preferredStep=foe?count==2?210:190:count==2?190:150;
        if(compact||maximumStep<(foe?preferred:150)){bottom=stageHeight<=560?4:22;double usable=Math.Max(count,stageHeight-bottom-10);double h=Math.Min(Math.Floor(usable/count),preferred);return(width,h,Math.Floor((usable-h)/(count-1)),bottom,true);}
        return(width,preferred,Math.Min(preferredStep,maximumStep),bottom,false);
    }
    static void Absolute(JsonNode node,double x,double y,double w,double h)
    {
        // Project the native Android actor viewport, not the illustrative
        // artwork rectangle in the editor preview. Keep all authored styling.
        foreach(var k in new[]{"wp","hp","ax","ay","maxW","maxH","minW","minH","minX","rules"})((JsonObject)node).Remove(k);
        node["x"]=x;node["y"]=y;node["w"]=Math.Max(1,w);node["h"]=Math.Max(1,h);
    }
    internal static bool UsesHumanoid(JsonNode p)=>CombatApi.IsCharacter(p);
    internal Point? ActorAnchor(string id)=>anchors.TryGetValue(id,out var point)?point:null;
    internal object? FirstActor=>actors.FirstOrDefault();
    // The participant survives new snapshots and changes of row when reinforcements arrive.
    readonly Dictionary<string,EnemyDeath> enemyDeaths=new(StringComparer.OrdinalIgnoreCase);
    void SyncEnemyDeaths(){
        bool changed=false;
        foreach(var id in enemyDeaths.Keys.ToArray()){
            if(ById(id) is not {} actor||actor.Str("state")!="incapacitated"||actor.Str("team")!="enemies")
                changed|=enemyDeaths.Remove(id);
        }
        foreach(var p in snapshot.Rows("participants")){
            if(p.Str("team")!="enemies"||p.Str("state")!="incapacitated")continue;
            var id=p.Str("participantId");
            if(enemyDeaths.ContainsKey(id))continue;
            enemyDeaths[id]=new(Environment.TickCount64,Math.Max(350,sprites.BattleDuration(p.Str("visualAssetKey"),"dead"))+80);
            changed=true;
        }
        // Health, selection and the sprite must switch together even before the next animation tick.
        if(changed)foreach(var sprite in actors.OfType<CreatureBattleSprite>())sprite.InvalidateVisual();
    }
    void BuildActors()
    {
        stage.Children.Clear();actors.Clear();actorChanges.Clear();anchors.Clear();auraBounds.Clear();
        var players=snapshot.Rows("participants").Where(CombatApi.IsCharacter).OrderByDescending(p=>p.Str("characterId")==owner).ThenBy(p=>p.Str("displayName"),StringComparer.Ordinal).ThenBy(p=>p.Str("participantId"),StringComparer.Ordinal).Take(5).ToArray();
        var enemies=CombatApi.Enemies(snapshot).ToArray();
        var battlefield=snapshot.At("battlefield");
        int fixedCount=battlefield.Str("layoutKey") switch{"enemy_three_fixed"=>3,"enemy_four_fixed"=>4,_=>0};
        // Android numbers server-authored slots from the top, editor actor rows from the bottom.
        var authored=battlefield.Rows("slots").Where(s=>s.Str("team")=="enemies")
            .OrderBy(s=>s.Int("order")).Take(fixedCount).Reverse().ToArray();
        BindGraves(authored);
        var slots=authored.Select(s=>s.Str("participantId")).ToArray();
        if(slots.Length>0)enemies=enemies.Where(p=>slots.Contains(p.Str("participantId"),StringComparer.OrdinalIgnoreCase)).ToArray();
        else enemies=enemies.Take(5).ToArray();
        void Column(JsonNode[] arr,bool foe)
        {
            int count=arr.Length;if(count==0)return;var layout=ActorLayout(foe&&slots.Length>0?fixedCount:count,stage.Height,foe);
            double aw=layout.Width,height=layout.Height;bool compact=layout.Compact;
            for(int i=0;i<count;i++){
                var player=arr[i];string id=player.Str("participantId");string prefix=foe?"enemy":"party";
                JsonNode? P()=>ById(id);
                var template=Node(prefix).DeepClone();var parts=template.Rows("children").ToDictionary(n=>n.Str("id"));var card=parts[prefix+"Card"];
                bool dense=foe&&height<160;
                double rowWidth=foe?aw:aw+20;
                const double enemyGutter=31;
                double cardWidth=foe?Math.Min(156,rowWidth-enemyGutter-(dense?44:2)):compact?122:150;
                double cardX=foe?rowWidth-cardWidth-enemyGutter:compact?aw-cardWidth+3:(aw-cardWidth)/2;
                Absolute(card,cardX,foe?2:compact?1:18,cardWidth,65);
                var cardParts=card.Rows("children").ToDictionary(n=>n.Str("id"));
                foreach(var n in cardParts.Values)n["when"]="Always";
                if(dense)cardParts["enemyName"]["h"]=15;
                var ui=Ui();ui.Hidden.UnionWith(["classBadge","focus","target","partyCosmetic","partyClassPet"]);
                var effectsNode=parts[prefix+"Buff"];
                effectsNode["when"]="Always";
                bool hasCompanion=!foe&&player.At("activeCompanion").Str("visualAssetKey").Length>0;
                var strip=EffectBounds(foe,compact,rowWidth,height,hasCompanion);
                Absolute(effectsNode,strip.X,strip.Y,strip.Width,strip.Height);
                ui.Factories[prefix+"Buff"]=(w,h)=>EffectStack(id,w,h);
                string visual=player.Str("visualAssetKey");
                bool orb=foe&&visual is "enemy.angel.teal_orb" or "enemy.angel.purple_orb";
                bool boss=foe&&!orb&&(player.Str("creatureRank")=="world_boss"||sprites.BossArt(visual));
                double actorH=boss?height-(dense?48:56):dense?Math.Min(height-2,104):126;
                double actorW=boss?rowWidth-8:actorH;
                double actorY=boss?height-actorH-4:height-actorH-(dense?0:36);
                if(foe&&visual.StartsWith("enemy.frostlight.")){
                    double scale=visual=="enemy.frostlight.bell"?.56:.68;
                    actorY+=actorH*(1-scale)/2;actorW*=scale;actorH*=scale;
                }
                if(orb){
                    actorY+=actorH*(1-.35)/2;actorW*=.35;actorH*=.35;
                }
                Absolute(parts[prefix+"Actor"],foe?(rowWidth-actorW)/2:compact?-10:-12,foe?actorY:0,foe?actorW:aw,foe?actorH:height);
                bool propBacked=foe&&authored.Any(s=>s.At("prop")!=null&&s.Str("participantId").Equals(id,StringComparison.OrdinalIgnoreCase));
                FrameworkElement sprite=Practice!=null&&foe?new TrainingDummy():UsesHumanoid(player)?new AnimatedAvatar(player.At("effectiveAppearance") is JsonObject a?a:player.Str("characterId")==owner?fallbackAppearance():new JsonObject(),compact?"combat-compact":"combat",facing:true,motion:()=>Pose(P())):new CreatureBattleSprite(sprites,()=>P(),!foe,()=>CreaturePose(P()),boss,
                    death:foe&&!propBacked?()=>enemyDeaths.GetValueOrDefault(id):null);
                actors.Add(sprite);ui.Factories[prefix+"Actor"]=(w,h)=>sprite;
                if(foe)BindEnemyName(ui,cardParts["enemyName"],P,dense);
                else DynamicText(ui,"partyName",()=>NameOf(P()),actorChanges);
                Meter(ui,prefix+"Hp",()=>Ratio(P(),"currentHealth","maximumHealth"),actorChanges);
                Meter(ui,prefix+"Shield",()=>Ratio(P(),"currentShield","maximumHealth"),actorChanges);
                Meter(ui,prefix+"Energy",()=>Ratio(P(),"currentResource","maximumResource"),actorChanges);
                ui.Factories[prefix+"Cast"]=(w,h)=>CastBar(()=>ActorCast(id),false,actorChanges);
                // The original Android vertical stack collapses absent meters
                // and casts. The example JSON's fixed card height clips casts.
                if(!foe){
                    var cosmetic=player.At("activeCompanion");if(cosmetic.Str("visualAssetKey").Length>0){ui.Hidden.Remove("partyCosmetic");double size=CompanionSize(compact,height);Absolute(parts["partyCosmetic"],2,height-size-CompanionInset(compact,height),size,size);var pet=new CreatureBattleSprite(sprites,()=>P().At("activeCompanion"),true);actors.Add(pet);ui.Factories["partyCosmetic"]=(w,h)=>pet;}
                    var petPlayer=CombatApi.OwnedPet(snapshot,player);
                    if(petPlayer!=null){string petId=petPlayer.Str("participantId");ui.Hidden.Remove("partyClassPet");double petSize=petPlayer.Str("visualAssetKey").StartsWith("enemy.skeleton.")?(compact?77:94):(compact?70:86);var panel=parts["partyClassPet"];double petW=Math.Max(84,petSize),petH=petSize+30;Absolute(panel,rowWidth-petW,height-petH-(compact?10:12),petW,petH);
                        var petParts=panel.Rows("children").ToDictionary(n=>n.Str("id"));Absolute(petParts["partyPetSprite"],(petW-petSize)/2,0,petSize,petSize);Absolute(petParts["partyPetName"],0,petSize-1,petW,14);Absolute(petParts["partyPetHealth"],2,petSize+14,petW-4,9);Absolute(petParts["partyPetShield"],3,petSize+24,petW-6,4);petParts["partyPetShield"]["when"]="Always";
                        var pet=new CreatureBattleSprite(sprites,()=>ById(petId),true,()=>CreaturePose(ById(petId)));actors.Add(pet);ui.Factories["partyPetSprite"]=(w,h)=>pet;DynamicText(ui,"partyPetName",()=>ById(petId).Str("displayName"),actorChanges);Meter(ui,"partyPetHealth",()=>Ratio(ById(petId),"currentHealth","maximumHealth"),actorChanges);Meter(ui,"partyPetShield",()=>Ratio(ById(petId),"currentShield","maximumHealth"),actorChanges);}
                }
                if(foe){
                    ui.Hidden.Remove("focus");
                    var focus=parts["focus"];focus["when"]="Always";
                    double side=dense?34:focus.Num("w",48);
                    double center=dense?22:rowWidth/2+focus.Num("x",-48);
                    Absolute(focus,center-side/2,height-side+focus.Num("y",-3),side,side);
                    var children=focus.Rows("children").ToDictionary(n=>n.Str("id"));
                    if(dense)Absolute(children["focusFace"],4,4,26,26);
                    // The caption straddles the ring on Android. Keep it in this row, outside the clipped circle.
                    var caption=children["focusName"];
                    focus["children"]!.AsArray().Remove(caption);
                    template["children"]!.AsArray().Add(caption);
                    double captionWidth=dense?44:caption.Num("w",58);
                    Absolute(caption,center-captionWidth/2,focus.Num("y")-caption.Num("h",14)+1,captionWidth,caption.Num("h",14));
                    var face=new Grid { IsHitTestVisible=false };string lastFocus="";
                    ui.Factories["focusFace"]=(w,h)=>{
                        face.Clip=new EllipseGeometry(new Point(w/2,h/2),w/2,h/2);
                        return face;
                    };
                    // Match CombatFocusPortraitView. A committed recipient wins over ordinary aggro.
                    JsonNode? Recipient(){
                        if(P() is not {} actor||!CombatApi.Living(actor))return null;
                        var target=ActorCast(id)?.Action.Str("targetParticipantId")??"";
                        if(target!=""&&(ById(target)??snapshot.Rows("raidFocusTargets").FirstOrDefault(
                            t=>t.Str("participantId").Equals(target,StringComparison.OrdinalIgnoreCase))) is {} castTarget)return castTarget;
                        return CombatApi.Focus(snapshot,actor);
                    }
                    DynamicText(ui,"focusName",()=>Recipient().Str("displayName"),actorChanges);
                    actorChanges.Add(()=>{
                        var person=Recipient();
                        if(ui.Elements.TryGetValue("focus",out var frame))frame.Visibility=ui.Elements["focusName"].Visibility=person==null?Visibility.Hidden:Visibility.Visible;
                        string key=person==null?"":string.Join("|",person.Str("participantId"),person.Str("participantKind"),
                            person.Str("visualAssetKey"),person.At("effectiveAppearance")?.ToJsonString(),person.Str("state"));
                        if(lastFocus==key)return;
                        lastFocus=key;
                        foreach(var old in face.Children.OfType<CreatureBattleSprite>())actors.Remove(old);
                        face.Children.Clear();
                        if(person==null)return;
                        if(person.Str("participantKind") is "class_pet" or "companion"&&person.Str("visualAssetKey")!=""){
                            var portrait=new CreatureBattleSprite(sprites,()=>person,true,
                                ()=>person.Str("state") is "incapacitated" or "downed"?"dead":"idle",fitPortrait:true)
                                {Tag="focus.pet."+person.Str("participantId")};
                            // Loading packed frames is asynchronous. Invalidate the child itself on each
                            // animation tick, including when another actor was decoding at first render.
                            actors.Add(portrait);face.Children.Add(portrait);
                        }else if(UsesHumanoid(person)||person.At("effectiveAppearance")!=null){
                            face.Children.Add(new AnimatedAvatar(person.At("effectiveAppearance")??
                                (person.Str("characterId")==owner?fallbackAppearance():new JsonObject()),"portrait"));
                        }else{
                            string name=person.Str("displayName").Trim();
                            face.Children.Add(new TextBlock{Text=name.Length==0?"?":name[..Math.Min(2,name.Length)].ToUpperInvariant(),
                                FontSize=13,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
                        }
                    });
                    ui.Hidden.Remove("target");var target=parts["target"];target["when"]="Always";Absolute(target,dense?7:0,dense?0:height/2-15,30,30);ui.Factories["target"]=(w,h)=>new CombatReticle();}
                var body=ui.Build(template,rowWidth,height);RememberPractice(ui);var border=new Border{Child=body,Background=Brushes.Transparent,CornerRadius=new CornerRadius(8),BorderBrush=Brushes.Transparent,BorderThickness=new Thickness(1)};
                border.MouseLeftButtonUp+=(_,e)=>{if(P() is {} p&&(!foe||CombatApi.Living(p)))select(p);e.Handled=true;};
                actorChanges.Add(()=>{
                    bool living=P() is {} current&&CombatApi.Living(current);
                    border.IsHitTestVisible=!foe||living;
                    border.Visibility=propBacked&&!living?Visibility.Collapsed:Visibility.Visible;
                    bool selected=foe&&living&&CombatTiming.SelectedEnemy(snapshot,enemy).Str("participantId")==id;
                    if(ui.Elements.TryGetValue("target",out var marker))marker.Visibility=selected?Visibility.Visible:Visibility.Hidden;
                    bool targetable=!foe&&allyTargets.Contains(id);border.BorderBrush=targetable?Brushes.Gold:Brushes.Transparent;border.Cursor=foe||targetable?Cursors.Hand:Cursors.Arrow;
                    body.Opacity=!foe&&P().Num("currentHealth")<=0?.55:1;
                    double y=0;foreach(var key in new[]{"Name","Hp","Shield","Energy","Cast"}){
                        if(!ui.Elements.TryGetValue(prefix+key,out var el))continue;
                        bool show=key switch{"Shield"=>P().Num("currentShield")>0,"Energy"=>P().Num("maximumResource")>0,"Cast"=>ActorCast(id)!=null,_=>true};
                        el.Visibility=show?Visibility.Visible:Visibility.Collapsed;if(show){Canvas.SetTop(el,y);y+=el.Height+1;}
                    }
                    if(ui.Elements.TryGetValue(prefix+"Card",out var cardElement))cardElement.Height=Math.Max(20,y);
                    if(ui.Elements.TryGetValue("partyPetShield",out var petShield))petShield.Visibility=CombatApi.OwnedPet(snapshot,P()).Num("currentShield")>0?Visibility.Visible:Visibility.Collapsed;
                });
                int row=foe&&slots.Length>0?Array.FindIndex(slots,s=>s.Equals(id,StringComparison.OrdinalIgnoreCase)):i;
                double rowY=stage.Height-height-layout.Bottom-layout.Step*row;
                double rowX=foe?W-rowWidth-8:8;SharedUi.Put(stage,border,new Rect(rowX,Math.Max(0,rowY),rowWidth,height));
                double y=Math.Max(0,rowY);
                if(foe&&snapshot.At("encounterMechanic").Rows("protectionRules").Any(r=>r.Str("protectedParticipantId").Equals(id,StringComparison.OrdinalIgnoreCase)))
                    BindProtection(id,rowX+cardX,y+3,()=>ui.Elements[prefix+"Card"].Height);
                if(foe)BindHoldMark(id,rowX+rowWidth/2,y+height);
                anchors[id]=foe?new Point(rowX+rowWidth/2,y+actorY+actorH*.54):new Point(rowX+aw/2-(compact?10:12),y+height*(compact?.68:.66));
                auraBounds[id]=foe?(anchors[id],actorH*.27):(new Point(anchors[id].X,y+height*.62),Math.Min(37,height*.27));
                if(!foe&&CombatApi.OwnedPet(snapshot,player) is {} petActor){
                    var petId=petActor.Str("participantId");
                    double size=petActor.Str("visualAssetKey").StartsWith("enemy.skeleton.")?(compact?77:94):(compact?70:86);
                    anchors[petId]=new Point(rowX+rowWidth-Math.Max(84,size)/2,y+height-30-(compact?10:12)-size*.46);
                    auraBounds[petId]=(anchors[petId],size*.27);
                }
            }
        }
        Column(players,false);Column(enemies,true);
    }
    void BuildActions()
    {
        if(actionPanel!=null)Children.Remove(actionPanel);if(bardStatus!=null)Children.Remove(bardStatus);bardStatus=null;actionChanges.Clear();Array.Clear(actionButtons);var ui=Ui();
        DynamicText(ui,"engine",()=>CombatApi.Player(snapshot,owner) is {} p?CombatClassPolicy.Engine(snapshot,p,definitions,learned(),enemy,clock()):"",actionChanges);
        DynamicText(ui,"status",StageStatus,actionChanges);
        ui.Hidden.UnionWith(["now","cooldown"]);var slotIds=CombatApi.Slots(CombatApi.Player(snapshot,owner),loadout());bool bard=CombatApi.Player(snapshot,owner).Str("classId")=="bard";
        if(bard){ui.Hidden.UnionWith(["engine","status"]);}
        for(int i=0;i<8;i++){
            int slot=i;string id=slotIds[i];var definition=Definition(id);string label=i==7?(Practice!=null?"Options":"Retreat"):i==6?(Practice!=null?"Potion":"Bag"):definition==null?(i<3?$"Combat {i+1}":i<5?$"Utility {i-2}":"Fallback"):catalog.AbilityButtonLabel(definition);
            ui.Values["action"+i]=label;ui.Images["icon"+i]=i==7?catalog.AbilityGraphic("ability_retreat"):i==6?catalog.AbilityGraphic("ability_consumable"):id.Length==0?null:catalog.AbilityGraphic(definition.Str("iconKey"),id);
            ui.Actions["slot"+i]=()=>use(slot);
        }
        var box=ui.Box(Node("actions"),W,H)!.Value;actionPanel=ui.Render("actions",box.Width,box.Height);SharedUi.Put(this,actionPanel,box);
        RememberPractice(ui);if(bard)BuildBardStatus(box);
        for(int i=0;i<8;i++){
            int ix=i;string id=slotIds[i];if(!ui.Elements.TryGetValue("slot"+i,out var el))continue;
            var button=el as Button;if(button==null)continue;actionButtons[ix]=button;
            var cd=new CombatCooldownOverlay{IsHitTestVisible=false};var holder=new Grid();var ring=new CombatRecommendationRing{IsHitTestVisible=false};var mark=GoldBadge(HorizontalAlignment.Right,VerticalAlignment.Top,new Thickness(2));var window=GoldBadge(HorizontalAlignment.Stretch,VerticalAlignment.Bottom,new Thickness(3,0,3,18));
            if(button.Content is UIElement previous){
                button.Content=null;holder.Children.Add(previous);holder.Children.Add(cd);holder.Children.Add(ring);holder.Children.Add(window);holder.Children.Add(mark);
                if(ix<7)holder.Children.Add(new Border{Tag="combat.hotkey",HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(3),MinWidth=14,Height=15,CornerRadius=new CornerRadius(3),Background=new SolidColorBrush(Color.FromArgb(225,12,17,22)),BorderBrush=new SolidColorBrush(Color.FromRgb(189,153,87)),BorderThickness=new Thickness(1),IsHitTestVisible=false,Child=new TextBlock{Text=(ix+1).ToString(),FontSize=10,FontWeight=FontWeights.SemiBold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}});
                button.Content=holder;
            }
            if(ix==7)button.Focusable=false;
            string help=ix==7?"Retreat":$"[{ix+1}] "+(ix==6?"Open combat consumables":Definition(id).Str("description",id));
            BindAbilityState(button,id,ix,help,cd,ring,mark,window,ui.Elements.GetValueOrDefault("icon"+ix),actionChanges);
        }
    }
    string StageStatus()
    {
        var p=CombatApi.Player(snapshot,owner);var now=clock();if(CombatApi.Terminal(snapshot))return "Combat complete";
        if(p==null)return "Synchronizing combat.";if(CombatApi.PendingRelease(snapshot,p))return message.Length>0?message:"PARTY DOWNED • Release to the Veil";if(!CombatApi.Living(p))return "DOWNED • Watching for an eligible revival";double stun=CombatTiming.Stun(snapshot,p,now);if(stun>0)return "STUNNED • "+CombatTiming.Seconds(stun);
        if(waitingForServer)return "Waiting for the server.";
        if(message.Length>0)return message;
        if(p.Str("classId")=="warlock"&&ActiveAction(p) is {} channel&&channel.At("result").Str("kind")=="warlock_committed_channel"&&Remaining(channel)>0){var result=channel.At("result");return $"{AbilityName(channel.Str("abilityId"))} • {result.Int("completedTicks")}/{result.Int("tickCount")} • {CombatTiming.Seconds(Remaining(channel))}";}
        if(ActiveAction(p) is {} action&&Remaining(action)>0)return "COMMITTING • "+AbilityName(action.Str("abilityId"))+" \u2022 "+CombatTiming.Seconds(Remaining(action));
        if(CombatTiming.QueueOccupied(p))return "Action queued • Waiting for the server";
        if(p.Str("classId")=="bard"&&new BardCombatState(snapshot,p,definitions,learned(),enemy,now).Situation() is {Length:>0} situation)return situation;
        var (left,_)=CombatTiming.Opening(snapshot,p,CombatTiming.SelectedEnemy(snapshot,enemy),now);
        if(p.Str("classId")=="hunter"&&left>0)return CombatTiming.SelectedEnemy(snapshot,enemy).Str("displayName")+" • Opening "+CombatTiming.Seconds(left);
        double global=CombatTiming.Global(p,now);if(global>0)return "GLOBAL COOLDOWN • "+CombatTiming.Seconds(global);
        double recovery=CombatTiming.Until(p,"readyAt",now);if(recovery>0)return "RECOVERING • "+CombatTiming.Seconds(recovery);
        return "Ready • Choose an action";
    }
    static Border GoldBadge(HorizontalAlignment x,VerticalAlignment y,Thickness margin)=>new(){HorizontalAlignment=x,VerticalAlignment=y,Margin=margin,Background=new SolidColorBrush(Color.FromRgb(255,218,92)),CornerRadius=new CornerRadius(4),Padding=new Thickness(2,0,2,0),Height=13,Visibility=Visibility.Collapsed,IsHitTestVisible=false,Child=new TextBlock{Foreground=new SolidColorBrush(Color.FromRgb(39,28,6)),FontSize=8,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
    static void Badge(Border badge,string text){((TextBlock)badge.Child).Text=text;badge.Visibility=text.Length>0?Visibility.Visible:Visibility.Collapsed;}
    void BindAbilityState(Button button,string id,int ix,string help,CombatCooldownOverlay cd,CombatRecommendationRing ring,Border mark,Border window,UIElement? art,List<Action> changes)
    {
        if(ix<6)button.SetValue(FrameworkElement.TagProperty,id);
        System.Windows.Automation.AutomationProperties.SetName(button,Definition(id).Str("displayName",help));
        SharedUi.StyleButton(button,Node("slot"+ix),dimDisabled:false);
        Image? FindImage(DependencyObject? el){if(el is Image found)return found;if(el==null)return null;foreach(var child in LogicalTreeHelper.GetChildren(el))if(child is DependencyObject dep&&FindImage(dep) is {} img)return img;return null;}
        var ability=Definition(id);var img=FindImage(art);var colored=img?.Source;System.Windows.Media.Imaging.BitmapSource? grayscale=null;
        if(colored is System.Windows.Media.Imaging.BitmapSource bitmap){try{var bgra=new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);int stride=bgra.PixelWidth*4;var bytes=new byte[stride*bgra.PixelHeight];bgra.CopyPixels(bytes,stride,0);for(int i=0;i<bytes.Length;i+=4){byte gray=(byte)((bytes[i]*11+bytes[i+1]*59+bytes[i+2]*30)/100);bytes[i]=bytes[i+1]=bytes[i+2]=gray;}grayscale=System.Windows.Media.Imaging.BitmapSource.Create(bgra.PixelWidth,bgra.PixelHeight,bgra.DpiX,bgra.DpiY,PixelFormats.Bgra32,null,bytes,stride);grayscale.Freeze();}catch{}}
        changes.Add(()=>{
            if(Practice!=null){
                var info=Practice(ix);
                button.IsEnabled=info.Enabled;button.Opacity=info.Enabled?1:.6;
                cd.Set(info.Left,info.Total);
                ring.Visibility=info.Queued?Visibility.Visible:Visibility.Collapsed;
                Badge(mark,"");Badge(window,info.Queued?"NEXT":"");return;
            }
            var p=CombatApi.Player(snapshot,owner);var now=clock();bool isAbility=ix<6;var cooldown=isAbility?CombatTiming.Cooldown(p,ability,definitions,learned(),now):default;
            var cue=isAbility&&p!=null&&ability!=null?CombatTiming.Cue(snapshot,p,ability,definitions,enemy,now,learned()):default;
            bool available=ix==7?!CombatApi.Terminal(snapshot)&&!snapshot.At("defeatRelease").Bool("isPending")&&p.Str("state")!="downed":ix==6?CombatTiming.CanAct(snapshot,p,now):ability!=null&&CombatTiming.CanAct(snapshot,p,now)&&!CombatTiming.QueueOccupied(p)&&cooldown.Remaining<=0&&p.Num("currentResource")+.0001>=CombatTiming.Cost(p,ability,learned())&&!cue.Blocked;
            bool enabled=available&&!busy;button.IsEnabled=enabled;button.Opacity=!available&&cooldown.Remaining<=0?.72:1;
            if(img!=null&&colored!=null){img.Source=!enabled&&grayscale!=null?grayscale:colored;img.Opacity=enabled?1:.48;}
            cd.Set(cooldown.Remaining,cooldown.Total);
            bool recommended=cue.Recommended&&(BardCombatState.IsNote(id)||p.Str("classId") is "dark_knight" or "priest" or "chloromancer"||id=="mage_knot_the_weave");
            ring.Visibility=enabled&&(recommended||cue.Window>0)?Visibility.Visible:Visibility.Collapsed;
            Badge(mark,cue.Blocked&&p.Str("classId")!="bard"?"":cue.Mark??"");Badge(window,enabled&&cue.Window>0?CombatTiming.Bonus(cue.Window,p.Str("classId")):enabled&&recommended&&string.IsNullOrEmpty(cue.Mark)?"NOW":"");
            var hint=cue.Label??"";System.Windows.Automation.AutomationProperties.SetHelpText(button,help+(hint.Length>0?"\n"+hint:"")+(cooldown.Remaining>0?$"\n{(cooldown.IsGlobal?"Global cooldown":"Cooldown")} {CombatTiming.Seconds(cooldown.Remaining)}":""));
        });
    }
    internal bool InDungeon;
    bool releaseOpen;
    TextBlock? releaseCountdown;
    Button? releaseButton;
    void UpdateRelease(){
        if(!releaseOpen||releaseButton==null||releaseCountdown==null)return;
        var release=snapshot.At("defeatRelease");var now=clock();
        var remaining=CombatTiming.Until(release,"autoReleaseAt",now);
        releaseCountdown.Text="Your party has fallen"+(release.At("autoReleaseAt")==null?"":" • automatic release in "+CombatTiming.Seconds(remaining));
        releaseButton.Content=busy?"RELEASING.":"RELEASE TO THE VEIL";
        releaseButton.Opacity=busy?.55:1;
        releaseButton.IsEnabled=!busy&&CombatApi.CanRelease(snapshot,CombatApi.Player(snapshot,owner),now);
    }
    void UpdateResult()
    {
        releaseCountdown=null;releaseButton=null;
        if(!releaseOpen&&!CombatApi.Terminal(snapshot)){if(resultPanel!=null)Children.Remove(resultPanel);resultPanel=null;return;}
        if(resultPanel!=null)Children.Remove(resultPanel);
        var ui=Ui("Result");var layout=Node("result");
        if(releaseOpen){
            // Android's defeat panel has its own palette, independent of the result scene.
            layout=layout.DeepClone();
            // CombatEncounterActivity overlays a measured 300dp release panel above the action bar.
            if(InDungeon){
                layout["maxW"]=300;layout["y"]=-(116+42);
                var summary=layout.Rows("children").Single(n=>n.Str("id")=="summary");
                summary["x"]=12;summary["w"]=-24;summary["y"]=9;summary["h"]=36;
                layout["h"]=9+36+7+48+10;
            }
            layout["fill"]="#EC161122";layout["stroke"]="#BEA5F5";layout["radius"]=14;
            var button=layout.Rows("children").First(n=>n.Str("id")=="return");
            if(InDungeon){button["x"]=12;button["w"]=-24;button["y"]=-10;}
            button["fill"]="#453066";button["stroke"]="#CEB9FF";button["ink"]="#FFFFFF";
            button["bold"]=true;button["font"]=13;button["radius"]=12;button["line"]=1;
            releaseCountdown=SharedUi.Text(Node("summary"),"");
            releaseCountdown.Foreground=UiCatalog.Brush(null,"","#EEE8FF");
            releaseCountdown.FontSize=13;releaseCountdown.FontWeight=FontWeights.Bold;releaseCountdown.TextWrapping=TextWrapping.Wrap;
            ui.Factories["summary"]=(w,h)=>releaseCountdown;
            releaseButton=new Button();
            System.Windows.Automation.AutomationProperties.SetHelpText(releaseButton,"Release the defeated party to the Veil and return to the world as a Ghost.");
            releaseButton.Click+=(_,_)=>finish();ui.Controls["return"]=releaseButton;
        }else layout=RewardLayout(ui,layout);
        var box=ui.Box(layout,W,H)!.Value;resultPanel=ui.Build(layout,box.Width,box.Height);SharedUi.Put(this,resultPanel,box);Panel.SetZIndex(resultPanel,20);
    }
    Canvas? bardStatus;FrameworkElement? bookPanel,bagPanel;readonly List<Action> bookChanges=[],bagChanges=[];
    void BuildBardStatus(Rect box)
    {
        var row=new Canvas{Width=box.Width,Height=34};bardStatus=row;
        var harmony=new Border{CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Child=new TextBlock{FontSize=9.5,FontWeight=FontWeights.Bold,Foreground=Brushes.White,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap}};
        var progress=SharedUi.Text(Node("engine"),"");var status=SharedUi.Text(Node("status"),"");status.TextWrapping=TextWrapping.Wrap;
        var book=new Button{Content="PHRASES",FontSize=9.5,FontWeight=FontWeights.Bold,Foreground=new SolidColorBrush(Color.FromRgb(238,232,255)),Background=new SolidColorBrush(Color.FromArgb(205,47,36,74)),BorderBrush=new SolidColorBrush(Color.FromRgb(190,165,245)),BorderThickness=new Thickness(1),Padding=new Thickness(0)};book.Click+=(_,_)=>TogglePhrasebook();
        SharedUi.Put(row,harmony,new Rect(3,2,96,30));SharedUi.Put(row,progress,new Rect(103,1,box.Width-175,16));SharedUi.Put(row,status,new Rect(103,17,box.Width-175,17));SharedUi.Put(row,book,new Rect(box.Width-67,2,64,30));SharedUi.Put(this,row,new Rect(box.X,box.Y,box.Width,34));Panel.SetZIndex(row,6);
        actionChanges.Add(()=>{var p=CombatApi.Player(snapshot,owner);if(p==null)return;var bard=new BardCombatState(snapshot,p,definitions,learned(),enemy,clock());bool concordant=bard.Harmony=="Concordant";((TextBlock)harmony.Child).Text="HARMONY\n"+bard.Harmony.ToUpperInvariant();harmony.Background=new SolidColorBrush(concordant?Color.FromArgb(224,23,67,55):Color.FromArgb(224,72,42,31));harmony.BorderBrush=new SolidColorBrush(concordant?Color.FromRgb(128,225,190):Color.FromRgb(255,183,105));progress.Text=bard.Line();status.Text=StageStatus();});
    }
    public void TogglePhrasebook()
    {
        if(bookPanel!=null){ClosePhrasebook();return;}if(CombatApi.Player(snapshot,owner) is not {} player)return;
        var bard=new BardCombatState(snapshot,player,definitions,learned(),enemy,clock());const string prompts="AdventurePrompts.editor.json";var ui=new SharedUi(catalog,prompts,"Phone");var node=catalog.Node(prompts,"ui1229")!.DeepClone();node["h"]=600;var messageNode=node.Rows("children").First(x=>x.Str("binding")=="ui.message");ui.Hidden.Add(messageNode.Str("id"));var custom=node.Rows("children").First(x=>x.Str("binding")=="ui.custom");custom["y"]=62;custom["h"]=470;var positive=node.Rows("children").First(x=>x.Str("binding")=="ui.positive");positive["y"]=542;ui.Values["ui.title"]="Bard Phrasebook";ui.Values["ui.positive"]="Close";ui.Actions["ui.positive"]=ClosePhrasebook;
        ui.Factories["ui.custom"]=(w,h)=>{var rows=new StackPanel{Margin=new Thickness(5)};var heading=new TextBlock{Foreground=Brushes.Gold,FontSize=13,FontWeight=FontWeights.Bold,Margin=new Thickness(0,0,0,6)};rows.Children.Add(heading);bookChanges.Add(()=>heading.Text="Current Harmony: "+new BardCombatState(snapshot,CombatApi.Player(snapshot,owner)??player,definitions,learned(),enemy,clock()).Harmony);
            if(bard.Phrases.Length==0)rows.Children.Add(new TextBlock{Text="Server-authored phrasebook is unavailable.",Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap});
            foreach(var phrase in bard.Phrases){var card=new StackPanel{Margin=new Thickness(9)};var rim=new Border{CornerRadius=new CornerRadius(9),BorderBrush=new SolidColorBrush(Color.FromRgb(83,105,110)),BorderThickness=new Thickness(1),Background=new SolidColorBrush(Color.FromRgb(20,28,31)),Child=card,Margin=new Thickness(0,0,0,5)};void Line(string text,double size,Brush ink,bool bold=false){card.Children.Add(new TextBlock{Text=text,FontSize=size,Foreground=ink,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap});}Line(phrase.Str("displayName"),14,Brushes.White,true);Line("Notes: "+string.Join(" → ",GameplayActions.Strings(phrase,"noteDisplayNames")),12,Brushes.Gold,true);var cd=new TextBlock{FontSize=10,Foreground=Brushes.LightGray};card.Children.Add(cd);bookChanges.Add(()=>{var live=new BardCombatState(snapshot,CombatApi.Player(snapshot,owner)??player,definitions,learned(),enemy,clock());cd.Text=$"Cooldown: {phrase.Num("cooldownMilliseconds")/1000:0.#}s • {live.BookStatus(phrase)}";});foreach(string mode in new[]{"dissonant","concordant"}){var value=phrase.At(mode);var line=new TextBlock{FontSize=10.5,FontWeight=FontWeights.Bold,Margin=new Thickness(0,5,0,0),TextWrapping=TextWrapping.Wrap};card.Children.Add(line);bookChanges.Add(()=>{bool current=CombatApi.Player(snapshot,owner).At("classEngineState").Str("bardMode","dissonant")==mode;line.Text=(current?"CURRENT • ":"")+mode.ToUpperInvariant()+" • "+value.Str("role");line.Foreground=current?Brushes.PaleGreen:Brushes.LightGray;});if(value.Str("targetLine").Length>0)Line("Target: "+value.Str("targetLine"),10,Brushes.LightGray);foreach(var effect in GameplayActions.Strings(value,"effectLines"))Line("• "+effect,10.5,Brushes.White);}rows.Children.Add(rim);}
            return new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};};
        var surface=new Canvas{Width=W,Height=H,Background=new SolidColorBrush(Color.FromArgb(174,0,0,0))};var rect=ui.Box(node,W,H)!.Value;SharedUi.Put(surface,ui.Build(node,rect.Width,rect.Height),rect);bookPanel=surface;SharedUi.Put(this,surface,new Rect(0,0,W,H));Panel.SetZIndex(surface,100);foreach(var change in bookChanges)change();
    }
    void ClosePhrasebook(){if(bookPanel!=null)Children.Remove(bookPanel);bookPanel=null;bookChanges.Clear();}
    public bool BagOpen=>bagPanel!=null;
    public void CloseBag(){if(bagPanel!=null)Children.Remove(bagPanel);bagPanel=null;bagChanges.Clear();}
    public void ShowBag(JsonNode[] items,Action<JsonNode> choose)
    {
        CloseBag();int cols=Math.Clamp(items.Length,1,4),rows=Math.Min(3,(items.Length+cols-1)/cols);double width=Math.Max(116,16+cols*54+(cols-1)*4),height=44+rows*54+Math.Max(0,rows-1)*4;
        var content=new StackPanel{Margin=new Thickness(8,5,8,8)};content.Children.Add(new TextBlock{Text="CONSUMABLES",FontSize=10,FontWeight=FontWeights.Bold,Foreground=Brushes.Gold,Height=28,TextAlignment=TextAlignment.Center,VerticalAlignment=VerticalAlignment.Center});var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=cols,Rows=(items.Length+cols-1)/cols};
        foreach(var item in items){var overlay=new Grid{Width=54,Height=54};overlay.Children.Add(new Image{Source=catalog.Art(item.Str("iconKey")),Stretch=Stretch.Uniform});var cd=new CombatCooldownOverlay{IsHitTestVisible=false};overlay.Children.Add(cd);overlay.Children.Add(new TextBlock{Text=Math.Max(0,item.Int("quantity")-item.Int("reservedQuantity")).ToString(),Foreground=Brushes.White,Background=Brushes.Black,FontSize=10,FontWeight=FontWeights.Bold,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom});var button=new Button{Content=overlay,Padding=new Thickness(0),Margin=new Thickness(2),Width=54,Height=54,Background=new SolidColorBrush(Color.FromRgb(18,24,26)),BorderBrush=new SolidColorBrush(Color.FromRgb(150,169,166)),BorderThickness=new Thickness(1)};button.Click+=(_,_)=>choose(item);grid.Children.Add(button);
            bagChanges.Add(()=>{var p=CombatApi.Player(snapshot,owner);double left=CombatBag.Remaining(p,item,clock());cd.Set(left,45);button.IsEnabled=!busy&&(Practice!=null||CombatTiming.CanAct(snapshot,p,clock())&&left<=0);System.Windows.Automation.AutomationProperties.SetName(button,item.Str("name")+(left>0?" • "+CombatTiming.Seconds(left):""));});}
        content.Children.Add(new ScrollViewer{Content=grid,Height=rows*58,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});var panel=new Border{Background=new SolidColorBrush(Color.FromArgb(246,10,16,18)),BorderBrush=new SolidColorBrush(Color.FromRgb(199,170,104)),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Child=content};bagPanel=panel;SharedUi.Put(this,panel,new Rect(Math.Clamp(W*6.5/8-width/2,4,W-width-4),H-84-height-4,width,height));Panel.SetZIndex(panel,40);foreach(var change in bagChanges)change();
    }
    long lastResultVersion=-1;string resultStatus="";
    bool waitingForServer;
    public void Update(JsonNode s,string enemy,string ally,string message,bool connected,bool busy,bool stalled=false)
    {
        waitingForServer=stalled;snapshot=s;SyncEnemyDeaths();Battlefield();this.enemy=enemy;this.ally=ally;this.message=message;this.connected=connected;this.busy=busy;
        bool pending=CombatApi.PendingRelease(s,CombatApi.Player(s,owner));
        if(CombatApi.Terminal(s)||pending){
            CloseInspection();ClosePhrasebook();CloseBag();ClosePetCommands();
            if(retreatPrompt!=null){Children.Remove(retreatPrompt);retreatPrompt=null;}
        }
        IndexCasts();
        var newRoster=string.Join("|",s.Rows("participants").OrderBy(p=>p.Str("participantId"),StringComparer.Ordinal).Select(p=>p.Str("participantId")+":"+p.Str("participantKind")+":"+p.Str("characterId")+":"+p.Str("displayName")+":"+p.Str("visualAssetKey")+":"+p.At("effectiveAppearance")?.ToJsonString()+":"+p.At("activeCompanion").Str("visualAssetKey")));
        newRoster+="|"+s.At("battlefield").Str("layoutKey")+"|"+string.Join("|",s.At("battlefield").Rows("slots")
            .OrderBy(slot=>slot.Int("order")).ThenBy(slot=>slot.Str("slotKey")).Select(slot=>slot.ToJsonString()))+"|"+s.At("encounterMechanic").At("protectionRules")?.ToJsonString();
        if(roster!=newRoster){roster=newRoster;BuildActors();}
        var newSlots=CombatApi.Player(s,owner).Str("classId")+"|"+string.Join("|",CombatApi.Slots(CombatApi.Player(s,owner),loadout()));if(actionPanel==null||slotKey!=newSlots){slotKey=newSlots;BuildActions();}
        if(InDungeon){
            bool wipe=s.At("defeatRelease").Bool("isPending");
            foreach(var button in actionButtons)if(button!=null){
                button.Visibility=CombatApi.Terminal(s)||wipe&&button==actionButtons[7]?Visibility.Hidden:Visibility.Visible;
            }
            if(actionPanel!=null)actionPanel.Opacity=wipe?.38:1;
        }
        if(commandTray!=null&&Practice==null){
            var player=CombatApi.Player(s,owner);
            var ids=CombatApi.PetCommands(s,player,learned());
            if(!CombatTiming.CanAct(s,player,clock())||ids.Length==0)ClosePetCommands();
            else if(!ids.SequenceEqual(trayIds)){ClosePetCommands();TogglePetCommands(ids);}
        }
        UpdateGraves();
        foreach(var action in update)action();foreach(var action in actorChanges)action();foreach(var action in actionChanges)action();foreach(var action in petChanges)action();foreach(var action in bagChanges)action();foreach(var action in bookChanges)action();
        if(Practice==null&&bagPanel!=null&&!CombatTiming.CanAct(s,CombatApi.Player(s,owner),clock()))CloseBag();
        ReceiveEvents();
        UpdateMechanicBanner();
        bool blocked=Loot?.Blocking==true;
        if(blocked!=lastBlocked||pending!=releaseOpen||resultStatus!=s.Str("status")||CombatApi.Terminal(s)&&lastResultVersion!=CombatApi.Version(s)){
            lastBlocked=blocked;releaseOpen=pending;resultStatus=s.Str("status");lastResultVersion=CombatApi.Version(s);UpdateResult();
        }
        UpdateRelease();
        if(CombatApi.Terminal(s))UpdateLootPanel();
    }
    string[] trayIds=[];Canvas? commandTray;readonly List<Action> petChanges=[];
    public void ClosePetCommands(){if(commandTray!=null)Children.Remove(commandTray);commandTray=null;trayIds=[];petChanges.Clear();}
    public void TogglePetCommands(string[] ids)
    {
        if(commandTray!=null){ClosePetCommands();return;}
        var tray=new Canvas{Width=W-10,Height=74,Background=new SolidColorBrush(Color.FromArgb(235,9,14,17))};commandTray=tray;trayIds=ids;
        double cell=tray.Width/8, start=(8-ids.Length)/2.0*cell;
        for(int i=0;i<ids.Length;i++){string id=ids[i];var ability=Definition(id);if(ability==null)continue;
            var ui=Ui();var slot=Node("slot0").DeepClone();ui.Hidden.UnionWith(["now","cooldown"]);ui.Images["icon0"]=catalog.AbilityGraphic(ability.Str("iconKey"),id);ui.Values["action0"]=catalog.AbilityButtonLabel(ability);ui.Actions["slot0"]=()=>useAbility(id);
            var el=ui.Build(slot,cell-4,68);SharedUi.Put(tray,el,new Rect(start+i*cell+2,3,cell-4,68)); if(el is Button button&&button.Content is UIElement original){var holder=new Grid();var cd=new CombatCooldownOverlay{IsHitTestVisible=false};var ring=new CombatRecommendationRing{IsHitTestVisible=false};var mark=GoldBadge(HorizontalAlignment.Right,VerticalAlignment.Top,new Thickness(2));var window=GoldBadge(HorizontalAlignment.Stretch,VerticalAlignment.Bottom,new Thickness(3,0,3,18));button.Content=null;holder.Children.Add(original);holder.Children.Add(cd);holder.Children.Add(ring);holder.Children.Add(mark);holder.Children.Add(window);button.Content=holder;if(Practice==null)BindAbilityState(button,id,0,ability.Str("description",id),cd,ring,mark,window,ui.Elements.GetValueOrDefault("icon0"),petChanges);}
        }
        SharedUi.Put(this,tray,new Rect(5,H-116-74,W-10,74));Panel.SetZIndex(tray,30);foreach(var change in petChanges)change();
    }
    FrameworkElement? retreatPrompt;
    public bool PromptOpen=>lootPanel!=null||VictoryOpen||retreatPrompt!=null||bookPanel!=null||inspection!=null;
    public void ConfirmRetreat(Action retreat)
    {
        if(retreatPrompt!=null){Children.Remove(retreatPrompt);retreatPrompt=null;return;}
        const string prompts="AdventurePrompts.editor.json";
        var ui=new SharedUi(catalog,prompts,"Phone");var node=catalog.Node(prompts,"ui1308")!;
        ui.Values["ui.title"]="Retreat from combat?";ui.Values["ui.message"]="Retreat has a three-second server-authoritative commitment and may be interrupted by the fight.";ui.Values["ui.negative"]="Stay";ui.Values["ui.positive"]="Retreat";
        void Dismiss(){if(retreatPrompt!=null)Children.Remove(retreatPrompt);retreatPrompt=null;}
        ui.Actions["ui.negative"]=Dismiss;ui.Actions["ui.positive"]=()=>{Dismiss();retreat();};
        var surface=new Canvas{Width=W,Height=H,Background=new SolidColorBrush(Color.FromArgb(174,0,0,0))};var rect=ui.Box(node,W,H)!.Value;
        SharedUi.Put(surface,ui.Build(node,rect.Width,rect.Height),rect);retreatPrompt=surface;SharedUi.Put(this,surface,new Rect(0,0,W,H));Panel.SetZIndex(surface,100);
    }
    public void Dispose(){CloseStats();CloseInspection();ClosePetCommands();CloseBag();ClosePhrasebook();animation.Stop();feedback.Stop();sprites.Dispose();}
}
internal sealed record EnemyDeath(long Started,long Delay)
{
    // Android EnemyCombatActorView uses a runtime GradientDrawable inside the enemy actor.
    static readonly DrawingImage Marker=CreateMarker();
    static DrawingImage CreateMarker(){
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            var shape=Geometry.Parse("M 1,19 Q 1,1 19,1 L 55,1 Q 73,1 73,19 L 73,87 Q 73,91 69,91 L 5,91 Q 1,91 1,87 Z");
            dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(91,96,100)),new Pen(new SolidColorBrush(Color.FromRgb(45,49,52)),2),shape);
            var title=new FormattedText("RIP",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),12,Brushes.Black,1);
            var origin=new Point(37-title.Width/2,46-title.Height/2);
            dc.DrawText(title,origin+new Vector(0,1));
            title.SetForegroundBrush(new SolidColorBrush(Color.FromRgb(225,225,215)));
            dc.DrawText(title,origin);
        }
        var marker=new DrawingImage(group);marker.Freeze();return marker;
    }
    internal static void Draw(DrawingContext dc,double w,double h){
        var scale=Math.Min(1,Math.Min(w/74,h/92));
        dc.DrawImage(Marker,new Rect((w-74*scale)/2,Math.Max(0,h-92*scale-6),74*scale,92*scale));
    }
}
internal sealed class CreatureBattleSprite(CreatureSprites sprites,Func<JsonNode?> source,bool right,Func<string>? pose=null,bool fitBoss=false,bool fitPortrait=false,Func<EnemyDeath?>? death=null):FrameworkElement
{
    string lastPose="";long poseStart;
    internal bool HasFrame {get;private set;}
    internal bool ShowingTombstone {get;private set;}
    protected override void OnRender(DrawingContext dc){
        var p=source();if(p==null||ActualWidth<=0||ActualHeight<=0)return;
        var name=pose?.Invoke()??"idle";if(name!=lastPose){lastPose=name;poseStart=Environment.TickCount64;}
        var fallen=death?.Invoke();
        long elapsed=Environment.TickCount64-(fallen?.Started??poseStart);
        ShowingTombstone=fallen!=null&&elapsed>=fallen.Delay;
        if(ShowingTombstone){
            EnemyDeath.Draw(dc,ActualWidth,ActualHeight);
            HasFrame=true;
            return;
        }
        HasFrame=sprites.DrawBattle(dc,p.Str("visualAssetKey"),new Rect(0,0,ActualWidth,ActualHeight),right,name,elapsed,fitBoss,fitPortrait);
    }
}
internal sealed class CombatReticle:FrameworkElement
{
    protected override void OnRender(DrawingContext dc){
        var c=new Point(ActualWidth/2,ActualHeight/2);
        foreach(var pen in new[]{new Pen(Brushes.Black,5),new Pen(new SolidColorBrush(Color.FromRgb(255,213,89)),2.5)}){
            dc.DrawEllipse(null,pen,c,7.5,7.5);dc.DrawEllipse(null,pen,c,1.6,1.6);
            foreach(var v in new[]{new Vector(-1,0),new Vector(1,0),new Vector(0,-1),new Vector(0,1)})dc.DrawLine(pen,c+v*10,c+v*13);
        }
    }
}

internal sealed class CombatCooldownOverlay:FrameworkElement
{
    internal string? Badge {get;init;}
    double remaining,total;
    public void Set(double r,double t){if((remaining>0)==(r>0)&&Math.Abs(remaining-r)<.025&&total==t)return;remaining=r;total=t;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc)
    {
        if(remaining<=0||ActualWidth<=0||ActualHeight<=0)return;
        double ratio=Math.Clamp(remaining/Math.Max(.01,Math.Max(total,remaining)),0,1);var c=new Point(ActualWidth/2,ActualHeight/2);double rx=c.X,ry=c.Y;
        var brush=new SolidColorBrush(Color.FromArgb(185,7,10,12));
        if(ratio>=.999)dc.DrawEllipse(brush,null,c,rx,ry);else{
            double a=ratio*2*Math.PI-Math.PI/2;var geom=new StreamGeometry();using(var g=geom.Open()){g.BeginFigure(c,true,true);g.LineTo(new Point(c.X,0),true,false);g.ArcTo(new Point(c.X+Math.Cos(a)*rx,c.Y+Math.Sin(a)*ry),new Size(rx,ry),0,ratio>.5,SweepDirection.Clockwise,true,false);}dc.DrawGeometry(brush,null,geom);
        }
        string label=Badge??(remaining>=60?$"{(int)Math.Ceiling(remaining)/60}:{(int)Math.Ceiling(remaining)%60:00}":remaining>=10?$"{(int)remaining}":$"{remaining:0.0}");
        var text=new FormattedText(label,System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),Math.Min(ActualWidth,ActualHeight)*(Badge==null?.27:Math.Min(.52,1.58/Badge.Length)),Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text,new Point(c.X-text.Width/2,c.Y-text.Height/2));
    }
}

internal sealed class CombatRecommendationRing:FrameworkElement
{
    long started;
    public CombatRecommendationRing(){
        Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Color.FromRgb(255,176,38),BlurRadius=8,ShadowDepth=0};
        IsVisibleChanged+=(_,_)=>{
            CompositionTarget.Rendering-=Redraw;
            if(IsVisible){started=Environment.TickCount64;CompositionTarget.Rendering+=Redraw;}
        };
        Unloaded+=(_,_)=>CompositionTarget.Rendering-=Redraw;
    }
    void Redraw(object? sender,EventArgs args)=>InvalidateVisual();
    protected override void OnRender(DrawingContext dc){
        if(ActualWidth<7||ActualHeight<7)return;
        double x=ActualWidth/2,y=ActualHeight/2,phase=((Environment.TickCount64-started)%1250)/1250d*2*Math.PI-Math.PI/2;
        var radius=new Size(x-3,y-3);
        var pen=new Pen(new SolidColorBrush(Color.FromRgb(255,218,82)),3.5){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        Point Tip(double angle)=>new(x+radius.Width*Math.Cos(angle),y+radius.Height*Math.Sin(angle));
        for(int i=0;i<2;i++){
            var arc=new StreamGeometry();
            using(var g=arc.Open()){
                g.BeginFigure(Tip(phase),false,false);
                g.ArcTo(Tip(phase+112*Math.PI/180),radius,0,false,SweepDirection.Clockwise,true,false);
            }
            dc.DrawGeometry(null,pen,arc);phase+=Math.PI;
        }
    }
}
