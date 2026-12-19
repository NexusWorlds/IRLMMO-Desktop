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
    internal bool Seen(int x,int y)=>!Survey.Bool("fog")||rows.TryGetValue(y,out var spans)&&spans.Any(r=>x>=r.Left&&x<=r.Right);
    internal bool ApplySurvey(JsonNode? state,Action<string> sound){
        bool warped=Survey!=null&&state!=null&&Survey.Int("warp")!=state.Int("warp");
        var old=Markers.ToDictionary(m=>m.Str("id"),m=>m.Long("revision"));
        Survey=state;Markers=state.Rows("markers").ToArray();received=Environment.TickCount64;
        rows.Clear();closed.Clear();
        foreach(var n in (state.At("seen") as JsonArray??new JsonArray()).OfType<JsonArray>()){
            int y=n[0]!.GetValue<int>();
            if(!rows.TryGetValue(y,out var spans))rows[y]=spans=[];
            spans.Add((n[1]!.GetValue<int>(),n[2]!.GetValue<int>()));
        }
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
    void DrawMarkers(DrawingContext dc,Point origin,double size){
        if(Survey==null)return;
        bool Art(string asset,int index,Rect dest){
            if(!atlases.TryGetValue(asset,out var a))return false;
            if(!cache.TryGetValue((asset,index),out var frame)){
                frame=new CroppedBitmap(a.Image,new Int32Rect(index%a.Columns*a.Width,index/a.Columns*a.Height,a.Width,a.Height));
                frame.Freeze();cache[(asset,index)]=frame;
            }
            dc.DrawImage(frame,dest);return true;
        }
        foreach(var m in Markers){
            var (x,y)=Cell(m);
            int kind=m.Int("kind");var v=m.At("visual");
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
                DungeonGateArt.Paint(dc,box,style,m.Int("facing"),direction,amount,StoneOpening(x,y,style));
                continue;
            }
            var scale=kind==11?Math.Clamp(m.Num("scale",1),.1,10):1;
            if(scale!=1)dc.PushTransform(new ScaleTransform(scale,scale,box.X+size/2,box.Bottom));
            if(fade)dc.PushOpacity(Math.Clamp(1-amount,0,1));
            foreach(var part in m.Rows("spriteTiles").DefaultIfEmpty(m)){
                var r=box;r.Offset(part.At("offset").Int("x")*size,part.At("offset").Int("y")*size);
                dc.PushClip(new RectangleGeometry(r));r.Offset(dx,dy);
                int index=part.Int(part==m?"spriteIndex":"index");
                if(part.At("animation") is {} animation&&animation.At("frames") is JsonArray {Count:>0} frames)
                    index=frames[(int)((Environment.TickCount64-start)/Math.Max(1,animation.Int("frameMilliseconds"))%frames.Count)]!.GetValue<int>();
                if(!Art(m.Str("assetId"),index,r)){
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
                "copper_ore_vein"=>"fantasy_rocks_tall_01","wild_herb_patch"=>"hud_gui_resource_leaf",_=>null};
            var (x,y)=Cell(m);
            if(icon!=null&&x>=0&&y>=0&&Seen(x,y))
                yield return new(x,y,icon,radar.Bool("objectiveTarget"),radar.Bool("outsideRadar"));
        }
    }
    internal void Radar(DrawingContext dc,UiCatalog catalog,double w,double h){
        if(Survey.At("here") is not {} here||MainWindow.DesktopHudFrame(catalog,"hud_radar",w,h) is not {} box)return;
        if(Expanded)box=new Rect(.1*w,.15*h,.8*w,.65*h);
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
        foreach(var m in Markers){
            if(m.Int("kind")==10||m.Int("kind")==11&&m.Bool("opening"))continue;
            var (i,j)=Cell(m);double radius=Math.Max(2,step*.32);
            dc.DrawEllipse(Tint(m.Int("kind") switch{6 or 9=>0xffce60,11=>0xff955d,4=>m.Bool("blocked")?0xef7963:0x84c394,_=>0x68e4da}),null,new Point(left+(i+.5)*step,top+(j+.5)*step),radius,radius);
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
            if(node.Focus)dc.DrawEllipse(null,new Pen(Tint(0xffab39),2.5),at,size*.66,size*.66);
            if(outer)dc.DrawEllipse(null,new Pen(Tint(0xffcf68,210),1.5),at,size*.78,size*.78);
        }
        double dot=Math.Max(4,step*.46);
        dc.DrawEllipse(Brushes.White,null,new Point(left+x*step,top+y*step),dot,dot);
        dc.Pop();
    }
}
