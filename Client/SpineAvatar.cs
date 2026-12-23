using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

internal static class SpineAvatar
{
    internal const double MapScale=.385;
    internal const double BodyHeight=187.15*MapScale*144/270;
    static Process? process;
    static WindowsPacks? rendererPacks;
    static readonly SemaphoreSlim gate=new(1);
    static string? error;
    public static string? Error => error;
    public static JsonNode Appearance(JsonNode? character) =>
        (character.At("effectiveAppearance")??character.At("appearance")??character.At("baseAppearance")) is JsonObject a ? a : new JsonObject();
    public static JsonNode SheetAppearance(JsonNode? sheet,JsonNode? rosterCharacter=null)
    {
        var character=sheet.At("character");
        if(character.At("effectiveAppearance") is JsonObject effective)return effective;
        // The Android CharacterSheetEquipmentAppearanceResolver compatibility
        // path for snapshots that predate the authoritative effectiveAppearance.
        var baseSkin=character.At("baseAppearance")??character.At("appearance")??rosterCharacter.At("effectiveAppearance")??rosterCharacter.At("appearance");
        var result=baseSkin?.DeepClone() as JsonObject??new JsonObject();
        var ranges=new Dictionary<string,(int min,int exclusiveMax)>{["topStyle"]=(0,60),["bottomStyle"]=(0,60),["glovesStyle"]=(-1,40),["bootsStyle"]=(0,30),["helmetStyle"]=(-1,65),["eyewearStyle"]=(-1,30),["backStyle"]=(-1,45),["gearRightStyle"]=(-1,66),["gearLeftStyle"]=(-1,45)};
        foreach(var slot in sheet.Rows("equipment").OrderBy(x=>x.Int("displayOrder")))
            if(slot.At("item").At("avatarOverrides") is JsonObject overrides)
                foreach(var pair in overrides)
                    if(ranges.TryGetValue(pair.Key,out var range)&&int.TryParse(pair.Value?.ToString(),out int value)&&(value>=range.min&&value<range.exclusiveMax || value is >=1000 and <2000))
                    {
                        result[pair.Key]=value;
                        var visuals=result["equipmentVisuals"] as JsonObject;
                        visuals?.Remove(pair.Key);
                        if(overrides["equipmentVisuals"] is JsonObject effects && effects[pair.Key] is JsonObject profile)
                        {
                            if(visuals==null)result["equipmentVisuals"]=visuals=new JsonObject();
                            visuals[pair.Key]=profile.DeepClone();
                        }
                    }
        return result;
    }
    public static JsonNode PreviewAppearance => JsonNode.Parse("""{"hairStyle":4,"topStyle":3,"bottomStyle":2,"bootsStyle":2,"gearRightStyle":0,"gearLeftStyle":0,"hairColor":"#6A432A"}""")!;
    static Process Start(WindowsPacks? packs)
    {
        var content=Path.Combine(ClientSettings.Installation, "Content");var runtime=Path.Combine(content,"spine-runtime");
        var javaHome=Environment.GetEnvironmentVariable("JAVA_HOME");var exe=javaHome==null?"java.exe":Path.Combine(javaHome,"bin","java.exe");
        if(!File.Exists(exe))exe="java.exe";
        var start=new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=runtime,StandardInputEncoding=new System.Text.UTF8Encoding(false)};
        foreach(var arg in new[]{"-Djava.awt.headless=true","-cp",string.Join(Path.PathSeparator,new[]{runtime,Path.Combine(runtime,"spine-libgdx-4.2.12.jar"),Path.Combine(runtime,"gdx-1.14.0.jar")}),"AvatarRenderer",packs?.Resolve("avatar.irlpak")??WindowsPacks.Original("avatar.irlpak"),ActorArchive.Pin("avatar",packs)})start.ArgumentList.Add(arg);
        var p=Process.Start(start)??throw new InvalidOperationException("Spine runtime could not start");
        p.ErrorDataReceived+=(_,e)=>{if(e.Data!=null)error=e.Data;};p.BeginErrorReadLine();return p;
    }
    public static async Task<BitmapSource?> FrameAsync(string key,JsonNode appearance,string animation,bool facing,int w,int h,string mode="map",bool npc=false,bool skipIfBusy=false,string actionKey="",bool loop=true,bool remote=false)
    {
        if(skipIfBusy){if(!gate.Wait(0))return null;}else await gate.WaitAsync().ConfigureAwait(false);
        try{
            var selected=WindowsPacks.Active;
            if(process==null||process.HasExited||rendererPacks!=selected){
                Stop();process=Start(selected);rendererPacks=selected;
            }
            var p=process;bool portrait=mode=="portrait",sheet=mode is "sheet" or "equipment",combat=mode.StartsWith("combat");
            var req=new {key,appearance,budget=CosmeticDisplay.Budget(remote||key.Contains(":player:",StringComparison.Ordinal),combat),animation,actionKey,loop,facing,w,h,scale=portrait||sheet?1:combat?(mode=="combat-compact"?.6475:.77):MapScale,y=portrait||sheet?0:combat?(mode=="combat-compact"?9:7):15,bx=portrait?-84:sheet?-150:-150,by=portrait?50:-25,bw=portrait?168:300,bh=portrait?168:270};
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
            await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(req).AsMemory(),timeout.Token).ConfigureAwait(false);
            await p.StandardInput.FlushAsync(timeout.Token).ConfigureAwait(false);
            var stdout=p.StandardOutput.BaseStream;byte[] header=new byte[4];await stdout.ReadExactlyAsync(header,timeout.Token).ConfigureAwait(false);int size=BinaryPrimitives.ReadInt32BigEndian(header);
            if(size!=w*h*4)throw new InvalidDataException(error??"Spine avatar frame failed");
            // One 160x144 frame already exceeds the large-object threshold.
            // BitmapSource.Create copies the pixels before the buffer is returned.
            var pixels=System.Buffers.ArrayPool<byte>.Shared.Rent(size);
            try{
                await stdout.ReadExactlyAsync(pixels.AsMemory(0,size),timeout.Token).ConfigureAwait(false);
                var bmp=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
                bmp.Freeze();error=null;return bmp;
            }finally{System.Buffers.ArrayPool<byte>.Shared.Return(pixels);}
        }catch(Exception ex){error=ex.Message;Stop();return null;}finally{gate.Release();}
    }
    public static void Stop(){var p=process;process=null;if(p==null)return;try{if(!p.HasExited){p.StandardInput.Close();if(!p.WaitForExit(250))p.Kill();}}catch{}p.Dispose();}
}
internal readonly record struct AvatarMotion(string Name,string Key="",bool Loop=true);
internal sealed class AnimatedAvatar : FrameworkElement
{
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(140)};
    readonly string key=Guid.NewGuid().ToString("N");
    readonly JsonNode appearance;
    Rect? sheetBounds;
    readonly string mode;readonly Func<string>? pose;readonly Func<AvatarMotion>? motion;readonly bool facing;
    BitmapSource? frame;bool pending;DateTime retry;
    public AnimatedAvatar(JsonNode appearance,string mode,Func<string>? pose=null,bool facing=false,Func<AvatarMotion>? motion=null)
    {
        this.appearance=appearance;this.mode=mode;this.motion=motion;
        if(mode=="equipment"||(mode=="sheet"&&motion!=null))timer.Interval=TimeSpan.FromMilliseconds(50);
        if(mode.StartsWith("combat"))timer.Interval=TimeSpan.FromMilliseconds(33);this.pose=pose;this.facing=facing;
        timer.Tick+=(_,_)=>Refresh(); Loaded+=(_,_)=>{timer.Start();Refresh();};Unloaded+=(_,_)=>timer.Stop();
    }
    // A new skin needs its own render key. Keep only the last image while
    // waiting, so PrimeAsync still waits for the new appearance to render.
    BitmapSource? previousPortrait;
    internal bool ShowingPreviousPortrait=>frame==null&&previousPortrait!=null;
    internal void CarryPortrait(AnimatedAvatar old){
        if(mode=="portrait"&&old.mode=="portrait")previousPortrait=old.frame??old.previousPortrait;
    }
    public bool HasFrame=>frame!=null;
    public async Task PrimeAsync(){if(frame!=null)return;if(!pending)await UpdateAsync();else for(int i=0;i<120&&pending;i++)await Task.Delay(25);}
    void Refresh(){if(!pending&&DateTime.UtcNow>=retry)_=UpdateAsync();}
    async Task UpdateAsync()
    {
        pending=true;try{var state=motion?.Invoke()??new AvatarMotion(pose?.Invoke()??"Idle");
            // The editor can change a palette or style while a frame is queued on the renderer.
            var skin=mode=="sheet"&&motion!=null?appearance.DeepClone():appearance;
            frame=await SpineAvatar.FrameAsync(key,skin,state.Name,facing,mode=="portrait"?128:mode=="equipment"?384:240,mode=="portrait"?128:mode=="equipment"?384:mode.StartsWith("combat")?290:240,mode,skipIfBusy:frame!=null&&motion==null,actionKey:state.Key,loop:state.Loop)??frame;if(frame==null)retry=DateTime.UtcNow.AddSeconds(3);else previousPortrait=null;InvalidateVisual();}finally{pending=false;}
    }
    // Fix the fit once per appearance so animation does not pump or recenter.
    // The map raster includes transparent space for weapons and spell effects.
    internal static Rect SheetInk(BitmapSource image){
        int w=image.PixelWidth,h=image.PixelHeight;
        var pixels=System.Buffers.ArrayPool<byte>.Shared.Rent(w*h*4);
        try{
            image.CopyPixels(pixels,w*4,0);int left=w,right=-1,top=h,bottom=-1;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                if(pixels[(y*w+x)*4+3]<32)continue;
                left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
            }
            return right<0?new Rect(0,0,w,h):new Rect(left,top,right-left+1,bottom-top+1);
        }finally{System.Buffers.ArrayPool<byte>.Shared.Return(pixels);}
    }
    internal Rect SheetFit(BitmapSource image,double w,double h){
        var b=sheetBounds??=SheetInk(image);
        double s=Math.Min(w*.76/b.Width,h*.90/b.Height);
        return new Rect(w/2-(b.Left+b.Width/2)*s,h/2-(b.Top+b.Height/2)*s,image.Width*s,image.Height*s);
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);double w=ActualWidth,h=ActualHeight;if(w<=0||h<=0)return;
        if(mode=="portrait"){
            var c=new Point(w/2,h/2);double radius=Math.Max(1,Math.Min(w,h)/2-1.5);
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(31,42,37)),null,c,radius,radius);
            dc.PushClip(new EllipseGeometry(c,Math.Max(1,radius-1),Math.Max(1,radius-1)));
            if((frame??previousPortrait) is {} image)dc.DrawImage(image,new Rect(0,0,w,h));dc.Pop();
            dc.DrawEllipse(null,new Pen(new SolidColorBrush(Color.FromRgb(190,145,66)),2),c,radius,radius);
        }else if(frame!=null){double s=Math.Min(w/frame.Width,h/frame.Height);dc.DrawImage(frame,mode=="equipment"?SheetFit(frame,w,h):new Rect((w-frame.Width*s)/2,(h-frame.Height*s)/2,frame.Width*s,frame.Height*s));}
        if(frame==null&&!pending&&SpineAvatar.Error!=null)ToolTip="Avatar renderer unavailable: "+SpineAvatar.Error;
        if(frame==null)Refresh();
    }
}

