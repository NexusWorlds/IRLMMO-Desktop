using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Visuals;

// WPF counterpart to VisualFx for sprite frames and the standalone editor stage.
// Sync-Content imports this file. Equipment uses the shared Java renderer directly.
internal sealed record ActorEffect(
    [property:JsonPropertyName("kind")]string Kind,
    [property:JsonPropertyName("color")]string Color,
    [property:JsonPropertyName("x")]int X,
    [property:JsonPropertyName("y")]int Y,
    [property:JsonPropertyName("size")]int Size,
    [property:JsonPropertyName("speed")]int Speed,
    [property:JsonPropertyName("opacity")]int Opacity,
    [property:JsonPropertyName("density")]int Density,
    [property:JsonPropertyName("behind")]bool Behind,
    [property:JsonPropertyName("rotation"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]int Rotation=0,
    [property:JsonPropertyName("fireLength"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]int? FireLength=null,
    [property:JsonPropertyName("coreColor"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]string? CoreColor=null,
    [property:JsonPropertyName("curve"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]int Curve=0,
    [property:JsonPropertyName("attackOnly"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]bool AttackOnly=false,
    [property:JsonPropertyName("second"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]ActorEffect? Second=null,
    [property:JsonPropertyName("spread"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]int? Spread=null,
    [property:JsonPropertyName("lifetime"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]int? Lifetime=null,
    [property:JsonPropertyName("endColor"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]string? EndColor=null)
{
    internal static readonly string[] Kinds=["fire","frost","lightning","smoke","sparkles","glow","trail","orbit","snow","hearts","leaves","bats","bubbles","butterflies","heartorbit","swirl","lights","rainbow"];
    internal static ActorEffect? Read(JsonNode? node,bool layer=true)
    {
        if(node is not JsonObject obj || obj.Count!=9+new[]{"second","spread","lifetime","endColor"}.Count(obj.ContainsKey)+(obj.ContainsKey("coreColor")?1:0)+(obj.ContainsKey("rotation")?1:0)+(obj.ContainsKey("fireLength")?1:0)
            || !new[]{"kind","color","x","y","size","speed","opacity","density","behind"}.All(obj.ContainsKey))return null;
        try {
            if(obj.ContainsKey("second") && (!layer || Read(obj["second"],false) is null or {Kind:"trail"}))return null;
            var p=node.Deserialize<ActorEffect>();
            if(obj.ContainsKey("spread") && p?.Spread is not (>=10 and <=300) ||
               obj.ContainsKey("lifetime") && p?.Lifetime is not (>=25 and <=400) ||
               obj.ContainsKey("endColor") && (p?.EndColor is not {Length:7} hex || hex[0]!='#' || !hex.Skip(1).All(Uri.IsHexDigit)))return null;
            return p!=null && Kinds.Contains(p.Kind) && p.Color is {Length:7} s && s[0]=='#' && s.Skip(1).All(Uri.IsHexDigit)
                && (!obj.ContainsKey("coreColor") || p.CoreColor is {Length:7} core && core[0]=='#' && core.Skip(1).All(Uri.IsHexDigit))
                && p.Rotation is >=-180 and <=180 && (!obj.ContainsKey("fireLength") || p.Kind=="fire" && p.FireLength is >=10 and <=200)
                && p.X is >=-140 and <=140 && p.Y is >=-140 and <=140 && p.Size is >=25 and <=250
                && p.Speed is >=25 and <=250 && p.Opacity is >=5 and <=100 && p.Density is >=1 and <=18?p:null;
        } catch(JsonException){return null;}
    }
}

internal sealed class ActorPainter(ActorEffect fx)
{
    static readonly Brush[] Spectrum=new[]{"#FF4964","#FFA23B","#FFED62","#66EA94","#60DDFF","#9D7AFF"}.Select(s=>(Brush)Brush(s)).ToArray();
    static readonly Brush Wire=Brush("#235644"),Body=Brush("#563744");
    readonly SolidColorBrush initial=Brush(fx.Color),end=Brush(fx.EndColor??fx.Color);
    readonly SolidColorBrush core=Brush(fx.CoreColor??(fx.Kind=="fire"?"#FFEF98":"#FFFFFF"));
    private static SolidColorBrush Brush(string hex){
        var result=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));result.Freeze();return result;
    }
    readonly ActorPainter? second=fx.Second==null?null:new(fx.Second);
    internal void Layer(DrawingContext dc,Rect box,long ms,bool behind,bool reduced=false){
        if(fx.Behind==behind)Draw(dc,box,ms);
        if(!reduced && fx.Second?.Behind==behind)second?.Draw(dc,box,ms);
    }
    private readonly Queue<(Point Position,long Time)> trail=new();
    internal void Draw(DrawingContext dc,Rect box,long ms)
    {
        double unit=Math.Min(box.Width,box.Height)/200, x=box.X+box.Width/2+unit*fx.X,y=box.Y+box.Height/2-unit*fx.Y;
        if(unit<=0 || !double.IsFinite(unit))return;
        if(fx.Rotation==0){Paint(dc,box,ms,unit,x,y);return;}
        dc.PushTransform(new RotateTransform(fx.Rotation,x,y));
        try {Paint(dc,box,ms,unit,x,y);} finally {dc.Pop();}
    }
    private void Paint(DrawingContext dc,Rect box,long ms,double unit,double x,double y)
    {
        var spread=(fx.Spread??100)*.01;var life=(fx.Lifetime??100)*.01;
        var s=unit*fx.Size/100;var t=ms*fx.Speed/(100000d*life);
        var colour=initial;
        if(fx.EndColor!=null){
            var f=.5-.5*Math.Cos(ms*fx.Speed/50000d);
            byte Mix(byte a,byte b)=>(byte)Math.Round(a+(b-a)*f);
            var a=initial.Color;var b=end.Color;
            colour=new SolidColorBrush(Color.FromRgb(Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B)));colour.Freeze();
        }
        void Line(double ax,double ay,double bx,double by,double width,double alpha,Brush? brush=null)
        {
            if(alpha<=0 || width<=0)return;
            dc.PushOpacity(Math.Min(1,fx.Opacity*.01*alpha));
            brush??=colour;
            if(ax==bx && ay==by)dc.DrawEllipse(brush,null,new Point(ax,ay),width/2,width/2);
            else {
                var pen=new Pen(brush,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                pen.Freeze();dc.DrawLine(pen,new Point(ax,ay),new Point(bx,by));
            }
            dc.Pop();
        }
        void Glow(double r,double power){
            for(int j=4;j>=1;j--)Line(x,y,x,y,r*j*.5,power*(5-j)*.1);
        }
        if(fx.Kind=="glow"){Glow(s*spread*(24+fx.Density+4*Math.Sin(t*4)),.82);return;}
        if(fx.Kind=="trail"){
            while(trail.Count>0 && (trail.Count>=fx.Density || ms-trail.Peek().Time>48000*life/fx.Speed))trail.Dequeue();
            var point=new Point(x,y);
            Point? previous=null;
            foreach(var p in trail){
                double a=1-(ms-p.Time)*fx.Speed/(48000d*life);
                if(previous is {} q && (q-p.Position).Length<box.Width)
                    Line(q.X,q.Y,p.Position.X,p.Position.Y,s*9*a,a*.62);
                previous=p.Position;
            }
            trail.Enqueue((point,ms));Glow(s*8,.65);return;
        }
        if(fx.Kind=="lightning"){
            var step=Math.Floor(t*11);
            for(int j=0;j<1+(fx.Density-1)/6;j++){
                double angle=step*2.4+j*2.1,ax=x,ay=y;
                for(int k=1;k<=6;k++){
                    double side=Math.Sin(step*3.5+k*41.2+j)*6;
                    double bx=x+s*(Math.Cos(angle)*k*6*spread-Math.Sin(angle)*side),by=y-s*(Math.Sin(angle)*k*6*spread+Math.Cos(angle)*side);
                    Line(ax,ay,bx,by,5*s,.44);
                    Line(ax,ay,bx,by,1.6*s,.96,core);ax=bx;ay=by;
                }
            }
            return;
        }
        if(fx.Kind=="fire")Glow(17*s,.58);
        for(int i=0;i<fx.Density;i++){
            double f=t*(.72+i%5*.09)+i*.618034,p=f-Math.Floor(f),fade=Math.Sin(Math.PI*p),lane=Math.Sin(i*43.17);
            double ax=x+s*lane*18*spread,ay=y-s*(p*46-12);
            switch(fx.Kind){
                case "fire":
                    ax=x+s*(lane*12*spread*(1-p)+Math.Sin(i+t*8)*p*6);ay=y-s*(p*(34+lane*9)-4);
                    Line(ax,ay,ax+s*2*Math.Sin(i+t*7),ay-s*7,s*(12-10*p),.92*fade);
                    Line(ax,ay,ax,ay-s*4,s*(7-6*p),fade*(1-p),core);
                    break;
                case "snow":
                    ax+=s*11*Math.Sin(i+t*2);ay=y-s*(40-80*p);
                    Line(ax,ay,ax,ay,s*(3+lane),fade);break;
                case "rainbow":{
                    double phase=t*3+i*.29;
                    ax=x+s*spread*(p-.5)*64;ay=y-s*(lane*3+Math.Sin(phase)*8+18*p);
                    Line(ax,ay,ax-8*s,ay+3*s,3.7*s,fade,Spectrum[i%6]);break;
                }
                case "lights":{
                    double u=fx.Density==1?0:2d*i/(fx.Density-1)-1;
                    ax=x+u*s*32*spread;ay=y-s*15*u*u;
                    if(i>0){double v=u-2d/(fx.Density-1);Line(x+v*s*32*spread,y-s*15*v*v,ax,ay,s,.95,Wire);}
                    Line(ax,ay,ax,ay+3*s,s*5,.67+.3*Math.Sin(t*5+i*3),Spectrum[i%6]);break;
                }
                case "swirl":{
                    double theta=t*4+i*2*Math.PI/fx.Density;
                    ax=x+Math.Cos(theta)*s*spread*24;ay=y-s*(Math.Sin(theta)*8+lane*6);
                    Line(ax,ay,ax+3*s,ay-4*s,s*5,.9,i%2==0?colour:core);break;
                }
                case "butterflies":{
                    double wing=s*(2+3*Math.Abs(Math.Sin(t*12+i)));
                    ax+=Math.Sin(t*2+i)*7*s;
                    for(int j=-1;j<=1;j+=2){
                        Line(ax,ay,ax+j*wing,ay-4*s,4*s,fade);
                        Line(ax,ay,ax+j*wing*.8,ay+2*s,3*s,fade,core);
                    }
                    Line(ax,ay-3*s,ax,ay+2*s,s*1.5,fade,Body);break;
                }
                case "heartorbit":
                case "hearts":
                    if(fx.Kind=="heartorbit"){
                        double theta=t*2+i*2*Math.PI/fx.Density;
                        ax=x+Math.Cos(theta)*s*spread*20;ay=y-Math.Sin(theta)*s*13;fade=.84;
                    }
                    Line(ax-3*s,ay,ax,ay+4*s,5*s,fade);Line(ax+3*s,ay,ax,ay+4*s,5*s,fade);break;
                case "leaves":
                    ax+=s*9*Math.Sin(i+t*3);ay=y-s*(32-65*p);
                    Line(ax,ay,ax+6*s*Math.Cos(i+t*4),ay-6*s,4*s,fade);break;
                case "bats":
                    double flap=6*s*Math.Sin(i+t*13);
                    for(int j=-1;j<=1;j+=2){
                        Line(ax,ay,ax+j*4*s,ay-flap,3*s,fade);
                        Line(ax+j*4*s,ay-flap,ax+j*8*s,ay-flap+s*2,2*s,fade);
                    } break;
                case "bubbles":
                    ax+=s*6*Math.Sin(i+t*4);
                    Line(ax,ay,ax,ay,s*(7+6*p),.42*fade);
                    Line(ax-2*s,ay-2*s,ax-2*s,ay-2*s,2*s,fade,core);break;
                case "frost":
                    ax+=s*5*Math.Sin(i+t*3);ay=y-s*(28-50*p);
                    for(int j=0;j<3;j++){
                        double u=Math.Cos(j*1.047+t)*s*4,v=Math.Sin(j*1.047+t)*s*4;
                        Line(ax-u,ay+v,ax+u,ay-v,1.6*s,fade);
                    }
                    break;
                case "smoke":
                    ax+=s*9*Math.Sin(t*2+i);Line(ax,ay,ax,ay,s*(9+21*p),.24*fade);break;
                case "orbit":
                    double a=t*2+i*2*Math.PI/fx.Density;
                    ax=x+s*35*spread*Math.Cos(a);ay=y-s*16*spread*Math.Sin(a);
                    Line(ax,ay,ax,ay,s*(5+2*Math.Sin(a)),.85);break;
                default:
                    double r=fade*fade*6*s;
                    Line(ax-r,ay,ax+r,ay,1.7*s,fade);Line(ax,ay-r*1.4,ax,ay+r*1.4,1.7*s,fade);
                    Line(ax,ay,ax,ay,2*s,fade,core);break;
            }
        }
    }
}
