using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class IndoorView
{
    internal sealed record Post(string Role,string Name,string Label,int X,int Y,bool Right,int Hair,int Beard,int Eyes,int Brow,int Mouth,string Skin,string Color){
        internal JsonNode Appearance=>new JsonObject{["hairStyle"]=Hair,["beardStyle"]=Beard,["eyesStyle"]=Eyes,["browStyle"]=Brow,["mouthStyle"]=Mouth,
            ["skinColor"]=Skin,["hairColor"]=Color,["browColor"]=Color,["beardColor"]=Color};
    }
    internal static readonly Post[] Posts=[
        new("tank","Garrick Ironvale","Tank",-605,725,true,5,3,4,5,4,"#91563D","#D8D1C3"),
        new("healer","Sister Elara","Healer",-1350,-215,false,13,-1,17,4,0,"#E9B58E","#B06A2B"),
        new("dps","Finn Emberwick","DPS",1440,960,true,8,-1,2,7,3,"#E9B58E","#B06A2B"),
        new("support","Tobias Reed","Support",430,-1120,false,17,2,9,6,0,"#6D3F2E","#3F5832")];
    readonly Dictionary<string,Guest> staff=[];
    readonly Dictionary<string,string> roles=[];
    internal readonly Dictionary<string,string[]> Exchanges=[];
    readonly Dictionary<string,Rect> staffTargets=[];
    internal Action<string>? Interact;
    internal bool StaffRetrying;
    internal MerrickChatter? Chatter;
    internal DateTimeOffset? ServerTime;
    internal long SyncTime;
    internal void SyncClock(JsonNode snapshot,long received){
        if(Hall)return;
        if(Chatter==null&&DateTimeOffset.TryParse(snapshot.Str("openedAt"),out var opened))Chatter=new(Local.Id,opened);
        // Rebinding a floor can replay the last occupancy snapshot. Its server
        // timestamp still belongs to the original receive time.
        if(DateTimeOffset.TryParse(snapshot.Str("serverTimeUtc"),out var time)&&
            (ServerTime==null||time>ServerTime)){
            ServerTime=time;SyncTime=received;
        }
    }
    internal long NextRemark,ListeningSince,ReplyAt;
    internal MerrickChatter.Remark? Reply;
    Rect board;
    string speaker="",speech="";
    long begin,finish;
    void InitializeTavern(JsonNode instance){
        SyncClock(instance,Environment.TickCount64);
        staff["merrick"]=new("merrick","Merrick Copperkeg",new JsonObject(),new(220,1645)){Right=true};
        roles["merrick"]="Bartender";
        foreach(var post in Posts){
            staff[post.Role]=new(post.Role,post.Name,post.Appearance,new(post.X,post.Y)){Right=post.Right};
            roles[post.Role]=post.Label+"  [ai]";
        }
    }
    internal JsonNode BartenderAppearance => staff["merrick"].Appearance;
    internal void BindOffers(JsonNode data){
        var offers=data.Rows("roster").ToArray();
        if(Hall||data.Int("hireGold")<=0||data.Int("renewGold")<=0||data.Int("minutes")<=0||data.Int("maxPeriods")<=0||
           Posts.Any(p=>!offers.Any(o=>o.Str("role")==p.Role&&o.Str("name").Trim()!=""&&o.At("lines") is JsonArray)))
            throw new InvalidOperationException("The Tavern could not load the mercenary roster.");
        StaffRetrying=false;
        Chatter?.Configure(data.At("bartenderLines"));
        var bartender=staff["merrick"];
        var look=data.At("bartenderAppearance") as JsonObject??new JsonObject();
        if(!JsonNode.DeepEquals(look,bartender.Appearance)){
            staff["merrick"]=new("merrick",bartender.Name,look,bartender.To){Right=bartender.Right};
            InvalidateVisual();
        }
        foreach(var post in Posts){
            var row=offers.First(o=>o.Str("role")==post.Role);
            var g=staff[post.Role];var face=row.At("appearance")??post.Appearance;
            if(row.Str("name")!=g.Name||!JsonNode.DeepEquals(face,g.Appearance))
                staff[post.Role]=new(post.Role,row.Str("name"),face,g.To){Right=post.Right};
            Exchanges[post.Role]=row["lines"]!.AsArray().Select(n=>n?.ToString()??"").Where(s=>!string.IsNullOrWhiteSpace(s)).ToArray();
            roles[post.Role]=row.Str("displayRole",post.Label)+"  [ai]";
        }
    }
    internal void Silence(){
        EndSpeech();Reply=null;
    }
    void EndSpeech(){
        if(staff.TryGetValue(speaker,out var actor))actor.Right=Posts.FirstOrDefault(p=>p.Role==speaker)?.Right??true;
        speaker=speech="";
    }
    internal string Say(MerrickChatter.Remark line,string text,long now){
        Silence();
        var actor=staff[line.Speaker];speaker=actor.Id;actor.Right=line.Right??true;
        speech=string.Concat(text.EnumerateRunes().Take(120).Select(c=>c.ToString()));
        begin=now;finish=now+6000+1000*((speech.EnumerateRunes().Count()+29)/30);
        if(line.Reply!=""){
            Reply=new(line.Id+":reply","merrick",line.Reply,null,line.At.AddSeconds(6));ReplyAt=now+6000;
        }
        InvalidateVisual();return actor.Name;
    }
    void DrawStaff(DrawingContext dc,Guest actor,Point q,long now){
        var npc=new WorldActor(actor.Name,default,"npc",actor.Id,Npc:new(roles[actor.Id],"",5.5,true,false,""));
        var plate=labels.NpcNameplate(npc,q);
        labels.DrawNpcNameplate(dc,npc,q);
        staffTargets[actor.Id]=Rect.Union(plate.Bounds,new Rect(q.X-25,q.Y-44,50,46));
        if(speaker!=actor.Id)return;
        if(now>=finish+120){EndSpeech();return;}
        WorldMap.PaintSpeech(dc,speech,q,plate.Bounds.Top,now,begin,finish,VisualTreeHelper.GetDpi(this).PixelsPerDip,ActualWidth,ActualHeight);
    }
    void DrawBoard(DrawingContext dc,Func<Point,Point> project){
        staffTargets.Clear();
        var p=project(new(-1230,1830));board=new Rect(p.X-72,p.Y-58,144,58);
        dc.DrawRoundedRectangle(UiCatalog.Brush(null,"","#4D2F1C"),new Pen(UiCatalog.Brush(null,"","#B68246"),2),board,8,8);
        var title=new FormattedText("WANTED BOARD",CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Georgia Bold"),14,UiCatalog.Brush(null,"","#FADA93"),VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(title,new(p.X-title.Width/2,p.Y-54));
        var pen=new Pen(UiCatalog.Brush(null,"","#68452A"),1);
        for(int i=-1;i<=1;i++){
            double x=p.X+i*42;
            dc.PushTransform(new RotateTransform(i*6,x,p.Y-18));
            dc.DrawRoundedRectangle(UiCatalog.Brush(null,"","#D5B274"),pen,new Rect(x-16,p.Y-31,32,26),2,2);
            dc.DrawEllipse(pen.Brush,null,new Point(x-9,p.Y-23),1.5,1.5);
            dc.DrawLine(pen,new(x-5,p.Y-23),new(x+10,p.Y-23));dc.DrawLine(pen,new(x-10,p.Y-13),new(x+10,p.Y-13));dc.Pop();
        }
    }
    internal Point? StaffCenter(string role){
        if(!Tavern||!Ready||Scene==null||!staff.TryGetValue(role,out var hire))return null;
        var foot=Scene.CameraAt(Local.DisplayLocation,ActualWidth,ActualHeight).Screen(hire.To);
        return foot-new Vector(0,144*(.82-.5));
    }
    void TavernClick(Point p){
        if(board.Contains(p)){Interact?.Invoke("board");return;}
        foreach(var (key,rect) in staffTargets){
            if(!rect.Contains(p))continue;
            if((Local.Location-staff[key].To).Length>550){Notice?.Invoke(key=="merrick"?"Move closer to the bar.":"Move closer to the mercenary.");return;}
            Interact?.Invoke(key);return;
        }
    }
}

public sealed partial class MainWindow
{
    private sealed partial class ChatSession
    {
        readonly Queue<string> remarks=new();
        internal void TavernTick(IndoorView view,long now)=>AdvanceTavern(view,now,owner.IsActive&&!owner.changingRoom);
        void AdvanceTavern(IndoorView view,long now,bool foreground){
            if(view.Chatter==null||view.ServerTime==null||!view.Ready)return;
            bool listen=foreground&&shown.Contains("local")&&caps.Bool("localAvailable");
            if(!listen){view.ListeningSince=0;view.Silence();}
            else if(view.ListeningSince==0)view.ListeningSince=now;
            if(view.Reply is {} reply&&now>=view.ReplyAt)Remark(view,reply,now);
            if(now<view.NextRemark)return;
            view.NextRemark=now+4000;
            var time=view.ServerTime.Value.AddMilliseconds(now-view.SyncTime);
            var line=view.Chatter.Poll(time,view.Local,view.Roster,listen&&now-view.ListeningSince>=6000,view.Exchanges);
            if(line!=null)Remark(view,line,now);
        }
        internal bool NpcSpeech(string key,string speaker,string text){
            if(!shown.Contains("local")||history.ContainsKey(("local",key)))return false;
            history[("local",key)]=new("local",key,"",speaker,Clean(text),DateTimeOffset.UtcNow,null,"",false,false);
            remarks.Enqueue(key);
            while(remarks.Count>12)history.Remove(("local",remarks.Dequeue()));
            RenderLines();
            return true;
        }
        internal void Remark(IndoorView view,MerrickChatter.Remark line,long now){
            string text=Clean(line.Text);string name=view.Say(line,text,now);
            history[("local",line.Id)]=new("local",line.Id,"",name,text,line.At,null,"",false,false);
            remarks.Enqueue(line.Id);
            while(remarks.Count>12)history.Remove(("local",remarks.Dequeue()));
            RenderLines();
        }
    }
}
