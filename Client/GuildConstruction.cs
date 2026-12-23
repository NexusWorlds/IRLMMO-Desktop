using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;
internal static class GuildStar {
    internal static void Stamp(JsonNode data,long sent,long received){
        long server=data.Long("serverTimeMs",0);
        long duration=server>0?data.Long("readyUntilMs",0)-server:data.Int("seconds")*1000L;
        data["_readyEnd"]=received+Math.Max(0,Math.Clamp(duration,0,180000)-Math.Max(0,received-sent)/2);
    }
    internal static int Remaining(JsonNode data,long now)=>
        data.Int("ready")<=0||data.Bool("busy")?0:(int)(Math.Max(0,data.Long("_readyEnd",0)-now+999)/1000);
    internal static bool Hits(Rect b,Vector shift){
        bool Intersects(Rect r)=>Math.Pow(Math.Clamp(0d,r.Left,r.Right),2)+Math.Pow(Math.Clamp(85d,r.Top,r.Bottom)-85,2)<535*535;
        if(Intersects(b))return true;
        b.Offset(shift);
        return Intersects(b);
    }
    internal static readonly string[] Parts=["Packed snow","Reinforced frame","Festive scarf","Enchanted top hat","Frostlight heart"];
    internal static readonly string[] Sources=["Pack snow at the courtyard star.","Blacksmithing • anvil","Tailoring • workbench","Leatherworking • tanning","Alchemy • alchemy station"];
}
internal sealed partial class IndoorView {
    internal JsonNode? ProjectState;
    internal Rect StarBox=Rect.Empty;
    internal Action? StarOpen;
    internal long StarNext;
    internal bool StarPending,StarRequested,StarPolling;
    internal Action? AfterStarPoll;
    internal string LastGuardian="";
    static RadialGradientBrush HeartLight(byte r,byte g,byte b){
        var light=new RadialGradientBrush();
        light.GradientStops.Add(new(Colors.White,0));
        light.GradientStops.Add(new(Color.FromArgb(195,r,g,b),.34));
        light.GradientStops.Add(new(Color.FromArgb(0,r,g,b),1));
        light.Freeze();return light;
    }
    static readonly RadialGradientBrush Frostlight=HeartLight(77,234,255),Firelight=HeartLight(255,155,69);
    static readonly Geometry HeartArt=Geometry.Parse("M0,.082 C-.18,-.028 -.05,-.126 0,-.05 C.05,-.126 .18,-.028 0,.082Z");
    internal static void DrawFigure(DrawingContext dc,Point p,double size,int stage,string artKey){
        var art=FurnitureArt.Image("item.home.furniture.frostlight_snowman");
        dc.PushTransform(new MatrixTransform(size,0,0,size,p.X,p.Y));
        void Ball(double y,double rx,double ry){
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(32,19,38)),null,new(0,y),rx+.012,ry+.012);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(175,206,242)),null,new(0,y),rx,ry);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(247,251,255)),null,new(-rx*.08,y-ry*.155),rx*.87,ry*.845);
            dc.DrawEllipse(Brushes.White,null,new(-rx*.415,y-ry*.48),rx*.205,ry*.14);
        }
        if(FurnitureArt.Image(artKey) is {} custom){
            double factor=Math.Min(1d/custom.PixelWidth,1.15/custom.PixelHeight);
            double half=custom.PixelWidth*factor*.5;
            dc.DrawImage(custom,new Rect(-half,.28-custom.PixelHeight*factor,2*half,custom.PixelHeight*factor));
        }else if(stage<=3){
            if(stage==3){
                foreach(double side in new[]{-1d,1d})foreach(bool edge in new[]{true,false}){
                    var pen=new Pen(new SolidColorBrush(edge?Color.FromRgb(54,23,21):Color.FromRgb(189,97,33)),edge?.062:.028){
                        StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    dc.DrawLine(pen,new(side*.13,-.11),new(side*.44,-.32));
                    dc.DrawLine(pen,new(side*.36,-.27),new(side*.36,-.38));
                }
            }
            double radius=.14+.11*Math.Min(stage,2);
            Ball(.22-radius*.71,radius,radius*.71);
            if(stage==3){
                Ball(-.19,.267,.22);
                foreach(double y in new[]{-.25,-.1,.047})dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(55,35,44)),null,new(-.02,y),.036,.036);
            }
        }else if(art!=null){
            if(stage==4){
                Ball(-.406,.235,.203);
                dc.PushClip(new RectangleGeometry(new Rect(-.5,-.432,1,.712)));
            }
            dc.DrawImage(art,new Rect(-.5,-.87,1,1.15));
            if(stage==4)dc.Pop();
            if(stage==4){
                foreach(double x in new[]{-.086,.112}){
                    dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(57,37,51)),null,new(x,-.45),.04,.04);
                    dc.DrawEllipse(Brushes.White,null,new(x-.01,-.462),.01,.01);
                }
            }
            if(stage>=6){
                dc.PushTransform(new TranslateTransform(-.02,-.103));
                dc.DrawEllipse(stage==7?Firelight:Frostlight,null,new(0,0),.23,.23);
                dc.DrawGeometry(new SolidColorBrush(stage==7?Color.FromRgb(255,85,51):Color.FromRgb(0,158,172)),null,HeartArt);
                dc.DrawEllipse(Brushes.White,null,new(-.046,-.037),.017,.017);
                dc.Pop();
            }
        }
        dc.Pop();
    }
    void DrawStar(DrawingContext dc,Func<Point,Point> project,double scale){
        var data=ProjectState;
        bool active=data.Bool("active");
        var p=project(new(0,85));double size=(active?420:150)*scale;
        StarBox=new Rect(p.X-.55*size,p.Y-size,1.1*size,1.36*size);
        var art=FurnitureArt.Image("item.home.furniture.frostlight_snowman");
        if(active){
            int stage=Math.Max(1,data.Int("stage"));
            DrawFigure(dc,p,size,stage,data.Str("art"));
            RoomText(dc,data.Str("caption"),p.X+1,StarBox.Top+1,16,Brushes.Black);
            RoomText(dc,data.Str("caption"),p.X,StarBox.Top,16,Brushes.White);
        }
        foreach(var trophy in data.Rows("trophies")){
            int spot=trophy.Int("spot");
            var image=FurnitureArt.Image(trophy.Str("art"))??art;
            if(spot is <1 or >4 || image==null)continue;
            var at=project(new(spot%2==1?-390:390,spot<=2?300:-130));double r=62*scale;
            dc.DrawRoundedRectangle(Brushes.Goldenrod,null,new(at.X-r,at.Y,2*r,r*.33),6,6);
            double k=Math.Min(2*r/image.PixelWidth,2.3*r/image.PixelHeight);
            dc.DrawImage(image,new Rect(at.X-k*image.PixelWidth*.5,at.Y-k*image.PixelHeight,k*image.PixelWidth,k*image.PixelHeight));
        }
    }
}
public sealed partial class MainWindow {
    Action<JsonNode>? updateGuildSheet;
    async Task GuildCommand(IndoorView view,string action,int index=0,int amount=0,string? edition=null){
        if(indoor!=view||!view.Hall||view.Local.Zone!="front_yard"||worldLifetime==null||CombatOwnsInput||view.Editing||preview)return;
        if(view.StarPending){
            if(action=="open")view.StarRequested=true;
            else if(view.StarPolling && action is ("ready" or "leave" or "begin")){
                view.AfterStarPoll??=()=>{
                    if(!view.ProjectState.Bool("busy")&&view.ProjectState.Str("edition")==edition)
                        _=GuildCommand(view,action,index,amount,edition);
                };
            }
            else if(action is not ("view" or "seen"))ShowInteractionNotice("Updating the courtyard. Reopen the star and try again.");
            return;
        }
        view.StarPending=true;
        view.StarPolling=action=="view";
        bool launching=false,refreshRaid=false;
        void Post(string a,int i,int n,string key){
            if(a=="rejoin"){view.LastGuardian="";a="open";}
            _=GuildCommand(view,a,i,n,key);
        }
        var ct=worldLifetime.Token;var character=MyCharacterId;var sent=Environment.TickCount64;
        try{
            var data=await api!.PostAsync("/api/game/guild/project",new{instanceId=view.Local.Id,action,nonce=Guid.NewGuid(),edition=edition??view.ProjectState.Str("edition"),index,amount},ct);
            if(ct.IsCancellationRequested||indoor!=view||view.Local.Zone!="front_yard"||character!=MyCharacterId)return;
            GuildStar.Stamp(data,sent,Environment.TickCount64);
            bool invite=view.ProjectState!=null&&view.ProjectState.Int("ready")==0&&data.Int("ready")>0;
            view.ProjectState=data;view.InvalidateVisual();
            if(invite&&action=="view"&&!data.Bool("busy")&&!data.Bool("joined"))ShowInteractionNotice("Guild raid forming! Tap the courtyard star to join.");
            if(data.At("fight") is {} fight&&!CombatOwnsInput&&view.LastGuardian!=fight.Str("combatSessionId")&&!view.Editing){
                launching=true;CloseTradePrompt();held.Clear();combatStarting=true;
                try{
                    var session=await DungeonRun.Resolve(api,fight,character,ct);
                    if(ct.IsCancellationRequested||view!=indoor)return;
                    combatSpawn=fight.Str("spawnId");
                    await OpenCombatAsync(session,worldGeneration,ct);
                    if(combatOverlay!=null)view.LastGuardian=fight.Str("combatSessionId");
                }finally{combatStarting=false;}
            }else if(action is not ("view" or "seen"))ShowConstruction(data,Post,action=="place"?2:0);
            else if(updateGuildSheet!=null)updateGuildSheet(data);
            else if(action=="view"&&data.Int("stage") is >0 and <7&&data.Int("stage")>data.Int("previous")){
                ShowInteractionNotice(data.Str("title")+" • "+data.Str("caption"));
                view.StarPending=false;
                await GuildCommand(view,"seen",data.Int("stage"));
            }
        }catch(Exception e){
            if(ct.IsCancellationRequested||view!=indoor||view.Local.Zone!="front_yard"||character!=MyCharacterId)return;
            if((launching||action is "ready" or "leave" or "begin")&&view.ProjectState is {} prior&&combatOverlay==null){
                if(launching)view.LastGuardian=prior.At("fight").Str("combatSessionId");
                var failed=prior.DeepClone();
                failed["_raidError"]=e.Message;
                ShowConstruction(failed,Post,4);
                refreshRaid=true;
            }else if(action!="view")ShowInteractionNotice(e.Message);
        }
        finally{
            view.StarPending=view.StarPolling=false;
            view.StarNext=refreshRaid?0:Environment.TickCount64+(updateGuildSheet!=null||view.ProjectState.Int("ready")>0||view.ProjectState.Bool("busy")?2000:8000);
            var pending=view.AfterStarPoll;view.AfterStarPoll=null;
            if(view.StarRequested){view.StarRequested=false;_=GuildCommand(view,"open");}
            else if(!ct.IsCancellationRequested&&view==indoor&&!launching)pending?.Invoke();
        }
    }
    void ShowConstruction(JsonNode data,Action<string,int,int,string> post,int mode=0,int selected=0){
        const string doc="Projects.editor.json",scene="Guild courtyard";
        if(data["_readyEnd"]==null)GuildStar.Stamp(data,Environment.TickCount64,Environment.TickCount64);
        var seconds=GuildStar.Remaining(data,Environment.TickCount64);
        int countReady=seconds>0?data.Int("ready"):0;
        var template=catalog.Document(doc).Rows("nodes").Single(n=>n.Str("when")==scene).DeepClone();
        var ui=new SharedUi(catalog,doc,"Phone",scene);
        void Set(string key,string value)=>ui.Values["ui."+key]=value;
        void BindGuildAction(string key,string label,Action click,bool enabled=true){
            Set(key,label);ui.Actions["ui."+key]=click;if(!enabled)ui.Disabled.Add("ui."+key);
        }
        void Page(int m,int i=0)=>ShowConstruction(data,post,m,i);
        void Send(string action,int i=0,int n=0,string? key=null){CloseTradePrompt();post(action,i,n,key??data.Str("edition"));}
        int Qty(string field,int i)=>data.At(field) is JsonArray values&&i<values.Count?Math.Max(0,values[i]?.GetValue<int>()??0):0;
        int Need(int i)=>Qty("goal",i);
        int Have(int i)=>Math.Min(Need(i),Qty("have",i));
        int Bag(int i)=>Qty("bag",i);
        var parts=Enumerable.Range(0,GuildStar.Parts.Length);
        int total=parts.Sum(Need),done=parts.Sum(Have);
        int percent=total>0?(int)(100L*done/total):0;
        var trophies=data.Rows("trophies").ToArray();
        bool near=data.Bool("near"),active=data.Bool("active");
        int stage=active?Math.Max(1,data.Int("stage")):0;
        if(!active)mode=2;
        else if(mode==0&&stage>=6)mode=4;
        string tab=mode switch{2=>"prize",3=>"help",4=>"raid",_=>"build"};
        var festival=new JsonObject{["percent"]=percent};
        var trophy=mode==2?trophies.ElementAtOrDefault(selected):null;
        int figure=mode==2?5:stage;
        var artKey=mode==2?trophy.Str("art"):data.Str("art");
        Set("hero","");
        ui.Factories["ui.hero"]=(_,_)=>new FestivalPicture(festival,"hero"){
            Centre=(dc,w,h)=>{
                if(figure<=2)dc.DrawImage(ProjectArt.Sprite("star"),new(w/2-h*.14,h*.11,h*.28,h*.23));
                double size=h*(figure switch{1=>1.26,2=>1.06,_=>.8});
                IndoorView.DrawFigure(dc,new(w/2,h*.95-size*(figure<=3&&artKey==""?.22:.28)),size,figure,artKey);
            }
        };
        Set("title",data.Str("title","Guild trophies"));
        Set("caption",data.Int("stage")==0?"Snow mound":data.Str("caption"));
        (string Key,string Name,string Icon,int Page)[] tabs=[("build","Build","basket",5),("raid","Raid","star",4),("prize","Trophies","trophy",2),("help","Guide","bell_wreath",3)];
        JsonNode Part(string key)=>template.Rows("children").Single(row=>row.Str("binding")=="ui."+key);
        void Meter(JsonNode rail,int value,int target){
            var fill=rail.Rows("children").Single();
            fill["wp"]=100d*value/Math.Max(1,target);
            fill["minW"]=0;
        }
        void Row(int i,string? option=null,Action? click=null,bool enabled=true){
            string key="part"+i;
            if(click==null)Set(key,"");else BindGuildAction(key,option??GuildStar.Parts[i],click,enabled);
            var children=Part(key).Rows("children");
            if(option!=null){
                Set("option"+i,option);
                foreach(var child in children)
                    if(child.Str("binding")!="ui.option"+i&&(mode!=3||child.Str("binding")!="ui.icon"+i))
                        ui.Hidden.Add(child.Str("binding"));
                return;
            }
            ui.Hidden.Add("ui.option"+i);
            Set("material"+i,GuildStar.Parts[i]);
            Set("amount"+i,$"{Have(i)} / {Need(i)}");
            Set("bag"+i,Have(i)>=Need(i)?"Complete":"In bag   "+Bag(i));
            Meter(children.Single(n=>n.Str("binding")=="ui.rail"+i),Have(i),Need(i));
        }
        if(active){
            Set("tabs","");ui.Selected.Add("ui."+tab);
            foreach(var entry in tabs)BindGuildAction(entry.Key,entry.Name,()=>Page(entry.Page));
            if(mode!=2){
                Set("score",$"{done} / {total} delivered   \u2022   {percent}%");
                Set("rail","");Meter(Part("rail"),done,total);
                Set("strand","");ui.Factories["ui.strand"]=(_,_)=>new FestivalPicture(festival,"strand");
                int builders=data.Int("builders"),wins=data.Int("wins");
                Set("stats",$"{builders} {(builders==1?"builder":"builders")}   \u2022   You gave {data.Int("mine")}   \u2022   {wins} {(wins==1?"win":"wins")}");
            }
        }
        string note=data.Str("note");
        const string walk="Walk closer to the courtyard star to contribute or join a raid.";
        if(mode==2){
            Set("title","Guild trophies");
            Set("caption",trophies.Length==0?"Your first trophy awaits!":$"Trophy {selected+1} of {trophies.Length}");
            Set("notice","Defeat the guardian to earn a permanent trophy for your guild.");
            if(trophy!=null){
                int spot=trophy.Int("spot");
                string key=trophy.Str("edition");
                Set("notice",trophy.Str("title")+"  \u2022  "+key.Split(':').ElementAtOrDefault(2)+"\n"+(spot==0?"In storage":"Plinth "+spot));
                if(data.Bool("manage")&&!key.EndsWith(":staff",StringComparison.Ordinal))
                    foreach(int i in parts)Row(i,i==0?"Store trophy":"Place on plinth "+i,()=>Send("place",0,i,key),i!=spot);
                if(trophies.Length>1)BindGuildAction("next","Next trophy",()=>Page(2,(selected+1)%trophies.Length));
            }
        }else if(mode==1){
            int amount=Math.Min(Bag(selected),Need(selected)-Have(selected));
            Set("title",GuildStar.Parts[selected]);Set("caption",GuildStar.Sources[selected]);
            Set("notice",!near?walk:amount==0?"You have none in your bag. Check the Guide for ways to get more.":
                $"In bag   {Bag(selected)}   \u2022   Still needed   {Need(selected)-Have(selected)}\nDeliveries to your guild are permanent.");
            Row(0,"Deliver one",()=>Send("give",selected,1),near&&amount>0);
            if(amount>1)Row(1,"Deliver "+amount,()=>Send("give",selected,amount),near);
        }else if(mode==3){
            Set("caption","Snowman workshop");
            Set("notice","Each home recipe makes one part. Use a tier 1 or better tool and station. Scroll for all five supplies.");
            foreach(int i in parts){
                string title=(i is >=1 and <=3?"Frostlight ":"")+System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(GuildStar.Parts[i]);
                string source=i==0?"Courtyard star":GuildStar.Sources[i].Split(' ')[0]+"  \u2022  Level 1";
                Row(i,title+"\n"+source);
            }
            // Shared top-level text uses SheetHeight so narrow windows can wrap each step.
            foreach(var item in template.Rows("children").Where(n=>n.Str("binding").StartsWith("ui.guide",StringComparison.Ordinal)))
                ui.Values[item.Str("binding")]=item.Str("text");
        }else if(mode==4){
            Set("caption",data.Str("guardian","Guardian")+"   \u2022   Lv "+data.Int("level")+"   \u2022   "+countReady+" ready");
            bool canRejoin=data.At("fight").Str("combatSessionId")!="";
            Set("notice",data.Str("_raidError")!=""?data.Str("_raidError"):
                canRejoin?"Your raid is active. Rejoin the battle below.":
                data.Bool("busy")?"The battle is underway! Join your guild on the next attempt.":
                stage<6?$"The guardian sleeps inside the Snowman. Deliver the remaining {total-done} items to wake it.":
                !near?walk:(note==""?"":note+"\n")+"Ready up at the star. Anyone in the ready group can awaken the guardian.");
            if(stage==6&&!data.Bool("busy")){
                bool joined=countReady>0&&data.Bool("joined");
                BindGuildAction("ready",joined?"Leave ready group":"Ready for battle",()=>Send(joined?"leave":"ready"),near);
                if(joined)BindGuildAction("begin","Awaken   \u2022   "+seconds+"s left",()=>{
                    if(GuildStar.Remaining(data,Environment.TickCount64)>0)Send("begin");else Page(4);
                },near);
            }
            if(canRejoin)Row(0,"Rejoin battle",()=>Send("rejoin"));
            else Row(0,"Refresh group",()=>Send("open"));
        }else{
            Set("notice",stage>=6?"Construction complete! Open Raid to check the group.":!near?walk:note!=""?note:"Choose a material to deliver at the star.");
            if(stage<6)BindGuildAction("snow","Pack two snowballs",()=>Send("snow"),near);
            foreach(int i in parts)Row(i,click:stage<6&&Have(i)<Need(i)?()=>Page(1,i):null);
        }
        BindGuildAction("close",mode==1?"Back to Build":"Close",()=>{if(mode==1)Page(5);else CloseTradePrompt();});
        foreach(var row in template.Rows("children"))if(!ui.Values.ContainsKey(row.Str("binding")))ui.Hidden.Add(row.Str("binding"));
        if(tradePrompt!=null)CloseTradePrompt();
        held.Clear();ShowPrompt(ui,template,sheet:true);
        var timer=new System.Windows.Threading.DispatcherTimer();
        void Tick(){
            long now=Environment.TickCount64;
            int left=GuildStar.Remaining(data,now);
            if(left==0){Page(4);return;}
            bool joined=data.Bool("joined");
            if(ui.Elements.GetValueOrDefault(joined?"guildProject_begin":"guildProject_ready") is Button target){
                var label=(joined?"Awaken":"Ready for battle")+"   \u2022   "+left+"s left";
                if(target.Content is TextBlock text)text.Text=label;else target.Content=label;
                System.Windows.Automation.AutomationProperties.SetName(target,label);
            }
            timer.Interval=TimeSpan.FromMilliseconds(Math.Clamp(data.Long("_readyEnd")-now-(left-1)*1000L,1,1000));
        }
        promptDismissed=()=>{timer.Stop();updateGuildSheet=null;};
        updateGuildSheet=fresh=>{
            if(fresh.Bool("active")!=active||fresh.Str("edition")!=data.Str("edition")){CloseTradePrompt();return;}
            bool changed=data.At("fight").Str("combatSessionId")!=fresh.At("fight").Str("combatSessionId");
            data["fight"]=fresh.At("fight")?.DeepClone();
            foreach(var key in new[]{"ready","joined","near","busy","stage","art","caption","guardian","level","note","_readyEnd"}){
                if(key!="_readyEnd"&&!JsonNode.DeepEquals(fresh[key],data[key]))changed=true;
                data[key]=fresh[key]?.DeepClone();
            }
            if(mode==4&&(changed||(countReady>0)!=(GuildStar.Remaining(data,Environment.TickCount64)>0)))Page(4);
            else if(timer.IsEnabled)Tick();
        };
        if(mode==4&&stage==6&&seconds>0){
            timer.Tick+=(_,_)=>Tick();
            timer.Start();Tick();
        }
        if(active)foreach(var entry in tabs){
            if(ui.Elements.GetValueOrDefault("guildProject_"+entry.Key) is not Button button)continue;
            // Selected is a LayerStyle (colors only). Keep the authored tab typography.
            var label=Part("tabs").Rows("children").Single(n=>n.Str("binding")=="ui."+entry.Key);
            button.FontSize=label.Num("font",13);
            button.FontWeight=label.Bool("bold")?FontWeights.Bold:FontWeights.Normal;
            var stack=new StackPanel();
            stack.Children.Add(new FestivalPicture(festival,entry.Icon){Width=22,Height=22});
            stack.Children.Add(new TextBlock{Text=entry.Name,HorizontalAlignment=HorizontalAlignment.Center});
            button.Content=stack;
            System.Windows.Automation.AutomationProperties.SetName(button,entry.Name);
        }
    }
}
