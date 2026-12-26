using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed record NpcActorInfo(string Role,string Description,double Reach,bool CanTalk,bool CanInspect,string Quest,string DefinitionId="")
{
    public static NpcActorInfo Parse(JsonNode n)=>new(n.Str("role","NPC"),n.Str("description"),Math.Max(1,n.Num("interactionRadiusMeters",12)),n.Bool("canTalk"),(n.At("canInspect")==null||n.Bool("canInspect")),n.Str("questIndicator","none"),n.Str("npcDefinitionId"));
    public bool InReach(WorldActor actor,GeoPoint local)=>local.Valid&&actor.Point.Valid&&local.Distance(actor.Point)<=Reach;
    // Desktop can select an actor a little further away without granting any
    // extra server-authorized interaction distance.
    public double SelectionReach=>Reach+Math.Clamp(Reach*.25,2,4);
    public bool InSelectionReach(WorldActor actor,GeoPoint local)=>local.Valid&&actor.Point.Valid&&local.Distance(actor.Point)<=SelectionReach;
}
internal sealed record MapAction(string Id,string Label,bool Enabled);

// Port of Android RadialMenuGeometry/RadialMenuStyle, consuming the identical
// editor document and embedded images. The centre never drifts off its actor.
internal sealed class ActorRadialMenu(UiCatalog catalog)
{
    const string Doc="RadialMenu.editor.json";
    JsonNode Theme=>catalog.Document(Doc);
    double Inner=>Math.Clamp(Theme.Num("innerRadius",62),40,90);
    public double Radius(Point center,double w,double h)
    {
        double min=Math.Clamp(Theme.Num("minimumOuterRadius",108),Inner+36,180);
        double preferred=Math.Clamp(Theme.Num("preferredOuterRadius",140),min,200);
        double margin=Math.Clamp(Theme.Num("safeMargin",10),0,30);
        return Math.Min(preferred,Math.Max(min,Math.Min(Math.Min(center.X,w-center.X),Math.Min(center.Y,h-center.Y))-margin));
    }
    static double Start(int count,int i)=>count==2?(i==0?90:-90):-90-180.0/count+360.0*i/count;
    static double Norm(double d)=>(d%360+360)%360;
    internal int Hit(Point p,Point center,double r,int count)
    {
        if(count==0||(p-center).Length<Inner||(p-center).Length>r)return -1;
        double angle=Norm(Math.Atan2(p.Y-center.Y,p.X-center.X)*180/Math.PI);
        for(int i=0;i<count;i++)if(Norm(angle-Start(count,i))<360.0/count)return i;
        return -1;
    }
    public ImageSource? Icon(string id)
    {
        var map=Theme.At("actions");var key=map.Str(id,map.Str(id.Split(':')[0],id=="world_buffs"?"star":id=="admin"?"gear":"target"));
        return catalog.Image(Doc,key)??catalog.Image(Doc,"target");
    }
    static Point At(Point c,double r,double degrees)=>new(c.X+r*Math.Cos(degrees*Math.PI/180),c.Y+r*Math.Sin(degrees*Math.PI/180));
    static Geometry Sector(Point c,double inner,double outer,double start,double sweep)
    {
        if(sweep>=359.999)return new CombinedGeometry(GeometryCombineMode.Exclude,new EllipseGeometry(c,outer,outer),new EllipseGeometry(c,inner,inner));
        var geo=new StreamGeometry();
        using(var ctx=geo.Open()){
            ctx.BeginFigure(At(c,outer,start),true,true);
            ctx.ArcTo(At(c,outer,start+sweep),new Size(outer,outer),0,sweep>180,SweepDirection.Clockwise,true,false);
            ctx.LineTo(At(c,inner,start+sweep),true,false);
            ctx.ArcTo(At(c,inner,start),new Size(inner,inner),0,sweep>180,SweepDirection.Counterclockwise,true,false);
        }geo.Freeze();return geo;
    }
    // NearbyPlayerRadialMenuView.splitLabel. Keep the class on the second
    // line even where WPF would wrap a long role onto a third line.
    internal static string SplitLabel(string label,double width,Func<string,double> measure){
        string Fit(string value){
            if(measure(value)<=width)return value;
            while(value.Length>0&&measure(value+".")>width)value=value[..^1];
            return value.TrimEnd()+".";
        }
        var words=label.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(words.Length<2)return Fit(label);
        if(!label.Contains('\n')&&measure(label)<=width)return label;
        double best=double.MaxValue;string result="";
        for(int i=1;i<words.Length;i++){
            string first=string.Join(' ',words[..i]),second=string.Join(' ',words[i..]);
            double a=measure(first),b=measure(second);
            double score=Math.Max(0,Math.Max(a,b)-width)*10+Math.Abs(a-b);
            if(score>=best)continue;
            best=score;result=Fit(first)+"\n"+Fit(second);
        }
        return result;
    }
    Color ColorAt(string name,string fallback)=>WebsiteTheme.Radial(((SolidColorBrush)UiCatalog.Brush(Theme.At("colors"),name,fallback)).Color);
    public void Draw(DrawingContext dc,Point center,double r,IReadOnlyList<MapAction> actions,int pressed,double dpi)
    {
        int count=actions.Count;if(count==0)return;double sweep=360.0/count;
        double gap=count==1?0:Math.Min(Theme.Num("gapDegrees",2.5),sweep*.15),rim=Theme.Num("rimWidth",2);
        for(int i=0;i<count;i++)
        {
            var a=actions[i];bool down=pressed==i&&a.Enabled;var sector=Sector(center,Inner,r,Start(count,i)+gap/2,sweep-gap);
            var inner=ColorAt(!a.Enabled?"disabledInner":down?"pressedInner":i%2==0?"inner":"alternateInner","#11201F");
            var outer=ColorAt(!a.Enabled?"disabledOuter":down?"pressedOuter":i%2==0?"outer":"alternateOuter","#314840");
            var shadow=ColorAt("shadow","#37251C");var highlight=ColorAt("highlight","#F2CF89");
            var edge=ColorAt(!a.Enabled?"disabledEdge":down?"highlight":"edge","#B78148");
            var gradient=new RadialGradientBrush{MappingMode=BrushMappingMode.Absolute,Center=center,GradientOrigin=center,RadiusX=r,RadiusY=r};
            gradient.GradientStops.Add(new(inner,0));gradient.GradientStops.Add(new(inner,Inner/r));gradient.GradientStops.Add(new(outer,.94));gradient.GradientStops.Add(new(shadow,1));
            dc.DrawGeometry(gradient,new Pen(new SolidColorBrush(shadow),rim*1.8),sector);
            dc.DrawGeometry(null,new Pen(new SolidColorBrush(edge),rim),sector);
            dc.PushClip(sector);var bevel=highlight;bevel.A=(byte)(down?255:132);dc.DrawGeometry(null,new Pen(new SolidColorBrush(a.Enabled?bevel:edge),rim*.42),sector);
            double degrees=Start(count,i)+sweep/2,rad=degrees*Math.PI/180,mid=(Inner+r)/2,c=Math.Cos(rad),s=Math.Sin(rad);
            double band=r-Inner-2*(rim+2),chord=2*mid*Math.Sin(Math.Min(sweep-gap,180)*Math.PI/360);
            double icon=Math.Min(Theme.Num("iconSize",32),Math.Min(band*.53,chord*.52)),font=Math.Min(Theme.Num("labelSize",11),Math.Min(band*.23,chord*.21));
            double width=Math.Min(Theme.Num("labelWidth",76),Math.Min(chord*.84,band/Math.Max(.58,Math.Abs(c)))),spacing=Theme.Num("iconLabelGap",3);
            for(int k=0;k<30;k++){
                double halfW=Math.Max(icon,width)/2,halfH=(icon+spacing+font*2.2)/2;
                double near=Math.Sqrt(Math.Pow(Math.Max(0,Math.Abs(mid*c)-halfW),2)+Math.Pow(Math.Max(0,Math.Abs(mid*s)-halfH),2));
                bool fit=true;foreach(double x in new[]{-halfW,halfW})foreach(double y in new[]{-halfH,halfH}){
                    var q=new Vector(mid*c+x,mid*s+y);double delta=Math.Abs(Math.IEEERemainder(Math.Atan2(q.Y,q.X)*180/Math.PI-degrees,360));
                    if(q.Length>r-rim-1||sweep-gap<359&&delta>(sweep-gap)/2)fit=false;
                }
                if(near>=Inner+rim+1&&fit)break;
                width*=.96;icon*=.97;font*=.98;spacing*=.95;
            }
            var face=new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.Bold,FontStretches.Condensed);
            string label=a.Label;
            double labelWidth=width;
            if(label.Contains('\n')){
                double Measure(string line)=>new FormattedText(line,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,Math.Max(6,font),Brushes.White,dpi).Width;
                // Segoe UI may resolve Condensed to regular width. Fit Android's
                // condensed two-line text inside the existing editor label box.
                labelWidth=Math.Clamp(label.Split('\n').Max(Measure)+1,width,width*1.38);
                label=SplitLabel(label,labelWidth,Measure);
            }
            var text=new FormattedText(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,Math.Max(6,font),new SolidColorBrush(ColorAt(a.Enabled?"label":"disabledLabel","#FFF0CC")),dpi){MaxTextWidth=Math.Max(10,labelWidth),MaxLineCount=2,TextAlignment=TextAlignment.Center,Trimming=TextTrimming.CharacterEllipsis};
            var pos=At(center,mid,degrees);double top=pos.Y-(icon+spacing+text.Height)/2,iy=top+icon/2;
            dc.DrawEllipse(new SolidColorBrush(ColorAt("iconPlate","#11201E")),new Pen(new SolidColorBrush(edge),.85),new(pos.X,iy),icon*.55,icon*.55);
            if(Icon(a.Id) is {} bitmap){
                if(!a.Enabled)dc.PushOpacity(.53);
                dc.DrawImage(bitmap,new Rect(pos.X-icon*.46,iy-icon*.46,icon*.92,icon*.92));if(!a.Enabled)dc.Pop();
            }
            if(labelWidth>width)dc.PushTransform(new ScaleTransform(width/labelWidth,1,pos.X,pos.Y));
            dc.DrawText(text,new Point(pos.X-labelWidth/2,top+icon+spacing));
            if(labelWidth>width)dc.Pop();
            dc.Pop();
        }
    }
    internal static IReadOnlyList<MapAction> Actions(WorldActor actor,GeoPoint local)=>actor.Kind switch
    {
        "training"=>[new("engage","Engage",actor.DummyRadius>0&&local.Distance(actor.Point)<=actor.DummyRadius),new("close","Close",true)],
        "veilkeeper" when actor.Keeper is {} keeper=>keeper.Actions(actor,local),
        "npc" when actor.Npc is {} n=>new MapAction[]{new("talk",!n.CanTalk?"Unavailable":!n.InReach(actor,local)?"Move Closer":"Talk",n.CanTalk&&n.InReach(actor,local)),new("inspect","Inspect",n.CanInspect&&n.InReach(actor,local)),new("close","Close",true)},
        "player"=>new MapAction[]{new("inspect","Inspect",actor.AppearanceVersion.Length>0&&actor.EquipmentVersion.Length>0),new("social","Social",actor.AppearanceVersion.Length>0&&actor.EquipmentVersion.Length>0),new("close","Close",true)},
        "creature" when actor.Creature is {} c=>[new(c.ActiveEncounter.Length>0?"assist":"engage",c.ActiveEncounter.Length>0?"Assist":"Engage",c.CanFight(actor,local)),new("close","Close",true)],
        _=>[]
    };
}

