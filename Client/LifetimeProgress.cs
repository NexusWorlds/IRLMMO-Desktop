using System.Globalization;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

internal static class LifetimeProgress
{
    internal const string Path="/api/game/lifetime-progress";
    static readonly CultureInfo US=CultureInfo.GetCultureInfo("en-US");
    static string Number(long value)=>Math.Max(0,value).ToString("N0",US);
    internal static string Value(JsonNode stat){
        var n=Math.Max(0,stat.Long("value"));var count=Number(n);
        return stat.Str("unit").Trim().ToLowerInvariant() switch {
            "gold"=>count+" Gold","experience"=>count+" XP","items"=>count+" items",
            "seconds"=>n switch {
                >=86400=>$"{n/86400}d {n/3600%24}h {n/60%60}m",
                >=3600=>$"{n/3600}h {n/60%60}m",>=60=>$"{n/60}m",_=>$"{n}s"},
            _=>count};
    }
    internal static string Date(JsonNode data,string key,string prefix,string fallback="")=>
        DateTimeOffset.TryParse(data.Str(key),US,DateTimeStyles.AssumeUniversal,out var date)?
        prefix+date.LocalDateTime.ToString(key=="completedAt"?"MMM d, yyyy":"MMM d, yyyy h:mm tt",US):fallback;
    internal static string FieldText(JsonNode n,string key,string fallback)=>n.Str(key).Trim() is {Length:>0} s?s:fallback;
    internal static bool Hidden(JsonNode n)=>!n.Bool("isVisible",true)&&!n.Bool("isCompleted");
    internal static string Category(JsonNode row)=>FieldText(row,"category","General");
    internal static string Caption(JsonNode n)=>n.Bool("isCompleted")?Date(n,"completedAt","Completed ","Completed"):
        n.Rows("parts").Any()&&n.Long("targetValue")==1000?Math.Clamp(n.Int("progressPermille"),0,1000)/10+"%":
        Number(n.Long("currentValue"))+" / "+Number(Math.Max(1,n.Long("targetValue")));
    internal static JsonNode[] Rows(JsonNode? data,string key)=>data.Rows(key).Where(n=>!string.IsNullOrWhiteSpace(n.Str("key")))
        .OrderBy(n=>n.Int("displayOrder")).ThenBy(n=>n.Str("name"),StringComparer.Ordinal).ToArray();
}

public sealed partial class MainWindow
{
    const string ProgressDoc="Progress.editor.json";
    bool accountProgress,readingJournal;
    int progressRequest;
    string? journalPage;
    void OpenDungeonJournal(string? page=null){
        if(panels.TryGetValue("Progress",out var panel)){
            BringFront(panel);
            _=LoadProgress(true,true,page);
        }else OpenPanel("Progress",journal:true,focusPage:page);
    }
    async Task LoadProgress(bool first=false,bool journal=false,string? pageKey=null,string key="",bool titles=false){
        if(!panels.TryGetValue("Progress",out var panel)||worldLifetime==null)return;
        if(first){ResetBook(key,titles);bookJournal=journal;accountProgress=false;readingJournal=journal;journalPage=pageKey;}
        int request=++progressRequest;
        bool Current()=>request==progressRequest&&panels.GetValueOrDefault("Progress")==panel;
        DrawProgress(null,"Loading progress");
        try{
            var data=preview?new JsonObject():await api!.GetAsync(LifetimeProgress.Path+"?journal=true",worldLifetime.Token);
            if(!Current())return;
            if(!ProgressOwner(data))throw new InvalidOperationException("The selected adventurer has changed.");
            SyncBook(data);bookError="";
            if(readingJournal)DrawProgress(data);else DrawBook(data);
        }catch(Exception ex){
            if(Current())DrawProgress(null,ex is HttpRequestException or OperationCanceledException?"Offline progress":"Error progress",ex.Message);
        }
    }
    bool ProgressOwner(JsonNode data)=>data.Str("characterId",MyCharacterId)==MyCharacterId&&data.Str("userId",api?.UserId??"")== (api?.UserId??"");
    void DrawProgress(JsonNode? data,string? state=null,string error=""){
        var prefix=accountProgress?"account":"character";var title=accountProgress?"Account":"Character";
        var stats=LifetimeProgress.Rows(data,prefix+"Statistics");var awards=LifetimeProgress.Rows(data,prefix+"Achievements");
        if(state==null && readingJournal)state="Adventure Journal";
        string scene=state??(title+(stats.Length+awards.Length==0?" empty":" progress"));
        JsonNode List(string key)=>catalog.Document(ProgressDoc).Rows("nodes").Single(x=>x.Str("when")==key);
        var rootNode=List(scene);
        var list=rootNode.Rows("children").Single(n=>n.Str("binding")=="ui.list");
        var templates=list.Rows("children").ToDictionary(n=>n.Str("binding")[3..]);
        var ui=PanelUi("Progress",scene);
        void Tab(bool account){if(bookJournal){bookPage="numbers";bookScope=account?"account":"character";DrawBook(data!);return;}if(accountProgress==account&&!readingJournal)return;readingJournal=false;journalPage=null;accountProgress=account;DrawProgress(data);}
        ui.Actions["ui.returnBook"]=()=>{bookPage="goals";DrawBook(data!);};
        ui.Actions["ui.close"]=()=>ClosePanel("Progress");
        ui.Actions["ui.characterStats"]=()=>Tab(false);ui.Actions["ui.accountStats"]=()=>Tab(true);
        ui.Actions["ui.adventures"]=()=>{readingJournal=true;DrawProgress(data);};
        ui.Actions["ui.events"]=()=>{if(bookJournal)readingJournal=false;DrawProgress(data,"Event Journal");};
        ui.Actions["ui.about"]=()=>DrawProgress(data,"About progress");
        ui.Actions["ui.back"]=()=>{if(bookJournal)DrawBook(data!);else DrawProgress(data);};
        ui.Actions["ui.retry"]=ui.Actions["ui.refresh"]=()=>_=LoadProgress();
        if(error!="")ui.Values["ui.message"]=error;
        ui.Values["ui.statisticsNote"]="Character totals belong to one adventurer. Account totals include all your adventurers. Refreshing never counts an event twice.";
        ui.Values["ui.timeNote"]="Time Played counts while you're signed in with a selected character and the game is visible. Idle lock-screen/background messaging time is excluded.";
        ui.Values["ui.awardsNote"]="Some achievements are recognition-only and do not mint Gold, XP, or items. Others send rewards to Mail. Account rewards go to the adventurer who unlocks them.";
        var rows=new List<JsonNode>();
        if(data!=null&&(state is null or "Event Journal" or "Adventure Journal")){
            var visible=awards.Count(n=>!LifetimeProgress.Hidden(n));var earned=awards.Count(n=>n.Bool("isCompleted"));
            ui.Values["ui.owner"]=accountProgress?"Account":LifetimeProgress.FieldText(data,"characterName","Adventurer");
            ui.Values["ui.total"]=$"{earned} of {visible} achievements completed";
            ui.Values["ui.statHeading"]=title+" Lifetime Statistics";ui.Values["ui.achievementHeading"]=title+" Achievements";
            ui.Values["ui.synced"]=LifetimeProgress.Date(data,"refreshedAt","Last updated ");
            var empty=List(title+" empty").Rows("children").Single(n=>n.Str("binding")=="ui.list").Rows("children");
            void Add(string role,double? fill=null,params (string key,string text)[] text){
                var row=(templates.GetValueOrDefault(role)??empty.Single(n=>n.Str("binding")=="ui."+role)).DeepClone();
                var scope=ui;
                if(text.Length>0){
                    scope=PanelUi("Progress",scene);ui.RowScopes[row]=scope;
                    foreach(var (k,v) in text)scope.Values["ui."+k]=v;
                    if(role is "completed" or "achievements"){
                        var key=scope.Values["ui.awardIcon"];
                        scope.Images["ui.awardIcon"]=(key.StartsWith("achievement.") || key==""?null:catalog.Graphic("Inventory.editor.json",key))
                            ??catalog.Graphic("WorldHud.editor.json","ic_achievement_unlock")??catalog.Art("ic_achievement_unlock");
                    }
                }
                if(fill!=null){
                    var bar=row.Rows("children").SelectMany(n=>n.Rows("children")).First(n=>n.Str("binding") is "ui.overallFill" or "ui.progressFill");
                    bar["wp"]=Math.Clamp(fill.Value,0,1)*100;
                    if(fill<=0)scope.Hidden.Add(bar.Str("id"));
                }
                MeasureProgressRow(row,scope,list);
                rows.Add(row);
            }
            if(scene=="Adventure Journal"){
                Add("returnBook");Add("scope");Add("events");
                var books=data.Rows("adventureJournal")
                    .Where(x=>journalPage==null||x.Str("id").StartsWith(journalPage,StringComparison.Ordinal))
                    .Where(x=>!string.IsNullOrWhiteSpace(x.Str("id"))&&!string.IsNullOrWhiteSpace(x.Str("passage")))
                    .DistinctBy(x=>x.Str("id")).GroupBy(x=>x.Str("book")).ToArray();
                if(books.Length==0)Add("noStories");
                foreach(var book in books){
                    Add("volume",null,("book",book.Key));
                    foreach(var page in book.OrderBy(x=>x.Int("order")))
                        Add("page",null,("chapter",page.Int("order")+"  ·  "+page.Str("title")),
                            ("source",page.Str("source")),("passage",page.Str("passage")));
                }
                Add("refresh");
            }else if(scene=="Event Journal"){
                Add("returnBook");Add("back");
                var entries=stats.Where(s=>s.Str("key").StartsWith("event.")).GroupBy(s=>s.Str("key")[..s.Str("key").LastIndexOf('.')]).ToArray();
                if(entries.Length==0)Add("noEvents");
                foreach(var group in entries){
                    JsonNode? Field(string key)=>group.FirstOrDefault(x=>x.Str("key").EndsWith("."+key,StringComparison.Ordinal));
                    string[] metrics=["spirit","pieces","gifts","goal"];
                    string Metric(string key)=>key switch{"goal"=>"Community "+Field(key).Long("value")+"%","pieces"=>Field(key).Long("value")+" decorations",
                        "spirit"=>Field(key).Long("value")+" Spirit",_=>Field(key).Long("value")+" gifts"};
                    var places=new[]{"rank","guild"}.Select(Field).OfType<JsonNode>().Select(x=>x.Str("name")+" #"+x.Long("value"));
                    Add("memory",null,("edition",group.First().Str("category").Split(" • ",2).Last()),("honor",Field("spirit").Str("name").Split(" • ").Last()),
                        ("deeds",string.Join("   •   ",metrics.Where(k=>Field(k)!=null).Select(Metric))),("places",string.Join("   •   ",places)));
                }
            }else{
            stats=stats.Where(x=>!x.Str("key").StartsWith("event.")).ToArray();
            bool statDone=false,awardDone=false;
            foreach(string role in templates.Keys)switch(role){
                case "statistics":case "category":case "noStats":
                    if(statDone)break;statDone=true;
                    if(stats.Length==0)Add("noStats");
                    foreach(var group in stats.GroupBy(LifetimeProgress.Category)){
                        Add("category",null,("category",group.Key));
                        foreach(var n in group)Add("statistics",null,("statRow",LifetimeProgress.FieldText(n,"name","Lifetime Statistic")),
                            ("statDetail",n.Str("description").Trim()),("value",LifetimeProgress.Value(n)));
                    }break;
                case "achievementGroup":case "completed":case "achievements":case "hidden":case "noAchievements":
                    if(awardDone)break;awardDone=true;
                    if(awards.Length==0)Add("noAchievements");
                    foreach(var group in awards.GroupBy(n=>LifetimeProgress.Hidden(n)?"Hidden":LifetimeProgress.Category(n))){
                        Add("achievementGroup",null,("achievementGroup",group.Key));
                        foreach(var n in group){
                            if(LifetimeProgress.Hidden(n)){Add("hidden",null,("achievement","Hidden achievement"),("description","Discover this achievement by playing."));continue;}
                            bool done=n.Bool("isCompleted");
                            Add(done?"completed":"achievements",done?1:n.Int("progressPermille")/1000d,
                                ("achievement",LifetimeProgress.FieldText(n,"name","Achievement")),("description",n.Str("description").Trim()),("caption",LifetimeProgress.Caption(n)),("awardIcon",n.Str("iconKey")));
                        }
                    }break;
                case "synced" when ui.Values["ui.synced"]=="":break;
                case "summary":Add(role,(double)earned/Math.Max(1,visible));break;
                default:Add(role);break;
            }
            }
        }else rows.AddRange(templates.Values);
        ui.Collections["ui.list"]=()=>rows;
        ShowSharedPanel("Progress",ui,rootNode.Str("id"));
    }

    void MeasureProgressRow(JsonNode row,SharedUi ui,JsonNode list){
        var size=PanelBox("Progress");
        var width=ui.Box(list,size.Width,size.Height)!.Value.Width;
        var cells=row.Rows("children").ToArray();
        foreach(var cell in cells.Where(n=>n.Str("kind")=="Text")){
            if(!ui.Values.TryGetValue(cell.Str("binding"),out var value))continue;
            var box=ui.Box(cell,width,row.Num("h"))!.Value;
            var label=SharedUi.Text(cell,value);label.Measure(new Size(box.Width,double.PositiveInfinity));
            var extra=Math.Ceiling(label.DesiredSize.Height)-box.Height;
            if(extra<=0)continue;
            cell["h"]=box.Height+extra;row["h"]=row.Num("h")+extra;
            foreach(var later in cells.Where(n=>n.Num("y")>=box.Bottom))later["y"]=later.Num("y")+extra;
        }
    }
}
