using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// CombatCastTimeline keeps one start/duration for each server action, even
// when committedAt is absent from the following realtime snapshots.
internal sealed partial class CombatView
{
    sealed record CastInfo(JsonNode Action,string Name,string Label,string Hint,string Icon,Brush Tint,bool IncomingHit,long End,long Duration){
        internal string Id=>Action.Str("abilityId");
        internal string Countdown(long now)=>CastCountdown(End-now);
        internal double Progress(long now)=>Math.Clamp(1-(End-now)/(double)Duration,0,1);
    }
    internal static string CastCountdown(long milliseconds){
        var tenths=(Math.Max(0,milliseconds)+99)/100;
        return $"{tenths/10}.{tenths%10}s";
    }
    Dictionary<string,CastInfo> castIndex=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> actorNames=new(StringComparer.OrdinalIgnoreCase);
    CastInfo[] threats=[];
    CastInfo? headerCast;
    long castNow;
    string NameOf(JsonNode? p)=>actorNames.GetValueOrDefault(p.Str("participantId"),p.Str("displayName"));
    CastInfo? ActorCast(string id)=>graveCast!=null&&id==warningOwner?graveCast:castIndex.GetValueOrDefault(id);
    internal string[] IncomingIds=>threats.Select(c=>c.Id).ToArray();
    void IndexCasts(){
        graveCast=null;
        var now=clock();castNow=now.ToUnixTimeMilliseconds();
        var previous=castIndex;castIndex=new(StringComparer.OrdinalIgnoreCase);
        var player=CombatApi.Player(snapshot,owner);
        actorNames.Clear();
        foreach(var group in snapshot.Rows("participants").GroupBy(p=>(p.Str("team"),p.Str("displayName").ToLowerInvariant()))){
            int i=0;foreach(var p in group.OrderBy(p=>p.Str("participantId"),StringComparer.Ordinal))
                actorNames[p.Str("participantId")]=(group.Count()>1?"#"+(++i)+" ":"")+p.Str("displayName");
        }
        if(!CombatApi.Terminal(snapshot)&&!snapshot.At("defeatRelease").Bool("isPending"))
        foreach(var action in snapshot.Rows("actions")){
            string pid=action.Str("actorParticipantId"),key=action.Str("actionId"),id=action.Str("abilityId");
            var actor=ById(pid);if(actor==null||!CombatApi.Living(actor)||key==""||!key.Equals(actor.Str("currentActionId"),StringComparison.OrdinalIgnoreCase)||action.Str("status")!="committed")continue;
            if(!DateTimeOffset.TryParse(action.Str("resolvesAt"),out var deadline))continue;
            long end=deadline.ToUnixTimeMilliseconds();if(end<=castNow)continue;
            var def=Definition(id);var old=previous.GetValueOrDefault(pid);
            long duration=DateTimeOffset.TryParse(action.Str("committedAt"),out var start)?end-start.ToUnixTimeMilliseconds():
                def.Int("commitmentMilliseconds")>0?def.Int("commitmentMilliseconds"):
                old?.Action.Str("actionId")==key&&old.End==end?old.Duration:end-castNow;
            if(duration<=0||duration<=100&&def?.Int("commitmentMilliseconds")==0)continue;
            var target=ById(action.Str("targetParticipantId"));var state=actor.At("classEngineState");
            var payload=snapshot.Rows("recentEvents").LastOrDefault(e=>e.Str("eventType")=="action_committed"&&e.At("payload").Str("actionId").Equals(key,StringComparison.OrdinalIgnoreCase)).At("payload");
            bool foe=actor.Str("team")=="enemies",local=target!=null&&target.Str("participantId")==player.Str("participantId");
            bool raid=id.StartsWith("enemy_frostlight_")||id is "enemy_eruption" or "enemy_marshal_hold_the_line" or "enemy_angel_shatter";
            bool tactic=state.Str("tacticActionId").Equals(key,StringComparison.OrdinalIgnoreCase);
            string family=def.Str("actionFamily"),category=def.Str("category").ToLowerInvariant();
            bool Kind(string group)=>Member("cast_"+group,family)||Member("cast_"+group,category);
            bool heal=id=="enemy_support_pulse"||Kind("healing")||Member("cast_healingAbilities",id);
            bool charged=tactic||Member("cast_charged",id);
            bool guard=!charged&&(Kind("defence")||Member("cast_defensiveAbilities",id));
            bool mechanic=raid||id is "enemy_angel_bolt" or "enemy_angel_teal_lock"||family=="mechanic"||category=="mechanic"||id.StartsWith("encounter_");
            (string icon,string color)=heal?("ability_priest_mend_green","67E799"):charged?("ability_warrior_break_step","FF635A"):
                guard?("ability_warrior_iron_turn","68C6FF"):mechanic?("ability_necromancer_command_undead_violet","D399FF"):("ability_warrior_measured_cut","FFB555");
            string label=id switch{
                "enemy_frostlight_chime"=>"The Last Chime","enemy_frostlight_despair"=>"Bell of Despair",
                "enemy_frostlight_smash"=>"Frosthorn Smash","enemy_frostlight_hooves"=>"Frozen Hooves",
                "enemy_frostlight_breath"=>"Winter's Breath","enemy_frostlight_blizzard"=>"Midnight Blizzard",
                "enemy_frostlight_shatter"=>"Shatterfrost","enemy_angel_shatter"=>"Shatter","enemy_angel_bolt"=>"Violet Bolt","enemy_angel_teal_lock"=>"Teal Lock",_=>payload.Str("displayName")};
            if(label=="")label=def.Str("displayName");
            if(label=="")label=EquipmentRequirements.Humanize(id.StartsWith("enemy_")?id[6..]:id);
            var name=local?"you":target.Str("displayName");if(name.Length>14)name=name[..14];
            var rules=definitions.At("paladinTactics");
            string hint=id switch{
                "enemy_eruption"=>"Heal, shield, or finish Cinderback. Cannot be interrupted.",
                "enemy_marshal_hold_the_line"=>"Interrupt before the Marshal raises his shield.",
                "enemy_frostlight_chime"=>"Break all three bells before the last chime!",
                "enemy_frostlight_despair"=>"Interrupt the bell or shield the raid.",
                "enemy_frostlight_shatter"=>"Shield allies before Shatterfrost.",
                "enemy_frostlight_blizzard"=>"Heal through four waves of frost.",
                "enemy_frostlight_hooves"=>"Active cooldowns will take two seconds longer.",
                "enemy_frostlight_smash"=>"Heavy strike on the marked fighter.",
                "enemy_frostlight_breath"=>"Shield the raid against the cold.",
                "enemy_angel_shatter"=>"Raid-wide damage. Heal and shield the raid.",
                "enemy_angel_teal_lock"=>"Destroy the Teal Orb to free the stunned ally.",
                "enemy_angel_bolt"=>"Heavy damage to the marked fighter.",
                "enemy_support_pulse" when rules!=null=>"Healing "+name,
                _ when rules!=null&&tactic=>"Charged hit → "+name+" • "+(state.Bool("braced")?"Takes -"+rules.Int("bracePercent")+"% damage":"Then vulnerable "+rules.Int("exhaustionSeconds")+"s"),
                "enemy_basic_strike" when rules!=null=>"Attacking "+name,_=>payload.Str("reactionHint")};
            if(hint=="")hint=def.Str("tacticalHint");
            if(hint=="")hint=target==null?"Casting":"Target • "+(local?"YOU":NameOf(target));
            castIndex[pid]=new(action,NameOf(actor),label,hint,foe?icon:def.Str("iconKey"),new SolidColorBrush((Color)ColorConverter.ConvertFromString("#"+color)),
                foe&&!heal&&!guard&&(local||raid&&player!=null&&CombatApi.Living(player)),end,duration);
        }
        threats=castIndex.Values.Where(c=>c.IncomingHit).OrderBy(c=>c.End).ThenBy(c=>c.Action.Str("actorParticipantId")).ToArray();
        headerCast=threats.FirstOrDefault()??ActorCast(CombatTiming.SelectedEnemy(snapshot,enemy).Str("participantId"));
        SyncHoldWindow(now);
    }

    FrameworkElement CastBar(Func<CastInfo?> current,bool header,List<Action> changes){
        var grid=new Grid{Background=new SolidColorBrush(Color.FromRgb(12,20,26))};
        var row=new DockPanel{Margin=new Thickness(2,0,3,2)};
        var icon=new Image{Width=header?15:13,Height=header?15:13,Stretch=Stretch.UniformToFill,Margin=new Thickness(0,0,3,0)};
        TextBlock Line()=>new(){FontSize=header?11:9,Foreground=Brushes.White,FontWeight=FontWeights.Bold,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        var title=Line();var time=Line();time.Margin=new Thickness(2,0,0,0);
        DockPanel.SetDock(time,Dock.Right);row.Children.Add(icon);row.Children.Add(time);row.Children.Add(title);
        var progress=new Border{Height=2,VerticalAlignment=VerticalAlignment.Bottom,RenderTransformOrigin=new Point(0,.5)};
        grid.Children.Add(row);grid.Children.Add(progress);
        changes.Add(()=>{
            var cast=current();grid.Visibility=cast==null?Visibility.Collapsed:Visibility.Visible;if(cast==null)return;
            icon.Source=catalog.AbilityGraphic(cast.Icon,cast.Id);title.Text=header?cast.Name+" • "+cast.Label:catalog.CastLabel(cast.Id,cast.Label);
            time.Text=cast.Countdown(castNow);time.Foreground=progress.Background=cast.Tint;progress.RenderTransform=new ScaleTransform(cast.Progress(castNow),1);
            System.Windows.Automation.AutomationProperties.SetHelpText(grid,cast.Name+" • "+cast.Label+" • "+cast.Hint);
        });
        return grid;
    }

    void BindAnnouncement(SharedUi ui){
        var announcement=Node("announcement").DeepClone();announcement["when"]="Always";
        var enrage=Node("enrage").DeepClone();enrage["when"]="Always";
        ui.Collections["header"]=()=>Node("header").Rows("children").Select(n=>n.Str("id") switch{"announcement"=>announcement,"enrage"=>enrage,_=>n});
        DynamicText(ui,"encounter",()=>(holding||graveCast!=null)&&threats.Length>0?$"YOU · {threats[0].Name} · {threats[0].Label} {threats[0].Countdown(castNow)}":threats.Length>0?(threats[0].Id=="enemy_marshal_hold_the_line"?"BOSS ORDER":"INCOMING  •  YOU")+(threats.Length>2?"  +"+(threats.Length-2)+" more":""):NameOf(CombatTiming.SelectedEnemy(snapshot,enemy)));
        ui.Factories["enrage"]=(w,h)=>{
            var label=SharedUi.Text(enrage,"");update.Add(()=>{
                if(CombatApi.Terminal(snapshot)||snapshot.At("defeatRelease").Bool("isPending")||snapshot.At("raidEnrageAt")==null){label.Visibility=Visibility.Collapsed;return;}
                label.Visibility=Visibility.Visible;int seconds=(int)Math.Ceiling(CombatTiming.Until(snapshot,"raidEnrageAt",clock()));
                label.Text=seconds==0?"ARMOR BREAK":$"ENRAGE {seconds/60}:{seconds%60:00}";label.Foreground=seconds<=30?Brushes.Salmon:Brushes.PaleGoldenrod;
            });return label;
        };
        ui.Factories["stunNotice"]=(w,h)=>{
            var label=SharedUi.Text(Node("stunNotice"),"STUNNED");
            update.Add(()=>label.Visibility=CombatTiming.Stun(snapshot,CombatApi.Player(snapshot,owner),clock())>0?Visibility.Visible:Visibility.Collapsed);
            return label;
        };
        ui.Factories["announcement"]=(w,h)=>{
            var area=new Grid();var single=Ui();
            single.Factories["attack"]=(x,y)=>{
                var label=SharedUi.Text(Node("attack"),"");var ordinary=label.Foreground;
                update.Add(()=>{
                    label.Foreground=holding?HoldTint:ordinary;
                    label.Text=holding?headerCast!.Label:headerCast==null?"":headerCast.Name+" • "+headerCast.Label;
                });
                return label;
            };
            DynamicText(single,"hint",()=>headerCast?.Hint??"");
            DynamicText(single,"time",()=>holding?HoldTime():headerCast?.Countdown(castNow)??"");
            single.Factories["incoming"]=(x,y)=>{var img=new Image{Stretch=Stretch.Uniform};update.Add(()=>img.Source=headerCast is {} c?catalog.AbilityGraphic(c.Icon,c.Id):null);return img;};
            single.Factories["cast"]=(x,y)=>{var line=new Border{HorizontalAlignment=HorizontalAlignment.Left};update.Add(()=>{line.Width=x*(headerCast?.Progress(castNow)??0);line.Background=headerCast?.Tint;});return line;};
            var panel=single.Build(announcement,w,h);area.Children.Add(panel);
            var pair=new StackPanel();for(int i=0;i<2;i++){int slot=i;var bar=CastBar(()=>threats.ElementAtOrDefault(slot),true,update);bar.Height=h/2;pair.Children.Add(bar);}
            area.Children.Add(pair);update.Add(()=>{
                panel.Visibility=(holding||graveCast!=null||threats.Length<2)&&headerCast!=null?Visibility.Visible:Visibility.Collapsed;
                pair.Visibility=!holding&&graveCast==null&&threats.Length>=2?Visibility.Visible:Visibility.Collapsed;
            });return area;
        };
    }
}
