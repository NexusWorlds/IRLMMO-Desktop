using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class Gathering
    {
        FrameworkElement? details;
        TextBlock? title,status,description,error;
        static Brush Ink(string hex)=>UiCatalog.Brush(null,"",hex);
        internal GatherCanvas? Surface {get;private set;}
        void Error(GatherSite site,string text){
            message=text;messageId=site.Id;
            if(map.Site(site.Id)==null){host.ShowInteractionNotice(text);return;}
            map.SelectActor(WorldMap.GatherMarker(site));map.DetailsSite=site.Id;
            ShowDetails();
        }

        // The HUD supplies the anchor. WorldHudPanelFactory creates the four native fields.
        internal void ShowDetails(){
            if(!Outdoors||map.SelectedSite is not {} s||map.DetailsSite!=s.Id||host.hud==null){
                if(details!=null)details.Visibility=Visibility.Collapsed;
                if(map.DetailsSite=="")message="";
                return;
            }
            const string doc="WorldHud.editor.json";
            double w=host.root.ActualWidth,h=host.root.ActualHeight;
            if(w<100||h<100)return;
            var node=host.catalog.Node(doc,"hud_resource")!;
            if(UiCatalog.Frame(node,Math.Min(PhoneW,w),h,UiCatalog.Band(w,h)) is not {} box)return;
            if(details==null){
                title=Label("",16,Ink("#FFDF98"));status=Label("",13,Ink("#D4DFF3"));
                description=Label("",12,Ink("#D4DFF3"));error=Label("",13,Ink("#FFABA4"));
                var ui=new SharedUi(host.catalog,doc,UiCatalog.Band(w,h));
                ui.Controls["hud.resource"]=new Border{Child=Stack(title,status,description,error),Padding=new Thickness(16,9,16,9),
                    CornerRadius=new CornerRadius(14),Background=UiCatalog.Brush(null,"fill","#F2101D30"),BorderBrush=Ink("#C9A360"),BorderThickness=new Thickness(2)};
                details=ui.Build(node,box.Width,box.Height);
                host.hud.Children.Add(details);
            }
            var now=map.GatherNow;
            title!.Text=s.Name;
            status!.Text=Busy?"Gathering.":s.Cooling(now)?"Ready in "+s.TimeLeft(now):!s.Ready(now)?"Unavailable":
                s.InReach(map.Position)?"In range":map.PresenceStatus!="current"?"Location "+map.PresenceStatus.Replace('_',' '):$"Within {(int)s.Radius} m required";
            var d=s.Distance(map.Position);
            var distance=d<1000?$"{(int)d} m":$"{d/1000:F1} km";
            description!.Text=$"{distance} away · Reward: +{s.Quantity} {s.ItemName}";
            error!.Text=messageId==s.Id?message:"";
            error.Visibility=error.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
            details.Width=box.Width;details.Height=double.NaN;
            details.Measure(new Size(box.Width,double.PositiveInfinity));
            var height=Math.Max(box.Height,details.DesiredSize.Height);
            details.Height=height;details.Visibility=Visibility.Visible;
            Canvas.SetLeft(details,(w-Math.Min(w,PhoneW))/2+box.X);
            var bottom=DesktopHudFrame(host.catalog,"hud_bar",w,h)?.Top??h;
            Canvas.SetTop(details,Math.Max(0,Math.Min(box.Bottom,bottom-10)-height));
        }

        // The Android work and reward modals are native, deliberately outside the sheet system.
        static TextBlock Centered(string value,double size,string hex,bool bold=false){
            var label=Label(value,size,Ink(hex),bold);
            label.TextAlignment=TextAlignment.Center;label.Margin=new Thickness(4);
            return label;
        }
        void Mount(StackPanel body,bool mine,bool reward,Action closed){
            var card=new Border{Width=reward?370:390,Child=body,Padding=reward?new Thickness(18,16,18,16):new Thickness(10),
                Background=UiCatalog.Brush(null,"fill",mine?"#2B2725":"#442F20"),BorderBrush=Ink(mine?"#A1602E":"#8B673D"),
                BorderThickness=new Thickness(3),CornerRadius=new CornerRadius(18)};
            var screen=new Grid{Background=Ink(mine?"#9B000000":"#96000000")};
            screen.Children.Add(new Viewbox{Child=card,StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(12)});
            host.held.Clear();host.tradePrompt=screen;host.promptDismissed=closed;
            host.root.Children.Add(screen);Panel.SetZIndex(screen,1570);
        }
        void Work(GatherSite site,Action<JsonObject> complete)=>Work(site.Mining,complete);
        internal void Work(bool mine,Action<JsonObject> complete){
            var close=Button("×",host.CloseTradePrompt);close.Width=46;close.Height=44;close.Margin=new Thickness(0);
            DockPanel.SetDock(close,Dock.Right);
            var header=new DockPanel();
            header.Children.Add(close);
            header.Children.Add(Centered(mine?"MINING":"HERBALISM",22,mine?"#F5B570":"#FFE193",true));
            var hint=Centered(mine?"Raise, then drive the pickaxe into the ore":"Sweep your sickle across the herbs",14,"#FFFFFF");
            var progress=Centered("",13,mine?"#E1BE91":"#DAEEA9");
            void Update(int n){
                progress.Text=mine?n==3?"Ore broken open!":$"Strike {n+1} / 3  •  Raise ↑ then strike ↓":
                    n==3?"Harvest complete!":$"Stroke {n+1} / 3  •  Swipe "+(n%2==0?"left → right":"right → left");
                if(n>0)host.audio.WorldEffect(mine?"gather_pickaxe_strike":"gather_herb_swipe");
            }
            Update(0);
            var footer=Centered(mine?"3 controlled strikes • Accuracy improves rewards • No failure state":
                "3 controlled sweeps • No failure state",12,mine?"#C5B8AA":"#D3C4AA");
            Surface=new GatherCanvas(host.catalog,mine,Update,evidence=>{
                if(!Current||Surface==null)return;
                host.CloseTradePrompt();complete(evidence);
            });
            Mount(Stack(header,hint,progress,Surface,footer),mine,false,()=>{Surface?.Stop();Surface=null;});
        }
        internal static string Icon(string item)=>item switch{
            "wild_herb"=>"inventory.material.herb.wild",
            "brightroot" or "moonleaf" or "starbloom"=>"inventory.material.herb."+item,
            "wild_fiber" or "copper_ore" or "gemstone" or "iron_ore" or "coal"=>"inventory.material."+item,
            "manganite_ore" or "chromite_ore" or "graveiron_ore"=>"inventory.material.ore."+item[..^4],
            _=>"inventory.fallback.material"
        };
        internal void Receipt(GatherSite site,JsonNode reward,bool replay)=>Receipt(site.Mining,reward,replay,site);
        internal void Receipt(bool mine,JsonNode reward,bool replay,GatherSite? site=null){
            var score=reward.At("interactionScore");
            var skill=reward.At("professionProgression");
            string gold=mine?"#F5B570":"#FFE193";
            var body=Stack(Centered(mine?"ORE EXTRACTED":"HARVEST COMPLETE",22,gold,true));
            if(score!=null)body.Children.Add(Centered($"{EquipmentRequirements.Humanize(score.Str("band","complete"))}  •  {score.Int("score")}",18,
                mine?"#F1CA76":"#B2E770",true));
            var yields=reward.Rows("yieldItems").ToArray();
            if(yields.Length==0)yields=[reward];
            foreach(var item in yields){
                string id=item.Str("itemDefinitionId"),key=Icon(id);
                var name=site!=null&&id==site.Item?site.ItemName:EquipmentRequirements.Humanize(id);
                int qty=item.Int("quantityAwarded",item.Int("itemQuantityAwarded"));
                var row=new DockPanel{Margin=new Thickness(6,4,6,4)};
                var border=ItemFrameColor(new JsonObject{["itemDefinitionId"]=id,["iconKey"]=key,["category"]="crafting_material"});
                row.Children.Add(new Border{Width=44,Height=44,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(2),
                    BorderBrush=Ink(border),Background=UiCatalog.Brush(null,"fill","#281E15"),Child=new Image{Source=host.catalog.Art(key)??host.catalog.Art("icon_inventory_fallback_material")}});
                var count=Centered($"x{qty}",17,gold,true);count.Width=54;DockPanel.SetDock(count,Dock.Right);row.Children.Add(count);
                var text=Label(name,16,Brushes.White,true);text.Margin=new Thickness(10,0,8,0);row.Children.Add(text);
                body.Children.Add(row);
            }
            long xp=skill.Long("experienceAwarded",0),bonus=skill.Long("bonusExperienceAwarded",0);
            if(xp>0){
                var label=$"+{xp} {skill.Str("professionName",mine?"Mining":"Herbalism")} XP";
                if(bonus>0&&bonus<=xp)label+=$" (+{bonus:N0} bonus XP)";
                body.Children.Add(Centered(label,15,mine?"#E0CDA5":"#DCEEA8",true));
            }
            if(replay)body.Children.Add(Centered("Recovered safely",12,"#C4B9A4"));
            var done=Button("Done",host.CloseTradePrompt);done.Height=48;done.Margin=new Thickness(0,10,0,0);
            body.Children.Add(done);
            var awards=LevelUpNotice.Awards(reward).Where(a=>a.Profession).ToArray();
            Mount(body,mine,true,()=>{
                if(Current)host.levelUp?.Enqueue(awards,()=>host.audio.WorldEffect("level_up"));
            });
            host.audio.WorldEffect("gather_reward");
        }
    }
}
