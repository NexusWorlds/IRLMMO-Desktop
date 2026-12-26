using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal readonly record struct PlateInfo(string Tag,string Title)
{
    public static readonly PlateInfo Empty=new("","");
    public string Caption(string name)=>Tag==""?name:$"{name} [{Tag}]";
}

// Scoped to one selected character and its world lifetime. Only rendered player IDs enter the batch.
internal sealed class NameplateDirectory
{
    const string Route="/api/game/player-nameplates";
    readonly string owner;
    readonly GameApi? api;
    readonly CancellationToken lifetime;
    readonly string? localFile;
    readonly Dictionary<string,(PlateInfo Details,long Until)> cache=new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> waiting=new(StringComparer.OrdinalIgnoreCase);
    bool busy;
    int revision;
    public bool ShowName {get;private set;}=true;
    public bool ShowTitle {get;private set;}=true;
    public bool ShowTag {get;private set;}=true;
    public NameplateDirectory(string character,GameApi? connection,CancellationToken token){
        owner=character;api=connection;lifetime=token;
        if(api!=null&&Guid.TryParse(owner,out var id)){
            localFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO","Desktop",$"hide-my-name-{id:N}");
            ShowName=!File.Exists(localFile);
        }
    }
    public void Local(bool value){
        if(localFile!=null){
            Directory.CreateDirectory(Path.GetDirectoryName(localFile)!);
            if(value)File.Delete(localFile);else File.WriteAllText(localFile,"1");
        }
        ShowName=value;
    }
    public bool Visible(string? player)=>player!=""||ShowName;
    public PlateInfo Get(string? player){
        if(player==null)return PlateInfo.Empty;
        if(api==null)return player==""?new(ShowTag?"LK":"",ShowTitle?"Silver Hunter":""):
            player=="preview-visitor"?new("AI","Trailblazer"):PlateInfo.Empty;
        var id=player==""?owner:player;
        var found=cache.TryGetValue(id,out var entry);
        if(!found||entry.Until<=Environment.TickCount64){
            if(!lifetime.IsCancellationRequested&&Guid.TryParse(id,out _)&&waiting.Add(id)&&!busy)_=Flush();
        }
        return found?entry.Details:PlateInfo.Empty;
    }
    public void Invalidate(){
        revision++;
        cache.Remove(owner);
    }
    async Task Flush(){
        busy=true;
        try {
            while(waiting.Count!=0){
                await Task.Delay(120,lifetime);
                var ids=waiting.Take(128).ToArray();
                foreach(var id in ids){
                    waiting.Remove(id);
                    cache[id]=(cache.TryGetValue(id,out var row)?row.Details:PlateInfo.Empty,Environment.TickCount64+15000);
                }
                var ticket=revision;
                try {
                    var result=await api!.PostAsync(Route,new{expectedCharacterId=owner,players=ids},lifetime);
                    if(ticket==revision)Apply(result);
                }catch(Exception) when(!lifetime.IsCancellationRequested){ /* Retry on next expiry, retain names. */ }
            }
        }catch(OperationCanceledException)when(lifetime.IsCancellationRequested){}
        finally{busy=false;}
    }
    void Apply(JsonNode result){
        if(!owner.Equals(result.Str("characterId"),StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        ShowTitle=result.Bool("showTitle");ShowTag=result.Bool("showTag");
        foreach(var row in result.Rows("players"))
            cache[row.Str("characterId")]=(new(row.Str("tag"),row.Str("title")),Environment.TickCount64+15000);
        if(cache.Count>512)
            foreach(var id in cache.Where(x=>x.Value.Until<Environment.TickCount64).Select(x=>x.Key).ToArray())cache.Remove(id);
    }
    public async Task Options(string? setting=null,bool? enabled=null){
        if(api==null){
            if(setting=="showTitle")ShowTitle=enabled==true;
            if(setting=="showTag")ShowTag=enabled==true;
            return;
        }
        var result=await api.PostAsync(Route,new{expectedCharacterId=owner,players=Array.Empty<string>(),setting,enabled},lifetime);
        revision++;
        Apply(result);
    }
}

public sealed partial class MainWindow
{
    void AddNameplateSettings(StackPanel list,WindowForm form){
        if(map?.Plates is not {} dir)return;
        string Caption(string key)=>form.Part(key).Str("text");
        list.Children.Add(form.Text("plateHeading",Caption("plateHeading")));
        CheckBox Toggle(string key){
            var node=form.Part(key);
            var control=form.Bind(new CheckBox {
                Content=Caption(key),
                Background=UiCatalog.Brush(node,"fill","#463421"),
                Foreground=UiCatalog.Brush(node,"ink","#FFF0C9"),
                BorderBrush=UiCatalog.Brush(node,"stroke","#BE8F43"),
                BorderThickness=new Thickness(node.Num("line",1)),
                FontSize=node.Num("font",14),
                FontWeight=node.Bool("bold")?FontWeights.Bold:FontWeights.Normal,
                HorizontalAlignment=HorizontalAlignment.Stretch,
                Cursor=System.Windows.Input.Cursors.Hand
            },key);
            control.Resources["SwitchCorners"]=new CornerRadius(node.Num("radius",10));
            list.Children.Add(control);
            return control;
        }
        var own=Toggle("showName");var title=Toggle("showTitle");var tag=Toggle("showTag");
        var info=form.Text("plateInfo",Caption("plateInfo"));list.Children.Add(info);
        list.Children.Add(form.Text("lightHeading",Caption("lightHeading")));
        foreach(var key in new[]{"brightNight","softLight","steadyLight","carryLight","autoLight"}){
            var lamp=Toggle(key);
            lamp.IsChecked=WorldLight.Enabled(key);
            lamp.Click+=(_,_)=>{
                try{WorldLight.Toggle(key,!preview);map?.InvalidateVisual();}
                catch(Exception){info.Text="Lighting changed for this session only.";}
            };
        }
        own.IsChecked=dir.ShowName;
        own.Click+=(_,_)=>{
            try{dir.Local(own.IsChecked==true);map?.InvalidateVisual();}
            catch(Exception){own.IsChecked=dir.ShowName;info.Text="Could not save the local display setting.";}
        };
        async Task Update(string? key=null,bool? value=null){
            title.IsEnabled=tag.IsEnabled=false;
            info.Text=Caption("plateInfo");
            try{
                await dir.Options(key,value);
                title.IsEnabled=tag.IsEnabled=true;
                map?.InvalidateVisual();
            }catch(Exception){info.Text="Unable to sync. Server 803 is required. Click here to retry.";}
            title.IsChecked=dir.ShowTitle;tag.IsChecked=dir.ShowTag;
        }
        title.Click+=async(_,_)=>await Update("showTitle",title.IsChecked);
        tag.Click+=async(_,_)=>await Update("showTag",tag.IsChecked);
        info.MouseLeftButtonUp+=async(_,_)=>{if(!title.IsEnabled)await Update();};
        _=Update();
    }
}
