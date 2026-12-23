using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

internal static class CosmeticDisplay
{
    static readonly string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO.Desktop","cosmetics.json");
    internal static int Mode;
    internal static bool HideOthers;
    static CosmeticDisplay(){
        try{
            if(File.Exists(path)){
                var prefs=JsonNode.Parse(File.ReadAllText(path));
                Mode=Math.Clamp(prefs.Int("mode"),0,3);
                HideOthers=prefs.Bool("hideOthers");
            }
        }catch(Exception){Mode=0;HideOthers=false;}
    }
    internal static void Save(){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path,new JsonObject{["mode"]=Mode,["hideOthers"]=HideOthers}.ToJsonString());
    }
    internal static int Budget(bool remote,bool combat)=>Mode==3 || remote&&HideOthers?0:Mode==2 || Mode==1&&combat?1:18;
}

public sealed partial class MainWindow
{
    static JsonNode[][] StudioGroups(JsonNode? source,string owner,string? item)
    {
        if(source.Int("version")!=1 || string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(source.Str("revision")) ||
            !source.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase) || source.Str("inventoryItemId")!=(item??""))return [];
        var rows=source.Rows("choices").Take(500).Where(c=>
            (item==null?c.Str("operation") is "remove" or "equip" or "clear":c.Str("operation")=="apply") &&
            new[]{"id","name","targetId","targetName"}.All(k=>!string.IsNullOrWhiteSpace(c.Str(k))) &&
            c.At("effectiveAppearance") is JsonObject).ToArray();
        return rows.DistinctBy(c=>c.Str("id")).Count()!=rows.Length?[]:rows.GroupBy(c=>c.Str("targetId")).Select(g=>g.ToArray()).ToArray();
    }
    private void ShowStudio(JsonNode? source,string owner,string? item,JsonNode original)
    {
        const string panel="Appearance";
        if(!panels.ContainsKey(panel))OpenPanel(panel);
        var groups=StudioGroups(source,owner,item);
        int slot=0,index=0;
        bool confirm=false;
        void Display(){
            var group=groups.ElementAtOrDefault(slot)??[];
            var row=group.ElementAtOrDefault(index);
            var ui=PanelUi(panel,"Appearance studio");
            var v=ui.Values;
            v["ui.heading"]=item==null?"Appearance studio":"Weapon coating";
            ui.Actions["ui.close"]=()=>ClosePanel(panel);
            bool missingPreview=false;
            var petKey=row.Str("petVisualAssetKey");
            if(petKey!=""){
                var pet=new GalleryActor();
                var asset=pet.Sprites.GalleryEntries.FirstOrDefault(e=>e.Str("visualAssetKey")==petKey &&
                    e.Str("avatarCategory",e.Str("actorKind")=="companion"?"pet":"enemy")=="pet");
                if(asset==null){missingPreview=true;pet.Sprites.Dispose();}
                else {
                    asset["actorEffect"]=row.At("effectiveAppearance").At("actorEffect")?.DeepClone();
                    pet.Play(asset,"idle");
                    pet.Unloaded+=(_,_)=>pet.Sprites.Dispose();
                    ui.Factories["styleRoom_preview"]=(_,_)=>pet;
                }
            }else ui.Factories["styleRoom_preview"]=(w,h)=>new AnimatedAvatar(row.At("effectiveAppearance")??original,"equipment");
            v["ui.slot"]=row==null?"Current appearance":$"{row.Str("targetName")}   {slot+1}/{groups.Length}";
            v["ui.choice"]=row==null?"No available choices":$"{row.Str("name")}   {index+1}/{group.Length}";
            v["ui.bonus"]=row==null?"Display settings are local to this device.":(row.Str("bonusLabel","Cosmetic")+"   "+row.Str("durationLabel")).Trim();
            string verb=row.Str("operation");
            string active=row.Str("activeName");
            string expires=row.Str("expiresAtUtc");
            long? Left()=>expires==""?null:DateTimeOffset.TryParse(expires,out var time)?time.ToUnixTimeSeconds()-DateTimeOffset.UtcNow.ToUnixTimeSeconds():0L;
            bool Enabled()=>!missingPreview && row.Bool("enabled") && Left() is not <=0;
            string Warning(){
                if(missingPreview)return "This preview requires updated artwork.";
                if(row==null)return source==null?"Collection requires server support.":"No eligible targets.";
                if(Left() is <=0)return "Expired. Reopen to refresh.";
                if(!row.Bool("enabled"))return row.Str("reason","Unavailable");
                if(active=="")return row.Str("durationLabel","Preview only");
                return (verb is "remove" or "clear"?"Removes ":"Replaces ")+active+(Left() is long s?$"   {s/60}m {s%60}s":"");
            }
            v["ui.warning"]=Warning();
            void Move(bool target,int delta){
                if(group.Length==0)return;
                if(target){slot=(slot+groups.Length+delta)%groups.Length;index=0;}
                else index=(index+group.Length+delta)%group.Length;
                confirm=false;Display();
            }
            ui.Actions["ui.prev0"]=()=>Move(true,-1);ui.Actions["ui.next0"]=()=>Move(true,1);
            ui.Actions["ui.prev1"]=()=>Move(false,-1);ui.Actions["ui.next1"]=()=>Move(false,1);
            v["ui.apply"]=row==null?"Unavailable":confirm?"Confirm "+verb:char.ToUpperInvariant(verb[0])+verb[1..];
            if(!Enabled())ui.Disabled.Add("ui.apply");
            ui.Actions["ui.apply"]=()=>{
                if(!Enabled() || gameplayBusy)return;
                if(!confirm){confirm=true;Display();return;}
                if(preview || !owner.Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase)){
                    ShowInteractionNotice("Preview only. No changes sent.");return;
                }
                var payload=new JsonObject{["characterId"]=owner,["choiceId"]=row.Str("id"),["expectedRevision"]=source.Str("revision"),["clientActionId"]=Guid.NewGuid().ToString()};
                if(item!=null)payload["inventoryItemId"]=item;
                ClosePanel(panel);
                _=RunGameplayAsync(()=>new GameplayRequest(HttpMethod.Post,"/api/game/world/appearance/select",payload),completed:result=>{
                    if(!result.Bool("success")||!result.Str("characterId").Equals(owner,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Appearance change unconfirmed. Refreshing from the server.");
                });
            };
            v["ui.quality"]=new[]{"Effects full","Reduce in combat","Effects reduced","Effects off"}[CosmeticDisplay.Mode];
            v["ui.remote"]=CosmeticDisplay.HideOthers?"Others hidden":"Others shown";
            void Save(){
                if(!preview)try{CosmeticDisplay.Save();}catch(Exception){ShowInteractionNotice("Display settings are temporary for this session.");}
                Display();
            }
            ui.Actions["ui.quality"]=()=>{CosmeticDisplay.Mode=(CosmeticDisplay.Mode+1)%4;Save();};
            ui.Actions["ui.remote"]=()=>{CosmeticDisplay.HideOthers=!CosmeticDisplay.HideOthers;Save();};
            ShowSharedPanel(panel,ui);
            if(expires!="" && ui.Elements["styleRoom_warning"] is TextBlock warning){
                var timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
                timer.Tick+=(_,_)=>{
                    warning.Text=Warning();
                    if(Left() is <=0){ui.Elements["styleRoom_apply"].IsEnabled=false;timer.Stop();}
                };
                warning.Unloaded+=(_,_)=>timer.Stop();timer.Start();
            }
        }
        Display();
    }
}
