using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    // WorldEventFogOverlayView uses the projected northern edge, even while panning.
    internal (Point Center,double Radius) EventCircle(JsonNode row){
        var anchor=EventAnchor(row);var center=Project(anchor,MapFocus());
        double meters=row.Num("fogRadiusMeters",45);
        if(!double.IsFinite(meters)||meters<=0)return (center,0);
        var north=new GeoPoint(anchor.Latitude+meters/111320d,anchor.Longitude);
        return (center,north.Valid?(Project(north,MapFocus())-center).Length:0);
    }

    BloomMist? mist,boneMist;
    void DrawEventFog(DrawingContext dc,double width,double height){
        if(dungeonZoom||InVillagePhase||Spectral)return;
        foreach(var row in FieldEvents){
            bool bone=IsBone(row);
            if(!bone&&!IsSlime(row))continue;
            var (center,r)=EventCircle(row);
            if(!double.IsFinite(r)||r<=1||center.X+r<0||center.Y+r<0||center.X-r>width||center.Y-r>height)continue;
            var fog=bone?(boneMist??=new BloomMist(catalog,true)):(mist??=new BloomMist(catalog));
            dc.PushTransform(new TranslateTransform(center.X,center.Y));
            dc.PushTransform(new ScaleTransform(r,r));
            dc.DrawDrawing(fog.Frame(row.Int("currentPhase"),Environment.TickCount64));
            dc.Pop();dc.Pop();
        }
        foreach(var row in FieldEvents.Where(IsBone))DrawGraves(dc,row);
    }
    internal const string GraveKey="world_event.bone_rising.grave";
    void DrawGraves(DrawingContext dc,JsonNode row){
        if(catalog.Art("world_event_bone_rising_grave") is not {} art)return;
        foreach(var p in row.Rows("props")){
            if(p.Str("visualAssetKey").Trim().ToLowerInvariant()!=GraveKey)continue;
            var point=new GeoPoint(p.Num("latitude",double.NaN),p.Num("longitude",double.NaN));
            if(!point.Valid)continue;
            var center=Project(point,MapFocus());
            double w=46*Math.Clamp(p.Num("presentationScale",1),.55,2),h=w*art.PixelHeight/art.PixelWidth;
            string state=p.Str("state").ToLowerInvariant();
            if(state=="active")dc.DrawEllipse(UiCatalog.Brush(null,"","#528F76CE"),null,
                new Point(center.X,center.Y-h*.08),w*.48,w*.48);
            dc.PushOpacity(state=="active"?1:state=="spent"?135/255d:215/255d);
            dc.PushTransform(new ScaleTransform(-1,1,center.X,center.Y));
            dc.DrawImage(art,new Rect(center.X-w/2,center.Y-h*.72,w,h));dc.Pop();dc.Pop();
        }
    }

    internal static bool IsSlime(JsonNode e)=>e.Str("eventDefinitionId").Trim().Equals("world_event.minor.slime_bloom.v1",StringComparison.OrdinalIgnoreCase);
}

// Android's normalized cloud specs are imported by Sync-Presentation.cjs.
internal sealed class BloomMist
{
    sealed record Cloud(ImageSource Art,double X,double Y,double DriftX,double DriftY,double Width,double Height,
        double Period,double Offset,double Direction,double Alpha,double Rotation);
    readonly Cloud[] clouds;
    readonly DrawingGroup[] layers=[new(),new(),new()];
    readonly long[] updated=[-83,-83,-83];
    readonly RadialGradientBrush baseMist=new();
    readonly EllipseGeometry footprint=new(new Point(),1,1);
    readonly bool bone;
    internal BloomMist(UiCatalog catalog,bool bone=false){
        this.bone=bone;
        void Stop(double at,byte a,byte r,byte g,byte b)=>baseMist.GradientStops.Add(new(Color.FromArgb(a,r,g,b),at));
        Stop(0,82,27,73,43);Stop(.48,68,35,95,52);Stop(.72,40,44,112,62);Stop(.88,15,55,128,70);Stop(1,0,0,0,0);
        if(bone)foreach(var stop in baseMist.GradientStops)stop.Color=Color.FromArgb(stop.Color.A,69,72,96);
        baseMist.Freeze();footprint.Freeze();
        // Apply Android SRC_ATOP once per distinct texture, retaining its alpha.
        var textures=new Dictionary<string,ImageSource?>();
        ImageSource? Texture(string kind){
            if(textures.TryGetValue(kind,out var cached))return cached;
            var bitmap=catalog.Art("world_event_fog_billow_"+kind);
            if(!bone||bitmap==null)return textures[kind]=bitmap;
            var tint=UiCatalog.Brush(null,"",kind switch{"dark"=>"#302744","body"=>"#5B5C7C",_=>"#97AABE"});
            var image=new DrawingGroup{OpacityMask=new ImageBrush(bitmap)};
            using(var canvas=image.Open())canvas.DrawRectangle(tint,null,new Rect(0,0,bitmap.PixelWidth,bitmap.PixelHeight));
            var tinted=new DrawingImage(image);tinted.Freeze();return textures[kind]=tinted;
        }
        clouds=AndroidPresentation.Data.At("fog")!.AsArray().OfType<JsonArray>().Select(row=>{
            double N(int i)=>row[i]!.GetValue<double>();
            var bitmap=Texture(row[0]!.GetValue<string>());
            return bitmap==null?null:new Cloud(bitmap,N(1),N(2),N(3),N(4),N(5),N(6),N(7),N(8),N(9),N(10),N(11));
        }).OfType<Cloud>().ToArray();
    }
    internal int Count=>clouds.Length;
    internal Drawing Frame(int phase,long now){
        int index=Math.Clamp(phase,1,3)-1;
        var layer=layers[index];
        if(now-updated[index]<83)return layer;
        updated[index]=now;
        double alpha=bone?.70+.1*index:index switch{0=>.84,1=>.94,_=>1};
        double motion=index switch{0=>.92,1=>1,_=>1.10};
        using var dc=layer.Open();
        dc.PushClip(footprint);
        dc.PushOpacity(((bone?88:104)+index*14)/255d);
        dc.DrawRectangle(baseMist,null,new Rect(-1,-1,2,2));dc.Pop();
        foreach(var c in clouds){
            long period=Math.Max(4000,(long)(c.Period/motion));
            double angle=Math.Tau*((now+(long)(period*c.Offset))%period)/period*c.Direction;
            double cross=angle*.57+c.Offset*Math.Tau;
            double x=c.X+c.DriftX*(Math.Sin(angle)+Math.Sin(cross)*.22);
            double y=c.Y+c.DriftY*(Math.Cos(angle*.83)+Math.Cos(cross*.71)*.20);
            double breath=Math.Sin(angle*.63+c.Offset*Math.PI)*.055;
            double w=c.Width*(1+breath),h=c.Height*(1-breath);
            dc.PushTransform(new RotateTransform(Math.Sin(angle*.41+c.Offset*3)*c.Rotation,x,y));
            dc.PushOpacity((int)(c.Alpha*alpha)/255d);
            dc.DrawImage(c.Art,new Rect(x-w/2,y-h/2,w,h));dc.Pop();dc.Pop();
        }
        dc.Pop();
        return layer;
    }
}
