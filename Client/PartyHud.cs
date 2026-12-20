using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // Android PartyMemberHudView. The surrounding party stack has no surface of its own.
    static readonly Geometry PartyPanel=Geometry.Parse("M27 1 H172 L179 8 V40 L172 47 H27 L36 24 Z");
    static string PartyStateLabel(JsonNode m){
        if(m.Str("memberKind")=="party_assistant")return "AI "+EquipmentRequirements.Humanize(m.Str("assistantRoleKey","player"))+" \u2022 Following";
        var state=m.Str("worldState","exploring");
        if(state=="in_home"||m.Str("connectionState")=="in_home")return "In Home";
        if(m.Str("connectionState")=="offline")return "Offline";
        if(m.Str("lifeState")=="ghost")return "Ghost";
        return state switch{"in_combat"=>"In Combat","encounter_locked"=>"Entering Combat",_=>EquipmentRequirements.Humanize(state)};
    }
    readonly Dictionary<string,(TextBlock Label,string Name)> partyVoices=new();
    void UpdatePartySpeakers(){
        foreach(var (id,(label,name)) in partyVoices){
            bool speaking=voice?.Indicator(id)==Speaker.Talking;
            string text=speaking?"\u25b6 "+name:name;
            if(label.Text==text)continue;
            label.Text=text;label.Foreground=UiCatalog.Brush(null,"",speaking?"#8BF0B1":"#DAF2F9");
        }
    }
    sealed record PartyCardState(string Id,JsonNode Member,JsonNode Appearance);
    void RenderPartyHud(){
        run?.SyncTestParty(partyState);
        partyVoices.Clear();
        map?.SetAssistants(MyCharacterId,partyState.At("party"),member=>mercs?.Target(member));
        if(partyHud==null)return;
        int slot=0;
        foreach(var frame in hudElements.Where(pair=>pair.Value=="hud_party").Select(pair=>pair.Key))
            frame.Visibility=HasPartyHudMembers?Visibility.Visible:Visibility.Collapsed;
        foreach(var m in PartyHudMembers.Take(4)){
            var id=m.Str("characterId");
            var skin=m.At("effectiveAppearance")??new JsonObject();
            var card=partyHud.Children.OfType<Canvas>().Skip(slot).FirstOrDefault(c=>
                c.Tag is PartyCardState saved && string.Equals(saved.Id,id,StringComparison.OrdinalIgnoreCase));
            if(card==null){
                card=new Canvas{Width=180,Height=48,Background=Brushes.Transparent,Margin=new Thickness(0,0,0,2)};
                card.Children.Add(new System.Windows.Shapes.Path{Data=PartyPanel,Fill=UiCatalog.Brush(null,"","#E2141C22"),Stroke=UiCatalog.Brush(null,"","#5BA9C7"),StrokeThickness=1.2});
                card.MouseLeftButtonUp+=(_,e)=>{
                    if(card.Tag is not PartyCardState current)return;
                    e.Handled=true;
                    if(mercs?.Owned(current.Member)==true)mercs.Target(current.Member);else OpenSocial("Party roster");
                };
            }
            // Leave the active portrait attached through health, voice and chat refreshes.
            if(card.Tag is PartyCardState prior && JsonNode.DeepEquals(prior.Appearance,skin)){
                card.Children.RemoveRange(2,card.Children.Count-2);
                card.Tag=prior with {Member=m};
            }else{
                var appearance=skin.DeepClone();
                var portrait=new AnimatedAvatar(appearance,"portrait");
                // The card lookup above is scoped to this character, never its slot.
                if(card.Children.Count>1){
                    if(card.Children[1] is AnimatedAvatar old)portrait.CarryPortrait(old);
                    card.Children.RemoveRange(1,card.Children.Count-1);
                }
                SharedUi.Put(card,portrait,new Rect(1,1,46,46));
                card.Tag=new PartyCardState(id,m,appearance);
            }
            card.Opacity=m.Str("connectionState")=="offline"?.58:1;
            var oldSlot=partyHud.Children.IndexOf(card);
            if(oldSlot!=slot){
                if(oldSlot>=0)partyHud.Children.RemoveAt(oldSlot);
                partyHud.Children.Insert(slot,card);
            }
            slot++;
            TextBlock Line(string text,double y,double h,double size,string color){
                var label=new TextBlock{Text=text,FontSize=size,VerticalAlignment=VerticalAlignment.Center,Foreground=UiCatalog.Brush(null,"",color),TextTrimming=TextTrimming.CharacterEllipsis};
                SharedUi.Put(card,new Border{Child=label},new Rect(49,y,126,h));return label;
            }
            var name=SafeName(m.Str("displayName"))+(m.Str("role")=="leader"?"  \u2605":"");
            var title=Line(name,2,14,10,"#DAF2F9");
            if(m.Str("memberKind")!="party_assistant")partyVoices[m.Str("characterId")]=(title,name);
            Line($"L{m.Int("level",1)} {EquipmentRequirements.Humanize(m.Str("currentClassId"))} \u2022 {PartyStateLabel(m)}",15,12,7.8,"#B1CAD2");
            void Mini(bool hp,Color start,Color end){
                var key=hp?"Health":"Resource";double h=hp?8:4;
                var bar=new Grid{Background=null};
                bar.Children.Add(new Border{CornerRadius=new(3),Background=UiCatalog.Brush(null,"","#EB0C0E0F")});
                var ratio=Ratio(m,"current"+key,"maximum"+key);
                bar.Children.Add(new Border{CornerRadius=new(3),Background=new LinearGradientBrush(start,end,0),Clip=new RectangleGeometry(new Rect(0,0,126*ratio,h))});
                bar.Children.Add(new Border{CornerRadius=new(3),BorderThickness=new(.8),BorderBrush=UiCatalog.Brush(null,"","#DCBECDD3")});
                if(hp)bar.Children.Add(new TextBlock{Foreground=Brushes.White,FontSize=5.8,FontWeight=FontWeights.Bold,TextAlignment=TextAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center,Text=m.At("currentHealth")==null||m.Num("maximumHealth")<=0?"HP --/--":$"HP {m.Num("currentHealth"):0}/{m.Num("maximumHealth"):0}"});
                SharedUi.Put(card,bar,new Rect(49,hp?31:40,126,h));
            }
            bool low=m.At("currentHealth")!=null && m.Num("maximumHealth")>0 &&
                m.Num("currentHealth")<=m.Num("maximumHealth")*.25;
            if(low)Mini(true,Color.FromRgb(151,30,31),Color.FromRgb(225,61,48));
            else Mini(true,Color.FromRgb(40,118,63),Color.FromRgb(72,197,119));
            if(m.Num("maximumResource")>0)switch(m.Str("resourceKey").Trim().ToLowerInvariant()){
                case "mana": Mini(false,Color.FromRgb(38,83,166),Color.FromRgb(70,145,235));break;
                case "corruption": Mini(false,Color.FromRgb(91,28,84),Color.FromRgb(211,58,75));break;
            }
        }
        if(partyHud.Children.Count>slot)partyHud.Children.RemoveRange(slot,partyHud.Children.Count-slot);
        UpdatePartySpeakers();
    }
}
