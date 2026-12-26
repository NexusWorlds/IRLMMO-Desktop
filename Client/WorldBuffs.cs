using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace IRLMMO.Desktop;

internal sealed record WorldBuff(string Id,string Name,string Summary,string Description,bool Enabled,long Revision)
{
    internal string Icon=>Id=="alpha_madness"?"world_buff_alpha_madness":"ability_consumable";
    internal string Label=>Summary==""?Name:Name+" \u00b7 "+Summary;
    internal JsonObject Request(bool enable)=>new(){["id"]=Id,["enabled"]=enable,["revision"]=Revision};
    internal static IEnumerable<WorldBuff> Read(JsonNode response,string field)=>response.Rows(field)
        .Select(b=>new WorldBuff(b.Str("id").Trim(),b.Str("name").Trim(),b.Str("summary").Trim(),
            b.Str("description").Trim(),b.Bool("enabled"),b.Long("revision",0)))
        .Where(b=>b.Id!=""&&b.Name!="").DistinctBy(b=>b.Id);
}

// WorldTimedEffectPresentationCatalog. No local modifiers or reward multipliers.
internal sealed record MapBuff(string Icon,string Text,string Description,long? Start=null,long? End=null)
{
    internal static IEnumerable<MapBuff> Read(JsonNode response){
        foreach(var e in response.Rows("activeEffects")){
            var id=e.Str("effectDefinitionId").Trim().ToLowerInvariant();
            if(id=="")continue;
            double strength=Math.Max(0,e.Num("strength"));
            string value="+"+strength.ToString("0.##",CultureInfo.InvariantCulture);
            string reduction=$"{(int)(strength*100)}% Damage Reduction";
            string fallback=char.ToUpperInvariant(id[0])+id[1..].Replace('_',' ');
            var (icon,text,name)=id switch{
                "priest_blessing_resolve"=>("ability_priest_blessing_green",reduction,"Blessing of Resolve"),
                "paladin_blessing_courage"=>("ability_paladin_blessing_courage_owner",reduction,"Blessing of Courage"),
                "paladin_renewing_light"=>("ability_paladin_renewing_light_owner",value+" Health / tick","Renewing Light"),
                "bard_world_steadying_refrain"=>("ability_bard_steadying_refrain",reduction,"Steadying Refrain"),
                "consumable_fortitude_elixir"=>(strength>=8?"icon_inventory_major_fortitude_elixir":"icon_inventory_minor_fortitude_elixir",value+" Stamina","Fortitude Elixir"),
                "consumable_offensive_elixir"=>(strength>=4?"icon_inventory_major_prowess_elixir":"icon_inventory_minor_offensive_elixir",value+" Critical Chance \u00b7 "+value+" Accuracy","Prowess Elixir"),
                _=>("ability_consumable",fallback,fallback)
            };
            long? Time(string key)=>DateTimeOffset.TryParse(e.Str(key),out var at)?at.ToUnixTimeMilliseconds():null;
            yield return new(icon,text,name==text?name:name+", "+text,Time("startedAt"),Time("expiresAt"));
        }
        foreach(var b in WorldBuff.Read(response,"worldBuffs").Where(b=>b.Enabled))
            yield return new(b.Icon,b.Label,"World buff, "+b.Label+". "+b.Description);
    }
    internal string Badge(long now){
        if(End==null)return "";
        long seconds=Math.Max(0,End.Value/1000-now/1000);
        return seconds>=3600?$"{seconds/3600}h":seconds>=60?$"{seconds/60}m":$"{seconds}s";
    }
}

public sealed partial class MainWindow
{
    MapBuff[] effects=[];
    long effectOrigin,effectNext;
    long BuffNow=>effectOrigin+Environment.TickCount64;
    void BindEffects(JsonNode response){
        if(!response.Str("characterId").Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase)||
            !DateTimeOffset.TryParse(response.Str("serverTimeUtc"),out var stamp))return;
        long now=stamp.ToUnixTimeMilliseconds();
        effectOrigin=now-Environment.TickCount64;
        var next=MapBuff.Read(response).Where(e=>!e.End.HasValue||e.End>now).ToArray();
        bool changed=!next.SequenceEqual(effects);
        effects=next;
        TickEffects(now,true);
        if(changed&&playerHud!=null)PortraitEffects(playerHud);
    }
    void TickEffects(long now,bool force=false){
        if(!force&&(now<effectNext||!effects.Any(e=>e.End.HasValue)))return;
        effectNext=now+1000;
        if(effects.Any(e=>e.End<=now)){
            effects=effects.Where(e=>e.End==null||e.End>now).ToArray();
            if(playerHud!=null)PortraitEffects(playerHud);
        }
        if(tradePrompt is ContractRing ring)ring.UpdateEffects(effects,now);
    }
    void PortraitEffects(Canvas surface){
        surface.ToolTip=CanOpenGameTools||effects.Length>0||PetDown||FieldPolicy.Support(ActiveClassKey).Length>0?"Self actions":"Open character sheet";
        // Native 54 x 18 strip in PlayerStatusHudView, inside the existing player card.
        foreach(var item in surface.Children.OfType<Image>().Where(i=>Equals(i.Tag,"buff")).ToList())surface.Children.Remove(item);
        int i=0;
        foreach(var effect in effects.Take(3)){
            var image=new Image{Tag="buff",Source=catalog.Art(effect.Icon),Width=15,Height=15,Stretch=Stretch.UniformToFill,IsHitTestVisible=false};
            AutomationProperties.SetName(image,effect.Description);
            SharedUi.Put(surface,image,new Rect(6+18*i++,42,15,15));Panel.SetZIndex(image,10);
        }
    }
    Point? SelfAnchor()=>map==null||map.Spectral||CombatOwnsInput?null:
        indoor is {} room?room.SelfPoint:map.PlayerEffectPoint;

    sealed partial class ContractRing
    {
        StackPanel? stack;
        internal void AttachEffects(MapBuff[] effects,long now){
            stack=new StackPanel{IsHitTestVisible=false};
            Children.Add(stack);
            UpdateEffects(effects,now);
        }
        internal void UpdateEffects(MapBuff[] effects,long now){
            if(stack==null)return;
            stack.Children.Clear();
            foreach(var e in effects.OrderBy(e=>e.End??long.MaxValue)){
                var icon=new Grid{Width=34,Height=34};
                icon.Children.Add(new Image{Width=32,Height=32,Stretch=Stretch.UniformToFill,Source=catalog.Art(e.Icon)});
                string badge=e.Badge(now);
                if(e.End is long end){
                    var timer=new CombatCooldownOverlay{Width=32,Height=32,Badge=badge};
                    timer.Set((end-now)/1000d,(end-(e.Start??now))/1000d);icon.Children.Add(timer);
                }
                var line=new DockPanel();
                line.Children.Add(icon);
                line.Children.Add(new TextBlock{Text=e.Text,FontSize=12,FontWeight=FontWeights.Bold,Foreground=Brushes.White,
                    TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=34,
                    Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center});
                var row=new Border{Background=UiCatalog.Brush(null,"fill","#E0101D30"),BorderBrush=UiCatalog.Brush(null,"","#C49D43"),
                    BorderThickness=new Thickness(1),Padding=new Thickness(4,2,7,2),CornerRadius=new CornerRadius(7),
                    Margin=new Thickness(0,stack.Children.Count>0?3:0,0,0),HorizontalAlignment=HorizontalAlignment.Left,Child=line};
                AutomationProperties.SetName(row,e.Description+(badge==""?"":", "+badge+" remaining"));
                stack.Children.Add(row);
            }
            InvalidateMeasure();
        }
        protected override Size MeasureOverride(Size available){
            if(stack!=null)stack.Measure(new Size(Math.Max(1,available.Width-8),double.PositiveInfinity));
            return default;
        }
        protected override Size ArrangeOverride(Size size){
            if(anchor() is {} point)Center=point;
            if(stack!=null){
                var s=stack.DesiredSize;
                double y=Center.Y+radial.Radius(Center,size.Width,size.Height)+8;
                // Prefer the clear space above the Windows action bar when several effects stack.
                double bottom=DesktopHudFrame(catalog,"hud_bar",size.Width,size.Height)?.Top??size.Height;
                double scale=s.Height==0?1:Math.Clamp((bottom-y-4)/s.Height,.8,1);
                stack.RenderTransform=new ScaleTransform(scale,scale);
                double x=Math.Clamp(Center.X-s.Width*scale/2,4,Math.Max(4,size.Width-s.Width*scale-4));
                y=Math.Min(y,Math.Max(4,size.Height-s.Height*scale-4));
                stack.Arrange(new Rect(new Point(x,y),s));
            }
            return size;
        }
    }
}
