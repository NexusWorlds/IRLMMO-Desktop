using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// The previous world target reprojected at this zoom. Yards supply the clamped
// screen position of their local origin instead of geographic coordinates.
internal readonly record struct SnowCamera(Point Target,Point Focus,double WorldSize=0)
{
    internal Vector ShiftFrom(SnowCamera previous)
    {
        if(WorldSize==0||previous.WorldSize==0)
            return WorldSize==previous.WorldSize?Focus-previous.Focus:default;
        double ratio=WorldSize/previous.WorldSize;
        return Focus-previous.Focus+new Vector(
            Math.IEEERemainder(previous.Target.X*ratio-Target.X,WorldSize),
            previous.Target.Y*ratio-Target.Y);
    }
}

internal sealed class SeasonLayer : FrameworkElement
{
    static readonly Brush[] Flakes = Enumerable.Range(0,12).Select(i=>{
        var alpha=i<6?105+22*i:220+7*(i-6);
        var brush=new SolidColorBrush(Color.FromArgb((byte)alpha,255,255,255));
        brush.Freeze();
        return (Brush)brush;
    }).ToArray();
    readonly SeasonPack cache=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO","Seasonal"));
    readonly Action<SeasonScene?> apply;
    SeasonScene? scene;
    SeasonOffer? revision;
    long next,expires,frame;
    bool checking;
    bool contrast;
    static readonly Brush Shade = new SolidColorBrush(Color.FromArgb(160,68,112,158));
    double seconds;
    int density;
    readonly Func<SnowCamera> camera;
    SnowCamera? lastCamera;
    Vector travel;
    string lastZone="";
    internal SeasonLayer(Action<SeasonScene?> change,Func<SnowCamera> camera)
    {
        apply=change;
        this.camera=camera;
        IsHitTestVisible=false;
        ClipToBounds=true;
    }

    internal void Tick(GameApi api,CancellationToken token,string zone)
    {
        if(api.IsOfflineFixture||token.IsCancellationRequested)return;
        var now=Environment.TickCount64;
        if(scene!=null&&now>=expires)Reset();
        if(!checking&&now>=next)_=Refresh(api,token,now);
        UpdateWeather(scene,zone,now);
    }

    internal void UpdateWeather(SeasonScene? active,string zone,long now)
    {
        var count=active?.FlakeCount(zone)??0;
        bool winter=active?.SnowCover(zone)==true;
        var current=count>0?camera():(SnowCamera?)null;
        var shift=zone==lastZone&&lastCamera is {} previous&&current is {} next
            ? next.ShiftFrom(previous):default;
        lastCamera=current;
        lastZone=zone;
        if(!double.IsFinite(shift.X)||!double.IsFinite(shift.Y))shift=default;
        travel+=shift;
        if(count!=density||contrast!=winter||count>0&&(now>=frame||shift!=default)){
            contrast=winter;
            density=count;
            seconds=now/1000d;
            frame=now+42;
            InvalidateVisual();
        }
    }
    static long courtExpiry;
    internal static bool GuildCourt=>Environment.TickCount64<courtExpiry;
    void Reset()
    {
        if(scene!=null)apply(null);
        scene=null;
        revision=null;courtExpiry=0;
        _=Task.Run(cache.Clear);
    }

    async Task Refresh(GameApi api,CancellationToken token,long now)
    {
        checking=true;
        next=now+180000;
        SeasonOffer? offer=null;
        try {
            var reply=await api.GetAsync("/api/game/seasonal-events/current",token);
            token.ThrowIfCancellationRequested();
            offer=SeasonOffer.Parse(reply);
            if(offer==null){ Reset(); return; }
            var loaded=scene;
            if(offer.Hash!=revision?.Hash||offer.Id!=revision.Id||loaded==null){
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Min(60,offer.Lease)));
                loaded=await Task.Run(()=>cache.Load(offer,()=>SeasonPack.Download(api.BaseUri,offer,timeout.Token),timeout.Token),timeout.Token);
            }
            token.ThrowIfCancellationRequested();
            expires=now+offer.Lease*1000L;
            next=Math.Min(next,expires);
            if(Environment.TickCount64>=expires){ Reset();return; }
            revision=offer;courtExpiry=offer.GuildCourt?expires:0;
            if(scene!=loaded){ scene=loaded;apply(loaded); }
        }
        catch(ApiException ex) when(ex.Status==HttpStatusCode.NotFound){ if(!token.IsCancellationRequested)Reset(); }
        catch(Exception) when(token.IsCancellationRequested){ }
        catch(Exception){
            if(offer!=null||scene==null)Reset();
            next=Environment.TickCount64+60000;
        }
        finally { checking=false; }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double t=seconds,w=ActualWidth,h=ActualHeight;
        if(w<=0||h<=0)return;
        static double Wrap(double value,double span){
            var remainder=value%span;
            return remainder<0?remainder+span:remainder;
        }
        for(int i=0;i<density;i++){
            double x=Wrap(i*.618034*w+Math.Sin(t*.75+i)*12+t*7+travel.X,w);
            double y=Wrap(i*.373*h+t*(22+i%9*4)+travel.Y,h);
            double r=contrast?1.25+i%5*.35:.8+i%5*.28;
            void Disk(Brush brush,double radius,double offset)=>dc.DrawEllipse(brush,null,new Point(x,y+offset),radius,radius);
            if(contrast)Disk(Shade,r+1.1,.35);
            Disk(Flakes[(contrast?6:0)+i%6],r,0);
        }
    }
}
