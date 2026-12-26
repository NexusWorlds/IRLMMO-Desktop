using System.IO;
using System.Text.Json.Nodes;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal static class AchievementBook
{
    public const string Path="/api/game/achievement-shelf";
    public static readonly string[] Filters=["All goals","In progress","Almost done","Earned","Unearned","With rewards","Title rewards","Linked goals"];
    public static string Section(JsonNode a)=>LifetimeProgress.Category(a) switch{
        "Dungeons"=>"Dungeons & Raids","Quests"=>"Quests & Stories","Gathering" or "Crafting"=>"Gathering & Crafting",
        "Auction House" or "Economy" or "Mail" or "Trade"=>"Trade & Economy",
        "Social" when a.Str("statisticKey").StartsWith("stat.trade.")=>"Trade & Economy",
        "Social" or "Guild"=>"Social & Guilds","Housing" or "Village"=>"Homes & Villages",
        "Frostlight"=>"Festivals",var other=>other};
    public static string Prize(JsonNode a)=>a.Str("prize",Reward(a)==""?"":"Title · "+Reward(a));
    public static string Reward(JsonNode a)=>a.At("titleReward")!=null?a.Str("titleReward"):a.Str("description").Split(" · Title: ",2).ElementAtOrDefault(1)?.Trim()??"";
    public static IEnumerable<JsonNode> Visible(JsonNode data)=>
        LifetimeProgress.Rows(data,"characterAchievements").Concat(LifetimeProgress.Rows(data,"accountAchievements"))
        .Where(a=>!LifetimeProgress.Hidden(a)).OrderBy(a=>a.Int("displayOrder")).ThenBy(a=>a.Str("name"));
    public static JsonNode[] Pins(JsonNode data){
        var goals=Visible(data).Where(a=>!a.Bool("isCompleted")).ToLookup(a=>a.Str("key"));
        return (data.At("achievementShelf").At("pins") as JsonArray??new JsonArray()).OfType<JsonValue>().Select(k=>k.ToString()).Distinct()
            .Select(k=>goals[k].FirstOrDefault()).OfType<JsonNode>().Take(3).ToArray();
    }
    public static bool Match(JsonNode a,string scope,string query,string filter){
        if(LifetimeProgress.Hidden(a)||scope!=""&&a.Str("scopeType","character")!=scope)return false;
        if(query!=""&&!new[]{a.Str("name"),a.Str("description").Split(" · Title: ",2)[0],Prize(a),a.Str("category"),Section(a)}
            .Any(t=>t.Contains(query,StringComparison.OrdinalIgnoreCase)))return false;
        var done=a.Bool("isCompleted");
        return filter switch{
            "In progress"=>!done&&a.Long("currentValue")>0,"Almost done"=>!done&&a.Int("progressPermille")>=750,
            "Earned"=>done,"Unearned"=>!done,"With rewards"=>Prize(a)!="","Linked goals"=>a.Rows("linked").Any(),"Title rewards"=>Reward(a)!="",_=>true};
    }
}

public sealed partial class MainWindow
{
    JsonNode[] pinnedGoals=[];
    string bookPage="goals", bookFilter=AchievementBook.Filters[0], bookQuery="", bookGroup="", bookFocus="", bookError="";
    string bookScope="", sheetTitle="";
    long shelfRevision=-1;
    bool bookChoosing,bookReplacing,bookBusy,bookJournal;
    int titlePage=-1;
    double previousY;
    readonly Stack<(string Key,double Y)> bookParents=new();
    static string ScopePath=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO","Desktop","goal-scope.txt");
    void RememberScope(string value){
        bookScope=value;
        if(!preview)try{Directory.CreateDirectory(Path.GetDirectoryName(ScopePath)!);File.WriteAllText(ScopePath,value);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void ResetBook(string key="",bool titles=false){
        bookParents.Clear();bookFocus=key;bookPage=titles?"titles":"goals";bookFilter=AchievementBook.Filters[0];
        bookGroup=bookQuery=bookError="";bookReplacing=bookChoosing=bookJournal=false;previousY=0;
        if(!preview)try{var s=File.ReadAllText(ScopePath);if(s is "account" or "character" or "")bookScope=s;}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void BrowseGoal(string key="",bool titles=false){
        if(panels.TryGetValue("Progress",out var pane)){
            BringFront(pane);_=LoadProgress(true,false,null,key,titles);
        }else OpenPanel("Progress",goal:key,titles:titles);
    }
    void RefreshSheetTitle(JsonNode? shelf){
        if(shelf==null||shelf.Str("characterId")!=MyCharacterId||shelf.Long("revision")<shelfRevision)return;
        shelfRevision=shelf.Long("revision");
        var name=shelf.Str("selected");
        if(name==sheetTitle)return;
        sheetTitle=name;
        if(titlePage==0&&panels.ContainsKey("Character")&&panelData.TryGetValue("Character",out var characterData))
            RenderCharacter(characterData,0,false);
    }
    async Task LoadSheetTitle(){
        if(preview||api==null||worldLifetime==null)return;
        var generation=worldGeneration;
        try{
            var value=await api.GetAsync(AchievementBook.Path,worldLifetime.Token);
            if(generation==worldGeneration)RefreshSheetTitle(value);
        }catch(Exception){/* Keep the last confirmed selection. The picker exposes retry. */}
    }
    void SyncBook(JsonNode data){
        var shelf=data.At("achievementShelf");
        if(shelf==null||shelf.Str("characterId")!=MyCharacterId||shelf.Long("revision")<shelfRevision)return;
        RefreshSheetTitle(shelf);
        pinnedGoals=AchievementBook.Pins(data);
        RenderTracker();
    }
    async Task ChangeGoal(JsonNode data,string action,string key,string replace=""){
        if(bookBusy||api==null||!panels.TryGetValue("Progress",out var panel))return;
        bookBusy=true;
        var request=progressRequest;
        bool Current()=>request==progressRequest&&panels.GetValueOrDefault("Progress")==panel;
        try{
            var result=await api.PostAsync(AchievementBook.Path,new{expectedCharacterId=data.Str("characterId"),
                revision=data.At("achievementShelf").Long("revision"),action,key,replace});
            if(!Current())return;
            if(result.Str("characterId")!=data.Str("characterId")||!ProgressOwner(data))throw new InvalidOperationException();
            if(action=="title")map?.Plates?.Invalidate();
            data["achievementShelf"]=result.DeepClone();
            SyncBook(data);bookReplacing=false;bookError="";
            if(action=="title"&&bookPage=="titles")ClosePanel("Progress");else DrawBook(data);
        }catch(Exception){if(Current()){bookError="Could not save. Refresh and try again.";DrawBook(data);}}
        finally{bookBusy=false;}
    }

    void DrawBook(JsonNode data,double restore=0){
        const string scene="Achievements";
        readingJournal=bookJournal=false;
        var rootNode=catalog.Node(ProgressDoc,"awardBook")!;
        var list=rootNode.Rows("children").Single(x=>x.Str("binding")=="ui.list");
        var slots=list.Rows("children").ToDictionary(n=>n.Str("binding")[3..]);
        var ui=PanelUi("Progress",scene);
        var rows=new List<JsonNode>();
        var all=AchievementBook.Visible(data).ToArray();
        var pins=AchievementBook.Pins(data);
        var shelf=data.At("achievementShelf");
        var selected=shelf.Str("selected");
        var focus=all.FirstOrDefault(a=>a.Str("key")==bookFocus);
        var host=panelHosts["Progress"];
        ScrollViewer? Scroll()=>TutorialParts(host).OfType<ScrollViewer>().FirstOrDefault();
        void Draw(double y=0){bookError="";DrawBook(data,y);}
        void Add(string role,Action<SharedUi> bind,double? fill=null){
            var node=slots[role].DeepClone();
            var scope=PanelUi("Progress",scene);
            ui.RowScopes[node]=scope;
            bind(scope);
            if(fill.HasValue){
                var bar=node.Rows("children").SelectMany(x=>x.Rows("children")).Single(x=>x.Str("binding").EndsWith("MeterFill"));
                bar["wp"]=100*Math.Clamp(fill.Value,0,1);
                if(fill<=0)scope.Hidden.Add(bar.Str("id"));
            }
            MeasureProgressRow(node,scope,list);
            rows.Add(node);
        }
        void Line(string role,string value,Action? action=null,bool active=false)=>Add(role,s=>{
            s.Values["ui."+role]=value;if(action!=null)s.Actions["ui."+role]=action;if(active)s.Selected.Add("ui."+role);
        });
        void Section(string value)=>Line("section",value);
        void Hint(string value)=>Line("hint",value);
        void Back(Action click)=>Line("goBack","‹  Back",click);
        void Goal(JsonNode a,bool open=true)=>Add("goal",s=>{
            s.Values["ui.goalName"]=a.Str("name");
            s.Values["ui.goalText"]=a.Str("description").Split(" · Title: ",2)[0];
            var prize=open?AchievementBook.Prize(a):"";
            s.Values["ui.goalInfo"]=(a.Str("scopeType")=="account"?"Account":"Character")+"   ·   "+LifetimeProgress.Caption(a)
                +(prize==""?"":"   ·   "+prize)+(pins.Contains(a)?"   ·   Tracking":"");
            if(open)s.Actions["ui.goal"]=()=>{previousY=Scroll()?.VerticalOffset??0;bookFocus=a.Str("key");Draw();};
        },a.Bool("isCompleted")?1:a.Int("progressPermille")/1000d);
        void Journal(bool events){
            bookJournal=true;readingJournal=!events;journalPage=null;accountProgress=false;
            DrawProgress(data,events?"Event Journal":"Adventure Journal");
        }
        void Tabs(){
            Add("tabs",s=>{
                s.Selected.Add("ui."+bookPage);
                s.Actions["ui.goals"]=()=>{bookPage="goals";Draw();};
                s.Actions["ui.numbers"]=()=>{bookPage="numbers";Draw();};
                s.Actions["ui.stories"]=()=>Journal(false);
            });
            Add("owners",s=>{
                foreach(var (id,owner) in new[]{("allOwners",""),("hero","character"),("realm","account")}){
                    if(owner==bookScope)s.Selected.Add("ui."+id);
                    s.Actions["ui."+id]=()=>{RememberScope(owner);bookGroup="";Draw();};
                }
            });
        }
        ui.Actions["ui.close"]=()=>ClosePanel("Progress");
        ui.Values["ui.heading"]=bookPage switch{"titles"=>"Character titles","numbers"=>"Statistics",_=>"Achievements"};
        if(bookError!="")Hint(bookError);
        if(bookFocus!=""&&focus==null){bookFocus="";bookReplacing=false;Hint("That achievement is unavailable.");}
        if(bookPage=="titles"){
            Section(data.Str("characterName","Adventurer"));
            if(shelf==null)Hint("Title selection needs Server 800. Refresh after updating.");
            else{
                void Pick(string key,bool current){if(current)ClosePanel("Progress");else _=ChangeGoal(data,"title",key);}
                Line("pickTitle",selected==""?"✓  No title":"No title",()=>Pick("",selected==""),selected=="");
                if(!shelf.Rows("titles").Any())Hint("Earn a title by completing an achievement with a title reward.");
                foreach(var t in shelf.Rows("titles")){
                    bool current=selected==t.Str("name");
                    var source=all.FirstOrDefault(g=>g.Str("key")==t.Str("key"));
                    Line("pickTitle",(current?"✓  ":"")+t.Str("name")+(source==null?"":"\n"+source.Str("name")),
                        ()=>Pick(t.Str("key"),current),current);
                }
            }
            Line("discover","Find title rewards",()=>{ResetBook();bookScope="";bookFilter="Title rewards";Draw();});
        }else if(focus!=null){
            Back(()=>{if(bookReplacing){bookReplacing=false;Draw();}else if(bookParents.TryPop(out var parent)){bookFocus=parent.Key;Draw(parent.Y);}else{bookFocus="";Draw(previousY);}});
            Section(AchievementBook.Section(focus));Goal(focus,false);
            if(AchievementBook.Prize(focus) is {Length:>0} prize)Line("prize",prize);
            if(focus.Str("delivery") is {Length:>0} delivery)Hint(delivery);
            if(shelf==null)Hint("Tracking and title selection need Server 800.");
            else if(bookReplacing){
                Section("Replace a tracked goal");
                foreach(var old in pins)Line("pickTitle",old.Str("name"),()=>_=ChangeGoal(data,"pin",bookFocus,old.Str("key")));
            }else if(!focus.Bool("isCompleted")){
                bool tracked=pins.Contains(focus);
                Line("pin",tracked?"Stop tracking":pins.Length>=3?"Replace a tracked goal":$"Track  ·  {pins.Length} / 3",()=>{
                    if(!tracked&&pins.Length>=3){bookReplacing=true;Draw();}
                    else _=ChangeGoal(data,tracked?"unpin":"pin",bookFocus);
                });
            }else if(shelf.Rows("titles").FirstOrDefault(t=>t.Str("key")==bookFocus) is {} title){
                if(selected==title.Str("name"))Hint("Equipped · "+selected);
                else Line("equip","Equip "+title.Str("name"),()=>_=ChangeGoal(data,"title",bookFocus));
            }
            if(!bookReplacing){
                void Checklist(string field){
                    var keys=focus.Rows(field).Select(n=>n.Str("key")).Distinct().ToArray();
                    if(keys.Length==0)return;
                    var children=keys.Select(k=>all.FirstOrDefault(a=>a.Str("key")==k &&
                        a.Str("scopeType","character")==focus.Str("scopeType","character"))).OfType<JsonNode>().ToList();
                    if(children.Count!=keys.Length){Hint("Some goals are unavailable.");return;}
                    int needed=focus.Int("needed"), left=Math.Max(0,needed-children.Count(n=>n.Bool("isCompleted")));
                    Line("conditions",field=="gates"?"Required first":$"Complete {needed} of {keys.Length}  ·  "+(left==0?"Done":$"{left} more"));
                    foreach(var child in children.OrderBy(c=>c.Bool("isCompleted"))){
                        bool done=child.Bool("isCompleted");
                        Line("linkedGoal",done?"✓  "+child.Str("name"):child.Str("name")+"   ·   "+LifetimeProgress.Caption(child)+"   ›",()=>{
                            var key=child.Str("key");
                            if(key==bookFocus||bookParents.Any(p=>p.Key==key))return;
                            bookParents.Push((bookFocus,Scroll()?.VerticalOffset??0));bookFocus=key;Draw();
                        },done);
                    }
                }
                Checklist("gates");
                if(focus.Rows("parts").Any()){
                    Line("conditions",focus.Str("statMatch")=="OR"?"Complete any one":"Complete all");
                    foreach(var p in focus.Rows("parts"))Line("component",p.Str("text"));
                }
                Checklist("linked");
            }
        }else if(bookPage=="numbers"){
            Tabs();
            foreach(string owner in new[]{"character","account"}.Where(v=>bookScope==""||v==bookScope)){
                Section(owner=="account"?"Account totals":"Character totals");
                var stats=LifetimeProgress.Rows(data,owner+"Statistics").Where(x=>!x.Str("key").StartsWith("event.")).ToList();
                if(stats.Count==0)Hint("No statistics yet.");
                foreach(var group in stats.GroupBy(LifetimeProgress.Category)){
                    Line("category",group.Key);
                    foreach(var item in group)Add("statistics",s=>{
                        s.Values["ui.statRow"]=item.Str("name");s.Values["ui.statDetail"]=item.Str("description");s.Values["ui.value"]=LifetimeProgress.Value(item);
                    });
                }
            }
        }else if(bookChoosing){
            Back(()=>{bookChoosing=false;Draw();});Section("Show goals");
            foreach(var f in AchievementBook.Filters)Line("pickTitle",f=="Almost done"?"Almost done · 75%+":f,
                ()=>{bookChoosing=false;bookFilter=f;bookGroup="";Draw();},f==bookFilter);
        }else{
            var matched=all.Where(a=>AchievementBook.Match(a,bookScope,bookQuery,bookFilter)).ToList();
            if(bookGroup!=""){
                Back(()=>{bookGroup="";Draw();});Section(bookGroup);
                foreach(var a in matched.Where(a=>AchievementBook.Section(a)==bookGroup)
                    .OrderBy(a=>a.Bool("isCompleted")).ThenByDescending(a=>a.Bool("isCompleted")?0:a.Int("progressPermille")))Goal(a);
            }else{
                Tabs();
                var input=new TextBox{Text=bookQuery,Foreground=Brushes.White,MaxLength=128};
                void Find(){bookQuery=input.Text.Trim();Draw();}
                input.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Find();}};
                Add("searchBar",s=>{s.Controls["ui.query"]=input;s.Values["ui.query"]="Goal or reward";s.Actions["ui.find"]=Find;});
                Add("filters",s=>{
                    s.Values["ui.filter"]=(bookFilter=="All goals"?"Filter":bookFilter)+" ▾";
                    s.Actions["ui.filter"]=()=>{bookQuery=input.Text.Trim();bookChoosing=true;Draw();};
                    s.Actions["ui.reset"]=()=>{bookFilter="All goals";bookQuery="";Draw();};
                });
                if(bookQuery!=""||bookFilter!="All goals"){
                    Section(matched.Count==1?"1 result":$"{matched.Count} results");foreach(var a in matched)Goal(a);
                }else{
                    var tracked=pins.Where(matched.Contains).ToList();
                    if(tracked.Count>0){
                        Section($"Tracking · {tracked.Count} / 3");
                        foreach(var a in tracked)Line("shortcut",a.Str("name")+"   ·   "+LifetimeProgress.Caption(a),()=>{
                            previousY=Scroll()?.VerticalOffset??0;bookFocus=a.Str("key");Draw();
                        });
                    }
                    Section($"Categories   ·   {matched.Count(a=>a.Bool("isCompleted"))} / {matched.Count} earned");
                    foreach(var group in matched.GroupBy(AchievementBook.Section).OrderBy(g=>g.Key)){
                        int earned=group.Count(a=>a.Bool("isCompleted"));
                        var next=group.Where(a=>!a.Bool("isCompleted")).MaxBy(a=>a.Int("progressPermille"));
                        Add("group",s=>{
                            s.Values["ui.groupName"]=group.Key;
                            s.Values["ui.tally"]=$"{earned} / {group.Count()}";
                            s.Values["ui.next"]=next==null?"Complete":"Next · "+next.Str("name");
                            s.Actions["ui.group"]=()=>{bookGroup=group.Key;Draw();};
                        },(double)earned/group.Count());
                    }
                }
                if(matched.Count==0)Hint("No matching achievements. Try another filter or scope.");
            }
        }
        Line("retryBook","Refresh",()=>_=LoadProgress());
        ui.Collections["ui.list"]=()=>rows;
        ShowSharedPanel("Progress",ui,"awardBook");
        if(restore>0)Scroll()?.ScrollToVerticalOffset(restore);
    }
}
