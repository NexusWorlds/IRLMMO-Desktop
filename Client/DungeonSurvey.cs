using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed partial class DungeonMap
{
    readonly Dictionary<string,(BitmapSource Image,int Width,int Height,int Columns)> atlases=[];
    readonly Dictionary<(string,int),BitmapSource> cache=[];
    readonly Dictionary<int,List<(int Left,int Right)>> rows=[];
    internal JsonNode? Survey;
    internal JsonNode[] Markers=[];
    internal bool Expanded;
    internal int ActionOffset;
    long received;
    readonly HashSet<(int,int)> closed=[];
    internal string Track=>Survey.Str("music") switch{
        "WORLD"=>"music_reborn","TAVERN"=>"music_lighthold_tavern","BONE_RISING"=>"music_mausoleum",
        "SLIME_BLOOM"=>"music_crystal_caves",_=>"music_necropolis"};
    readonly DungeonFog veil=new(),chartFog=new(0x101d30);
    readonly Dictionary<int,List<(int Left,int Right)>> wallArt=[];
    internal bool ShowTile(int x,int y,bool wall)=>Seen(x,y) || wall && wallArt.TryGetValue(y,out var caps) && caps.Any(r=>x>=r.Left&&x<=r.Right);
    internal bool Seen(int x,int y)=>!Survey.Bool("fog")||rows.TryGetValue(y,out var spans)&&spans.Any(r=>x>=r.Left&&x<=r.Right);
    internal static HashSet<string> OffDuty(JsonNode data)=>
        (data.At("offDuty") as JsonArray??new JsonArray()).OfType<JsonValue>().Select(v=>v.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
    internal bool ApplySurvey(JsonNode? state,Action<string> sound,HashSet<string>? hidden=null){
        bool warped=Survey!=null&&state!=null&&Survey.Int("warp")!=state.Int("warp");
        var old=Markers.ToDictionary(m=>m.Str("id"),m=>m.Long("revision"));
        Survey=state;Markers=state.Rows("markers").Where(m=>hidden?.Contains(m.Str("id"))!=true).Where(m=>m.Int("kind")!=10||!m.Bool("opening")).ToArray();received=Environment.TickCount64;
        var sight=(state.At("sight") as JsonArray??new JsonArray()).OfType<JsonArray>().Where(s=>s.Count==3)
            .Select(s=>((int)s[0]!, (int)s[1]!, (int)s[2]!)).ToArray();
        var rooms=(state.At("clearRooms") as JsonArray??new JsonArray()).OfType<JsonArray>().Where(s=>s.Count==4)
            .Select(s=>((int)s[0]!, (int)s[1]!, (int)s[2]!, (int)s[3]!)).ToArray();
        int radius=state.Bool("fog")?state.Int("fogRadius"):0;
        var surface=new List<(int,int,int)>();
        void ReadSpans(string key,Dictionary<int,List<(int Left,int Right)>> dest){
            dest.Clear();
            foreach(var n in (state.At(key) as JsonArray??new JsonArray()).OfType<JsonArray>().Where(n=>n.Count==3)){
                int y=(int)n[0]!,first=(int)n[1]!,last=(int)n[2]!;
                if(!dest.TryGetValue(y,out var spans))dest[y]=spans=[];
                spans.Add((first,last));
                surface.Add((y,first,last));
            }
        }
        ReadSpans("seen",rows);
        var coverage=surface.ToArray();
        surface.Clear();
        ReadSpans("wallArt",wallArt);
        var art=surface.ToArray();
        var here=state.At("here");
        (int,int)? position=here==null?null:(here.Int("x",-1),here.Int("y",-1));
        veil.Apply(radius,sight,rooms,coverage,art,position);
        chartFog.Apply(radius,sight,rooms,coverage,art,position);
        closed.Clear();
        foreach(var m in Markers){
            if(old.TryGetValue(m.Str("id"),out var revision)&&m.Long("revision")>revision&&m.Str("sound") is "OPEN" or "CLOSE" or "TELEPORT")sound(m.Str("sound"));
            if(!m.Bool("blocked"))continue;
            var (x,y)=Cell(m);
            foreach(var part in m.Rows("spriteTiles").DefaultIfEmpty(m))
                closed.Add((x+part.At("offset").Int("x"),y+part.At("offset").Int("y")));
        }
        return warped;
    }
    internal static double Amount(JsonNode m,long age){
        double from=m.Num("amount");
        return from+((m.Bool("opening")?1:0)-from)*Math.Clamp(age/(double)Math.Max(1,m.Long("remaining")),0,1);
    }
    internal static string? AutomaticNode(string asset,int index){
        if(!asset.StartsWith("harvest_",StringComparison.Ordinal)||asset.TrimEnd('_').Length!=24||
            !asset.Substring(8,16).All(Uri.IsHexDigit))return null;
        return index switch{0=>"resource_node_ore",1=>"resource_node_herb",_=>null};
    }
    internal bool Route(JsonNode m){
        var (x,y)=Cell(m);
        return m.Int("kind")==7 && (m.Bool("route")||routes.Contains(m.Str("id"))) && Seen(x,y);
    }
    internal Rect RouteLabel(JsonNode m,Point center,double size,DrawingContext? dc=null){
        string name=m.Str("name");
        if(string.IsNullOrWhiteSpace(name))name="Travel";
        var gold=Tint(m.Bool("locked")?0xc0c6d0:0xffd477);
        var text=new FormattedText(name[..Math.Min(name.Length,36)],System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,new Typeface("Segoe UI Semibold"),12,gold,1);
        var (x,y)=Cell(m);
        bool north=y==0,south=y==Bounds.Height/Tile-1,west=x==0,east=x==Bounds.Width/Tile-1;
        double half=text.Width/2+8;
        double shift=north||south?(x<Math.Floor(Bounds.Width/Tile/2)?1:-1)*(half+.45*size):
            west?half-.35*size:east?.35*size-half:0;
        var box=new Rect(center.X+shift-half,north||south?center.Y-11:center.Y-size*.43-22,text.Width+16,22);
        if(dc!=null){
            var fill=Tint(0x1a3040,242);
            var line=new Pen(gold,1.5);
            dc.DrawRoundedRectangle(fill,line,box,7,7);
            dc.DrawText(text,new Point(box.X+8,box.Y+(22-text.Height)/2));
            dc.DrawEllipse(fill,line,center,size*.34,size*.34);
            var arrow=new Pen(gold,size*.065);
            Point Offset(double dx,double dy)=>new(center.X+dx*size,center.Y+dy*size);
            dc.PushTransform(new RotateTransform(north?-90:south?90:west?180:0,center.X,center.Y));
            dc.DrawLine(arrow,Offset(-.17,0),Offset(.16,0));
            dc.DrawLine(arrow,Offset(.03,-.14),Offset(.17,.02));
            dc.DrawLine(arrow,Offset(.03,.14),Offset(.17,-.02));
            dc.Pop();
        }
        return box;
    }
    void DrawMarkers(DrawingContext dc,Point origin,double size,UiCatalog? catalog){
        if(Survey==null)return;
        bool Art(string asset,int index,Rect dest,bool harvest=false){
            var local=harvest && AutomaticNode(asset,index) is {} key ? catalog?.Art(key) : null;
            if(!atlases.TryGetValue(asset,out var a) && local==null)return false;
            if(local==null && !cache.TryGetValue((asset,index),out local)){
                local=new CroppedBitmap(a!.Image,new Int32Rect(index%a.Columns*a.Width,index/a.Columns*a.Height,a.Width,a.Height));
                local.Freeze();cache[(asset,index)]=local;
            }
            dc.DrawImage(local,dest);return true;
        }
        foreach(var m in Markers){
            var (x,y)=Cell(m);
            int kind=m.Int("kind");
            if(kind is 7 or 8){
                if(Route(m))RouteLabel(m,new Point(origin.X+(x+.5)*size,origin.Y+(y+.5)*size),size,dc);
                continue;
            }
            var v=m.At("visual");
            double amount=Amount(m,Environment.TickCount64-received);
            if(amount>=1&&(v.Bool("hideWhenOpen")||kind==4&&v==null))continue;
            int direction=v.Int("transition");
            double dx=(direction==3?-1:direction==4?1:0)*size*amount,dy=(direction==1?-1:direction==2?1:0)*size*amount;
            var box=new Rect(origin.X+x*size,origin.Y+(y+m.Num("verticalOffsetTiles"))*size,size,size);
            bool fade=kind==11&&direction==6;
            if(fade&&amount>=1)continue;
            if(!fade&&amount>0&&Art(v.Str("openAssetId"),v.Int("openSpriteIndex"),box)&&amount>=1)continue;
            if(direction==5&&v.At("frames") is JsonArray {Count:>0} list&&Art(v.Str("frameAssetId"),list[Math.Min(list.Count-1,(int)(amount*list.Count))]!.GetValue<int>(),box))continue;
            if(kind is 4 or 9 && !atlases.ContainsKey(m.Str("assetId"))&&!atlases.ContainsKey(v.Str("openAssetId"))){
                int style=kind==9?5:DungeonGateArt.Style(m.Str("style"));
                var fit=StoneFit(x,y,style,m.Num("verticalOffsetTiles")==0);
                box.Offset(0,fit.Row*size);
                DungeonGateArt.Paint(dc,box,style,m.Int("facing"),direction,amount,fit.Facing);
                continue;
            }
            var scale=kind==11?DisplayScale(m,size):1;
            if(scale!=1)dc.PushTransform(new ScaleTransform(scale,scale,box.X+size/2,box.Bottom));
            if(fade)dc.PushOpacity(Math.Clamp(1-amount,0,1));
            foreach(var part in m.Rows("spriteTiles").DefaultIfEmpty(m)){
                var r=box;r.Offset(part.At("offset").Int("x")*size,part.At("offset").Int("y")*size);
                dc.PushClip(new RectangleGeometry(r));r.Offset(dx,dy);
                int index=part.Int(part==m?"spriteIndex":"index");
                if(part.At("animation") is {} animation&&animation.At("frames") is JsonArray {Count:>0} frames)
                    index=frames[(int)((Environment.TickCount64-start)/Math.Max(1,animation.Int("frameMilliseconds"))%frames.Count)]!.GetValue<int>();
                if(!Art(m.Str("assetId"),index,r,kind==10)){
                    {
                        var brush=Tint(kind switch{6=>0xffce60,10=>0x85dd63,11=>0xff955d,_=>0x55e2e1});
                        var point=new Point(r.X+size*.5,r.Y+size*.5);
                        dc.DrawEllipse(null,new Pen(brush,.08*size),point,size*.33,size*.33);
                        if(kind is 3 or 6)dc.DrawEllipse(brush,null,point,size*.15,size*.15);
                    }
                }
                dc.Pop();
            }
            if(fade)dc.Pop();
            if(scale!=1)dc.Pop();
        }
    }
    static Brush Tint(int c,byte alpha=255)=>new SolidColorBrush(Color.FromArgb(alpha,(byte)(c>>16),(byte)(c>>8),(byte)c));
    internal sealed record Harvest(int X,int Y,string Icon,bool Focus,bool Outer);
    internal IEnumerable<Harvest> HarvestContacts(){
        foreach(var m in Markers){
            if(m.Int("kind")!=10||m.Bool("opening")||m.Bool("locked")||m.At("radar") is not {} radar)continue;
            var icon=radar.Str("resourceDefinitionId") switch{
                "copper_ore_vein"=>"resource_node_ore","wild_herb_patch"=>"resource_node_herb",_=>null};
            var (x,y)=Cell(m);
            if(icon!=null&&x>=0&&y>=0&&Seen(x,y))
                yield return new(x,y,icon,radar.Bool("objectiveTarget"),radar.Bool("outsideRadar"));
        }
    }
    internal static double DisplayScale(JsonNode m,double tileSize){
        var asset=m.Str("assetId");
        var avatar=asset.StartsWith("rescue_npc_",StringComparison.Ordinal)||
            asset.StartsWith("rescue_",StringComparison.Ordinal)&&!asset.StartsWith("rescue_item_",StringComparison.Ordinal)&&m.Str("style")!="Pickup";
        return Math.Clamp(m.Num("scale",1),.1,10)*(avatar&&tileSize>0?SpineAvatar.BodyHeight*192/184/tileSize:1);
    }
    internal void Radar(DrawingContext dc,UiCatalog catalog,double w,double h,double dpi=1){
        if(Survey.At("here") is not {} here||MainWindow.DesktopHudFrame(catalog,"hud_radar",w,h) is not {} box)return;
        if(!Expanded){
            var center=new Point(box.X+box.Width/2,box.Y+box.Height/2);
            RadarView.DrawCompass(dc,center,RadarView.PlotRadius(box.Width,box.Height),dpi,(canvas,c,r)=>{
                Vector Offset(int i,int j)=>new(i-here.Int("x"),j-here.Int("y"));
                foreach(var node in HarvestContacts().OrderBy(n=>n.Focus)){
                    var delta=Offset(node.X,node.Y);
                    bool outer=node.Outer||delta.Length>10;
                    var at=c+delta*(outer?.91*r/Math.Max(.01,delta.Length):r/10);
                    WorldMap.DrawRadarNode(canvas,catalog,node.Icon,at,node.Focus,outer,true);
                }
                foreach(var sign in Markers.Where(Route)){
                    var (i,j)=Cell(sign);
                    var delta=Offset(i,j);
                    var at=c+delta*(delta.Length>10?.91*r/delta.Length:r/10);
                    canvas.DrawEllipse(Tint(0xffce60),null,at,4,4);
                }
                foreach(var actor in Objects){
                    if(actor.Int("kind") is not (0 or 1)||Defeated.Contains(actor.Str("id")))continue;
                    var (i,j)=ActorCell(actor);
                    var delta=Offset(i,j);
                    if(!Seen(i,j)||delta.Length>=10)continue;
                    RadarView.DrawActorDot(canvas,actor.Int("kind")==1?"npc":"creature",c+delta*(r/10));
                }
            });
            RadarView.DrawSky(dc,catalog,box);
            return;
        }
        box=new Rect(.1*w,.15*h,.8*w,.65*h);
        double x=here.Int("x")+.5,y=here.Int("y")+.5,cols=Bounds.Width/Tile,height=Bounds.Height/Tile;
        double ox=0,oy=0;
        if(Expanded&&rows.Count>0){
            ox=rows.Values.Min(list=>list.Min(r=>r.Left));oy=rows.Keys.Min();
            cols=rows.Values.Max(list=>list.Max(r=>r.Right))+1-ox;height=rows.Keys.Max()+1-oy;
        }
        double step=Expanded?Math.Min(box.Width/Math.Max(13,cols+2),box.Height/Math.Max(11,height+2)):Math.Min(box.Width,box.Height)/19;
        double left=box.X+box.Width/2-step*(Expanded?ox+cols/2:x),top=box.Y+box.Height/2-step*(Expanded?oy+height/2:y);
        var edge=new RectangleGeometry(box,6,6);
        dc.DrawGeometry(Tint(0x101d30,238),new Pen(Tint(0xcb9d56),1.5),edge);dc.PushClip(edge);
        var ground=Tint(0x657e91);
        foreach(var (i,j) in floor){
            double px=left+i*step,py=top+j*step;
            if(px+step<box.Left||py+step<box.Top||px>box.Right||py>box.Bottom||!Seen(i,j))continue;
            dc.DrawRectangle(ground,null,new Rect(px,py,step+.4,step+.4));
        }
        chartFog.Draw(dc,new Point(left,top),step,w,h);
        foreach(var m in Markers){
            if((m.Int("kind") is 7 or 8 or 10 && !Route(m))||m.Int("kind")==11&&m.Bool("opening"))continue;
            var (i,j)=Cell(m);double radius=m.Int("kind")==7?Math.Max(4,step*.44):Math.Max(2,step*.32);
            dc.DrawEllipse(Tint(m.Int("kind") switch{6 or 7 or 9=>0xffce60,11=>0xff955d,4=>m.Bool("blocked")?0xef7963:0x84c394,_=>0x68e4da}),null,new Point(left+(i+.5)*step,top+(j+.5)*step),radius,radius);
        }
        foreach(var node in HarvestContacts().OrderBy(n=>n.Focus)){
            double size=node.Focus?24:node.Outer?15:18;
            var centre=new Point(box.X+box.Width/2,box.Y+box.Height/2);
            var delta=new Point(left+(node.X+.5)*step,top+(node.Y+.5)*step)-centre;
            double inset=size*.8+2;
            double ratio=Expanded?1:Math.Min(1,Math.Min(
                Math.Max(0,box.Width/2-inset)/Math.Max(.01,Math.Abs(delta.X)),
                Math.Max(0,box.Height/2-inset)/Math.Max(.01,Math.Abs(delta.Y))));
            var at=centre+delta*ratio;
            bool outer=node.Outer||ratio<1;
            if(outer)dc.PushOpacity(175/255d);
            dc.DrawImage(catalog.Art(node.Icon),new Rect(at.X-size/2,at.Y-size/2,size,size));
            if(outer)dc.Pop();
        }
        double dot=Math.Max(4,step*.46);
        dc.DrawEllipse(Brushes.White,null,new Point(left+x*step,top+y*step),dot,dot);
        dc.Pop();
    }
}
