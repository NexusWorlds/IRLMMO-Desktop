using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Text.Json.Serialization;

namespace IRLMMO.Desktop;

public sealed class MapLighting
{
    public string Mode {get;set;}="Outdoor";
    public bool Ambience {get;set;}
    public int Day {get;set;}=100;
    public int Night {get;set;}=SceneSun.NightBrightness;
}

public sealed record SceneLight
{
    public int Day {get;set;}=100;
    public int Night {get;set;}=100;
    public string Color {get;set;}="Firelight";
    public string Motion {get;set;}="Steady";
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? Flicker {get;set;}
    [JsonIgnore] public string LightEffect=>string.IsNullOrEmpty(Flicker) ? (Motion=="Steady" ? "Steady" : "Pulse") : Flicker;
    [JsonIgnore] public string FlameAnimation=>Motion is "Flame" or "Hearth" ? Motion : "None";
    public double X {get;set;}=.5;
    public double Y {get;set;}=.5;
    public double Radius {get;set;}=4;
    public int Seed {get;set;}
    public static SceneLight? Existing(string? asset,int index){
        if(asset=="eb1d3ada3cc7594c9523f7fb5a2fe4d0173294dacd5d1a89a16452172500cb3c_64x64" && index is 127 or 191)
            return new(){Day=0,Night=100,Radius=3.25,Motion="Pulse"};
        if(asset=="0d2f4b88e5d811b4f544baecf41358d7eaf26ab1f8b5e4beccbc52bf088872d2_64x64" && index==0)
            return new(){Day=70,Night=105,Radius=3,Motion="Pulse"};
        return null;
    }

}

// Matched by Android WorldLight. Preview time is never serialized with a map.
internal static class SceneSun
{
    internal static bool Bright,Subtle,Steady;
    internal const int NightBrightness=45;
    internal static double Power=>Subtle?.55:1;
    internal static double Darkness(double minute){
        double t=minute<10?1-minute/10:minute<75?0:minute<85?(minute-75)/10:1;
        return t*t*(3-2*t);
    }
    static SolidColorBrush Brush(byte a,byte r,byte g,byte b)=>new(Color.FromArgb(a,r,g,b));
    internal static double Shade(DrawingContext dc,Rect bounds,double minute,MapLighting? config=null){
        var mode=config?.Mode;
        var t=mode=="Fixed"?0:Darkness(minute);
        var day=Math.Clamp(config?.Day??100,45,100);
        var night=Math.Clamp(config?.Night??NightBrightness,25,100);
        var influence=mode=="Indoor"?.35:1;
        var dim=(100-day+(day-night)*t*influence)/100;
        if(dim>0)dc.DrawRectangle(Brush((byte)Math.Round(255*dim*(Bright?.48:1)),9,20,66),null,bounds);
        return t;
    }
    internal static void Pool(DrawingContext dc,Point p,double radius,double strength,int rgb=0xffb548){
        if(radius<=0||strength<=0)return;
        var color=Color.FromArgb((byte)Math.Clamp(Math.Round(82*strength*Power),0,225),(byte)(rgb>>16),(byte)(rgb>>8),(byte)(rgb&255));
        var edge=color;edge.A=0;
        dc.DrawEllipse(new RadialGradientBrush(color,edge),null,p,radius,radius);
    }
    static double Sway(double t)=>.65*Math.Sin(t)+.35*Math.Sin(t*2.31);
    internal static double Variation(string profile,double t)=>profile switch {
        "Pulse"=>.12*Sway(t),
        "Candle"=>.08*Math.Sin(t*.73)+.05*Math.Sin(t*2.83)+.03*Math.Sin(t*4.19),
        "Torch"=>.16*Math.Sin(t*1.43)+.09*Math.Sin(t*3.17),
        "Hearth"=>.13*Math.Sin(t*.39)+.07*Math.Sin(t*.89)+.04*Math.Sin(t*2.09),
        _=>0
    };
    internal static void Source(DrawingContext dc,SceneLight s,Point origin,double size,double phase,long ms,Rect clip,bool guide=false){
        var x=origin.X+Math.Clamp(s.X,-32,32)*size;
        var y=origin.Y+Math.Clamp(s.Y,-32,32)*size;
        var radius=Math.Clamp(s.Radius,.25,24)*size;
        if(x+radius<clip.Left||x-radius>clip.Right||y+radius<clip.Top||y-radius>clip.Bottom)return;
        var day=Math.Clamp(s.Day,0,200);
        var strength=(day+(Math.Clamp(s.Night,0,200)-day)*phase)/100;
        var p=new Point(x,y);
        if(guide){
            dc.DrawEllipse(null,new Pen(Brushes.Gold,1){DashStyle=DashStyles.Dash},p,radius,radius);
            dc.DrawEllipse(Brushes.White,new Pen(Brushes.DarkOrange,2),p,4,4);
        }
        if(strength<=0)return;
        var rgb=s.Color switch{"Arcane"=>0xc055ff,"Frost"=>0x61ddff,"Nature"=>0x6af082,_=>0xffc46b};
        var time=(Steady?0:ms)*.009+s.Seed*.017;
        var variation=Steady?0:Variation(s.LightEffect,time);
        Pool(dc,p,radius,strength*(1+variation),rgb);
        if(s.FlameAnimation=="None")return;
        var wave=Steady?0:Sway(time);
        var n=s.FlameAnimation=="Hearth"?5:1;
        for(int i=0;i<n;i++){
            var dx=x+(i-n/2)*size*.115;
            var h=size*(n==1?.23:.36)*(1+.24*Math.Sin(time+i*4))*Math.Min(1,strength*4);
            var bend=.18*h*wave;
            var flame=new StreamGeometry();
            using(var g=flame.Open()){
                g.BeginFigure(new(dx,y),true,true);
                g.BezierTo(new(dx-h*.56,y-h*.18),new(dx+h*.09,y-h*.6),new(dx+bend,y-h),true,false);
                g.BezierTo(new(dx+h*.22,y-h*.55),new(dx+h*.58,y-h*.13),new(dx,y),true,false);
            }
            dc.DrawGeometry(Brush((byte)(245*Math.Min(1,strength*4)),255,126,30),null,flame);
            dc.DrawEllipse(Brush((byte)(255*Math.Min(1,strength*4)),255,244,160),null,new(dx,y-h*.26),h*.112,h*.26);
        }
    }
}

internal static class WorldLight
{
    static long serverOffset=long.MinValue;
    static readonly string path=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO","Desktop","scene-lighting.json");
    static HashSet<string> options=[];
    internal static bool Enabled(string key)=>options.Contains(key)!=(key=="carryLight");
    internal static void Load(){
        try{if(System.IO.File.Exists(path))options=System.Text.Json.JsonSerializer.Deserialize<HashSet<string>>(System.IO.File.ReadAllText(path))??[];}
        catch(Exception e)when(e is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException){options=[];}
        Apply();
    }
    static void Apply(){
        SceneSun.Bright=Enabled("brightNight");SceneSun.Subtle=Enabled("softLight");SceneSun.Steady=Enabled("steadyLight");
    }
    internal static void Toggle(string key,bool save){
        if(!options.Add(key))options.Remove(key);
        Apply();
        if(!save)return;
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(options));
    }
    internal static void Sync(DateTimeOffset? date){
        if(date is not {} value)return;
        long next=value.ToUnixTimeMilliseconds()-Environment.TickCount64;
        if(serverOffset==long.MinValue||Math.Abs(next-serverOffset)>3000)serverOffset=next;
    }
    internal static double Minute=>WorldSky.Minute??((serverOffset==long.MinValue?DateTimeOffset.UtcNow.ToUnixTimeMilliseconds():serverOffset+Environment.TickCount64)%7200000)/60000d;
    internal static volatile string? Owner,Bearer;
    internal static async Task Enter(GameApi? api,string id,CancellationToken ct){
        if(Owner==id)return;
        Owner=id;Bearer=null;
        if(api==null)return;
        try{await api.GetAsync("/api/game/world/inventory",ct);}
        catch(Exception){/* Inventory refresh will retry when the bag opens. */}
    }
    internal static double LampPower(double t)=>Owner==null || Bearer!=Owner || !Enabled("carryLight")?0:
        Enabled("autoLight")?.98*t:.28+.7*t;
    internal static void Personal(DrawingContext dc,Point p,double radius){
        SceneSun.Pool(dc,p,radius,LampPower(SceneSun.Darkness(Minute)));
    }
    internal static void Street(DrawingContext dc,ImageSource lamp,double x,double y,double h,double t){
        double half=.5*h*lamp.Width/lamp.Height;
        SceneSun.Pool(dc,new(x,y),h*1.58,t*.86);
        dc.DrawImage(lamp,new Rect(x-half,y-h,2*half,h));
        SceneSun.Pool(dc,new(x+half*.5,y-.56*h),h*.58,t*1.55);
    }
}

internal sealed partial class DungeonMap
{
    MapLighting? sky;
    internal bool OutdoorAmbience=>sky?.Ambience==true;
    readonly List<(SceneLight Light,int X,int Y,double Offset)> lighting=[];
    void ReadLighting(JsonNode map){
        var settings=new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        sky=map.At("lighting")?.Deserialize<MapLighting>(settings);
        void Add(JsonNode node,JsonNode? cell,double offset){
            if(cell!=null&&node.Deserialize<SceneLight>(settings) is {} light)lighting.Add((light,cell.Int("x"),cell.Int("y"),offset));
        }
        foreach(var s in map.Rows("lights"))Add(s,s.At("cell"),0);
        foreach(var prop in permanent.Where(p=>p.Int("kind")==5)){
            var lamp=prop.At("light")?.Deserialize<SceneLight>(settings)??SceneLight.Existing(prop.Str("assetId"),prop.Int("spriteIndex"));
            if(lamp!=null && prop.At("cell") is {} c)lighting.Add((lamp,c.Int("x"),c.Int("y"),prop.Num("verticalOffsetTiles")));
        }
    }
    void DrawLighting(DrawingContext dc,Point origin,double size,double width,double height,bool arena){
        var clip=new Rect(0,0,width,height);
        var phase=SceneSun.Shade(dc,clip,WorldLight.Minute,sky);
        foreach(var (s,x,y,offset) in lighting)
            if(arena||Seen(x,y))SceneSun.Source(dc,s,new(origin.X+x*size,origin.Y+(y+offset)*size),size,phase,Environment.TickCount64,clip);
    }
}
