using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private static readonly (string Field,string Label,string Default,string Choices)[] privacyOptions=[
        ("friendRequestPolicy","Who may send friend requests","nearby_only","everyone nearby_only nobody"),
        ("partyInvitePolicy","Who may invite you to a Party","friends_or_nearby","friends_or_nearby friends_only nobody"),
        ("guildInvitePolicy","Who may invite you to a Guild","friends_only","friends_or_nearby friends_only nobody"),
        ("nearbyVisibility","Who may see you nearby","everyone","everyone friends_party hidden"),
        ("profileVisibility","Who may inspect your profile","nearby","nearby friends_party_guild nobody"),
        ("onlineVisibility","Who may see online state","friends_party_guild","friends_party_guild friends_party nobody"),
        ("directMessagePolicy","Who may send you Tell messages","friends_party_guild","everyone friends_party_guild friends_only nobody"),
        ("tradeInvitePolicy","Who may invite you to Trade nearby","friends_party_guild_nearby","everyone_nearby friends_party_guild_nearby friends_only_nearby nobody"),
        ("mailRecipientPolicy","Who may send you player Mail","friends_and_guildmates","social_code_anyone friends_and_guildmates friends_only nobody")];

    private static JsonObject PrivacyBody(JsonNode settings){
        var data=new JsonObject();
        foreach(var (key,_,fallback,_) in privacyOptions)data[key]=settings.Str(key,fallback);
        data["globalChatEnabled"]=settings.Bool("globalChatEnabled");
        data["clientBadWordFilterEnabled"]=settings.Bool("clientBadWordFilterEnabled",true);
        return data;
    }
    private static GameplayRequest PrivacyRequest(JsonObject body)=>new(HttpMethod.Put,"/api/game/social/settings",body);

    void AddPrivacyControls(StackPanel list,SharedUi ui,double width){
        JsonNode Node(string id)=>catalog.Node(PanelDocument("Settings"),id)!;
        list.Children.Add(ui.Build(Node("ui179Body"),width,31));
        var settings=socialState.At("settings");
        void Row(string id,string text,Action action){
            var skin=Node(id);var button=Button(text,action);
            UiAudit.Mark(button,PanelDocument("Settings"),skin,"role");SharedUi.StyleButton(button,skin);button.Height=skin.Num("h",48);
            button.Margin=new Thickness(0,4,0,0);list.Children.Add(button);
        }
        if(settings==null){
            list.Children.Add(Label("Privacy settings are unavailable.",14,cream));
            Row("ui185Body","Refresh",async ()=>{await RefreshSocialStateAsync(true);if(panels.ContainsKey("Settings"))RenderSettings(privacy:true);});return;
        }
        var draft=PrivacyBody(settings);
        string Caption(string value)=>value switch{
            "friends_party_guild"=>"Friends, Party, or Guild","friends_party"=>"Friends or Party",
            "friends_party_guild_nearby"=>"Friends, Party, or Guild nearby","friends_and_guildmates"=>"Friends or Guildmates",
            "social_code_anyone"=>"Anyone by player name or Player ID",_=>EquipmentRequirements.Humanize(value)};
        foreach(var (key,title,_,choices) in privacyOptions){
            list.Children.Add(Label(title,13,cream));
            var values=choices.Split(' ');
            var picker=new Button{Tag=key,Height=36,Content=Caption(draft.Str(key))+"  \u25BE"};
            SharedUi.StyleButton(picker,Node("ui180Body"));UiAudit.Mark(picker,PanelDocument("Settings"),Node("ui180Body"),"role");
            picker.Margin=new Thickness(0,1,0,7);
            picker.Click+=(_,_)=>{
                var menu=new ContextMenu{PlacementTarget=picker};
                foreach(var value in values){
                    var option=new MenuItem{Header=Caption(value),IsChecked=value==draft.Str(key),Foreground=System.Windows.Media.Brushes.Black};
                    option.Click+=(_,_)=>{draft[key]=value;picker.Content=Caption(value)+"  \u25BE";};
                    menu.Items.Add(option);
                }
                menu.IsOpen=true;
            };
            list.Children.Add(picker);
        }
        foreach(var (key,title) in new[]{("globalChatEnabled","Global chat"),("clientBadWordFilterEnabled","Language filter")}){
            var toggle=new CheckBox{IsChecked=draft.Bool(key),Content=title,Foreground=cream,Margin=new Thickness(6,8,0,8)};
            toggle.Click+=(_,_)=>draft[key]=toggle.IsChecked==true;
            list.Children.Add(toggle);
        }
        Row("ui184Body","Save privacy settings",async ()=>{
            if(socialBusy)return;
            if(!JsonNode.DeepEquals(settings,socialState.At("settings"))){
                ShowInteractionNotice("Settings changed elsewhere. Review the latest values before saving.");RenderSettings(privacy:true);return;
            }
            list.IsEnabled=false;
            try{await MutateSocialAsync(PrivacyRequest(draft),"Safety");}
            finally{list.IsEnabled=true;}
        });
    }
}
