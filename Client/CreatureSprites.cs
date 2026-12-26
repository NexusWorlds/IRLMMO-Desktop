using IRLMMO.Visuals;
using System.IO;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// Android's creature catalogue controls the original sprite frames and the
// map frames rendered from imported Spine pets by CreatureFrameBaker.
internal sealed partial class CreatureSprites(Action? changed=null) : IDisposable
{
    readonly Dictionary<string,JsonNode> definitions = ReadDefinitions(Path.Combine("creatures","creature_visual_catalog.json"));
    readonly Dictionary<string,JsonNode> baked = ReadDefinitions(Path.Combine("creature-spine-frames","index.json"));
    readonly Dictionary<string,BitmapSource[]> frames = new();
    readonly Dictionary<string,(ActorEffect effect,ActorPainter painter)?> painters = new();
    void DrawWithEffect(DrawingContext dc,BitmapSource frame,Rect destination,JsonNode definition,bool active)
    {
        (ActorEffect effect,ActorPainter painter)? entry=null;
        if(active && CosmeticDisplay.Mode!=3 && definition.At("actorEffect") is {} settings){
            string key=definition.Str("visualAssetKey");
            if(!painters.TryGetValue(key,out entry)){
                var effect=ActorEffect.Read(settings);
                painters[key]=entry=effect==null || effect.Kind=="trail"?null:(effect,new ActorPainter(effect));
            }
        }
        double zoom=definition.Int("sizePercent",100)*.01;
        if(zoom!=1){
            var foot=definition.Num("footAnchorRatio",.88);
            destination=new Rect(destination.X+destination.Width*(1-zoom)/2,destination.Y+destination.Height*foot*(1-zoom),destination.Width*zoom,destination.Height*zoom);
        }
        if(entry is {} back)back.painter.Layer(dc,destination,Environment.TickCount64,true,CosmeticDisplay.Mode==2);
        dc.DrawImage(frame,destination);
        if(entry is {} front)front.painter.Layer(dc,destination,Environment.TickCount64,false,CosmeticDisplay.Mode==2);
    }
    readonly LinkedList<string> recentlyUsed=new();
    bool Cached(string key,out BitmapSource[] crop){
        if(!frames.TryGetValue(key,out crop!))return false;
        var node=recentlyUsed.Find(key)!;
        recentlyUsed.Remove(node);
        recentlyUsed.AddLast(node);
        return true;
    }
    readonly HashSet<string> failed = new();
    readonly Dictionary<string,Rect> bossBounds=new();
    // Union of nontransparent idle pixels, as in SpriteSheetCreatureActorView.fitBossInViewport.
    internal bool BossArt(string key)=>definitions.GetValueOrDefault(key).Str("avatarCategory")=="boss";
    static Rect VisiblePixels(byte[] pixels,int w,int h){
        int left=w,top=h,right=-1,bottom=-1;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            if(pixels[(y*w+x)*4+3]==0)continue;
            left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(y,top);bottom=Math.Max(bottom,y);
        }
        return right<0?Rect.Empty:new Rect((double)left/w,(double)top/h,(double)(right-left+1)/w,(double)(bottom-top+1)/h);
    }
    static readonly string root=Path.Combine(ClientSettings.Installation, "Content");
    bool disposed;
    TaskCompletionSource? loading;
    static Dictionary<string,JsonNode> ReadDefinitions(string relative)
    {
        var result=new Dictionary<string,JsonNode>();
        try {var catalog=MaterialSwap.Expand(JsonNode.Parse(ClientData.Text(relative))!.AsObject());foreach(var entry in catalog.Rows("entries"))result[entry.Str("visualAssetKey")]=entry;}catch(IOException){}
        return result;
    }
    // Same alias as Android CompanionMapView; retain the API identity/name.
    internal static string ResolveKey(string key)=>key.Trim().ToLowerInvariant() switch{
        "pet.titan.mini_bramble"=>"pet.titan",
        "world_event.bone_rising.skeleton.restless"=>"enemy.skeleton.soldier",
        "world_event.bone_rising.skeleton.gravebound"=>"enemy.skeleton.warrior",
        "world_event.bone_rising.skeleton.warden"=>"enemy.skeleton.warlord",
        _=>key.Trim()
    };
    JsonNode? FrameDefinition(string key,JsonNode definition)=>definition.Str("renderer") switch
    {
        "sprite_sheet"=>definition,
        "spine"=>baked.GetValueOrDefault(definition.Str("variantOf",key)),
        _=>null
    };
    internal IReadOnlyList<string> SpineKeys=>definitions.Where(p=>p.Value.Str("renderer")=="spine").Select(p=>p.Key).ToArray();
    static double Size(WorldActor actor,JsonNode definition)=>actor.Kind switch
    {
        "npc" when actor.IsBramble=>Math.Round(88*Math.Clamp((actor.VillageNpc?.Scale??1.15)*1.10,.75,1.90)),
        "companion"=>46,
        "class_pet"=>actor.VisualAssetKey.StartsWith("enemy.skeleton.",StringComparison.OrdinalIgnoreCase)?90:82,
        _=>Math.Clamp((int)(96*definition.Num("mapScale",1)),68,116)
    };
    internal async Task<bool> PrimeIdleAsync(string key){
        while(loading is {} pending)await pending.Task;
        return await PrimeAsync(key);
    }
    internal async Task<bool> PrimeAsync(string key,string animation="idle")
    {
        key=ResolveKey(key);
        var cacheKey=key+":"+animation;if(Cached(cacheKey,out _))return true;
        if(disposed||loading!=null||failed.Contains(cacheKey)||!definitions.TryGetValue(key,out var definition))return false;
        var frameDef=FrameDefinition(key,definition);
        var anim=frameDef.At("animations").At(animation);if(anim==null)return false;
        string path=Path.GetFullPath(Path.Combine(root,frameDef.Str("assetRoot"),anim.Str("asset")));
        if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return false;
        int fw=anim.Int("frameWidth"),fh=anim.Int("frameHeight"),columns=anim.Int("columns",1),count=Math.Clamp(anim.Int("frameCount",1),1,240);
        if(fw<=0||fh<=0||columns<=0)return false;
        loading=new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // Large original sheets can take time to decode; do not do this
            // on the keyboard/render dispatcher as the player approaches.
            var visible=Rect.Empty;
            bool measure=animation=="idle"&&!bossBounds.ContainsKey(key);
            var crop=await Task.Run(()=>{
                using var stream=ActorArchive.OpenImage(root,path);var image=UiCatalog.Decode(stream);
                var result=new BitmapSource[count];
                var materials=MaterialSwap.Parse(definition.At("materials"));
                var converted=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
                for(int i=0;i<count;i++){var pixels=new byte[checked(fw*fh*4)];converted.CopyPixels(new Int32Rect(i%columns*fw,i/columns*fh,fw,fh),pixels,fw*4,0);if(materials.Length>0)MaterialSwap.Apply(pixels,materials);if(measure)visible.Union(VisiblePixels(pixels,fw,fh));var frame=BitmapSource.Create(fw,fh,96,96,PixelFormats.Bgra32,null,pixels,fw*4);frame.Freeze();result[i]=frame;}
                return result;
            });
            if(disposed)return false;
            if(!visible.IsEmpty)bossBounds[key]=visible;
            while(frames.Count>0&&(frames.Count>=32||frames.Values.Sum(a=>a.Sum(b=>(long)b.PixelWidth*b.PixelHeight*4))+crop.Sum(b=>(long)b.PixelWidth*b.PixelHeight*4)>96L*1024*1024)){
                frames.Remove(recentlyUsed.First!.Value);
                recentlyUsed.RemoveFirst();
            }
            recentlyUsed.AddLast(cacheKey);frames[cacheKey]=crop;return true;
        }
        catch(Exception){failed.Add(cacheKey);return false;}
        finally{loading.SetResult();loading=null;if(!disposed)changed?.Invoke();}
    }
    internal int DeathDuration(string visualKey){
        var key=ResolveKey(visualKey);
        if(!definitions.TryGetValue(key,out var definition))return 0;
        return FrameDefinition(key,definition).At("animations").At("dead").Int("durationMs");
    }
    public bool Draw(DrawingContext dc,WorldActor actor,Point p,MapDeath? death=null)
    {
        var key=ResolveKey(actor.VisualAssetKey);if(actor.IsBramble&&!definitions.ContainsKey(key))key="pet.titan";
        if(!definitions.TryGetValue(key,out var definition))return false;
        var frameDef=FrameDefinition(key,definition);
        if(death==null&&actor.Creature?.LifeState=="defeated")return false;
        var animation=death!=null?"dead":(actor.Moving||actor.Creature?.Animation=="walk")&&frameDef.At("animations").At("walk")!=null?"walk":"idle";
        long now=Environment.TickCount64;
        string flourish=actor.Kind=="class_pet"?"attack":"emote";
        var extra=frameDef.At("animations").At(flourish);
        if(animation=="idle"&&!actor.PetDown&&actor.Flourish>0&&extra!=null&&
            now-actor.Flourish<extra.Num("durationMs",1000))animation=flourish;
        var anim=frameDef.At("animations").At(animation);if(anim==null)return false;
        if(!Cached(key+":"+animation,out var crop))
        {
            _=PrimeAsync(key,animation);
            if(death!=null)return false;
            if(!Cached(key+":idle",out crop)){
                if(animation!="idle"||!Cached(key+":walk",out crop))return false;
                anim=frameDef.At("animations").At("walk");
            }else anim=frameDef.At("animations").At("idle");
        }
        double cycle=Math.Max(100,anim.Num("durationMs",1000));
        long sample=animation==flourish&&anim==extra?Math.Max(0,now-actor.Flourish):now;
        int ix=actor.PetDown?0:death?.Frame(now,crop.Length)??(int)(sample%cycle/cycle*crop.Length);
        if(ix<0)return false;
        double size=Size(actor,definition)*(actor.Creature?.EventScale??1);var imageFrame=crop[ix];
        double w=size,h=size;double ratio=imageFrame.Width/(double)imageFrame.Height;
        if(ratio>1)h/=ratio;else w*=ratio;
        bool flip=actor.FacingRight!=(definition.Str("defaultFacing")=="right");
        if(actor.PetDown)dc.PushOpacity(.36);else if(death!=null)dc.PushOpacity(.82);
        if(flip)dc.PushTransform(new ScaleTransform(-1,1,p.X,p.Y));
        DrawWithEffect(dc,imageFrame,new Rect(p.X-w/2,p.Y-h*definition.Num("footAnchorRatio",.88),w,h),definition,!actor.PetDown && death==null);
        if(flip)dc.Pop();
        if(death!=null||actor.PetDown)dc.Pop();
        return true;
    }
    // Android SpriteSheetCreatureActorView fits the whole source frame to
    // the combat viewport. Map scale and map foot anchors are not applied.
    internal long BattleDuration(string visualKey,string name){
        string key=ResolveKey(visualKey);
        if(!definitions.TryGetValue(key,out var definition))return 900;
        return Math.Max(250,FrameDefinition(key,definition).At("animations").At(name).Int("durationMs",900));
    }
    public bool DrawBattle(DrawingContext dc,string visualKey,Rect viewport,bool facingRight,string requestedAnimation="idle",long elapsed=0,bool fitBoss=false,bool fitPortrait=false)
    {
        string key=ResolveKey(visualKey);if(!definitions.TryGetValue(key,out var definition))return false;
        var frameDef=FrameDefinition(key,definition);string animation=frameDef.At("animations").At(requestedAnimation)!=null?requestedAnimation:"idle";var anim=frameDef.At("animations").At(animation);if(anim==null)return false;
        if(!Cached(key+":"+animation,out var crop)){
            _=PrimeAsync(key,animation);if(!Cached(key+":idle",out crop)){_=PrimeAsync(key,"idle");return false;}anim=frameDef.At("animations").At("idle");
        }
        double duration=Math.Max(100,anim.Num("durationMs",1000));int ix=animation=="idle"?(int)(elapsed%duration/duration*crop.Length):Math.Min(crop.Length-1,(int)(elapsed/duration*crop.Length));
        var frame=crop[ix];double fit=Math.Min(viewport.Width/frame.PixelWidth,viewport.Height/frame.PixelHeight);
        double w=frame.PixelWidth*fit,h=frame.PixelHeight*fit;var center=new Point(viewport.X+viewport.Width/2,viewport.Y+viewport.Height/2);
        bool flip=facingRight!=(definition.Str("defaultFacing")=="right");
        if(flip)dc.PushTransform(new ScaleTransform(-1,1,center.X,center.Y));
        var destination=new Rect(center.X-w/2,center.Y-h/2,w,h);
        if(fitPortrait&&bossBounds.TryGetValue(key,out var ink)){
            // Scale the visible idle silhouette, preserving non-square sheet proportions.
            var scale=.90*Math.Min(viewport.Width/(ink.Width*frame.PixelWidth),viewport.Height/(ink.Height*frame.PixelHeight));
            w=frame.PixelWidth*scale;h=frame.PixelHeight*scale;
            destination=new Rect(center.X-(ink.Left+ink.Width/2)*w,center.Y-(ink.Top+ink.Height/2)*h,w,h);
        }else if(fitBoss&&bossBounds.TryGetValue(key,out var bounds)){
            double side=Math.Min(252,.93*Math.Min(viewport.Width/bounds.Width,viewport.Height/bounds.Height));
            destination=new Rect(center.X-(bounds.Left+bounds.Right)*side/2,center.Y-(bounds.Top+bounds.Bottom)*side/2,side,side);
        }
        DrawWithEffect(dc,frame,destination,definition,animation!="dead");
        if(flip)dc.Pop();return true;
    }
    internal readonly List<Rect> PlayerLabels=[];
    public void DrawPetNameplate(DrawingContext dc,WorldActor actor,Point p,double dpi,double zoom=1)
    {
        if(!definitions.TryGetValue(ResolveKey(actor.VisualAssetKey),out var definition)||string.IsNullOrWhiteSpace(actor.Name))return;
        bool cosmetic=actor.Kind=="companion";
        double size=Size(actor,definition),height=cosmetic?20:21,top=cosmetic?24:28;
        double y=p.Y-top-size*definition.Num("footAnchorRatio",.88)+
            Math.Max(0,Math.Round(top+size*definition.Num("visibleTopRatio",.2)-5-height));
        string name=actor.Ghost?"? "+actor.Name:actor.Name;
        var f=new FormattedText(name,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),cosmetic?9:10,actor.PetDown?Brushes.LightBlue:Brushes.White,dpi)
        {MaxTextWidth=cosmetic?130:160,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
        var fill=cosmetic?Color.FromArgb(205,34,52,63):Color.FromArgb(220,54,38,22);
        var stroke=cosmetic?Color.FromArgb(220,153,211,230):Color.FromArgb(235,226,177,90);
        var r=new Rect(p.X-f.Width/2-(cosmetic?6:7),y,f.Width+(cosmetic?12:14),height);
        // Keep the marker on the same vertical axis as the pet, outside the player plates.
        // The label transform in zoomed dungeons independently scales and anchors badges.
        if(zoom==1){
            // Keep earlier companion badges clear too. Each pass moves strictly upward.
            for(int i=0;i<PlayerLabels.Count;i++){
                var plate=PlayerLabels[i];
                if(!r.IntersectsWith(plate))continue;
                var above=plate.Top-height-3;
                if(above<0){r.Y=p.Y+5;break;}
                r.Y=above;
                i=-1;
            }
            PlayerLabels.Add(r);
            y=r.Y;
        }
        if(zoom!=1)dc.PushTransform(IndoorScene.LabelTransform(zoom,p.X,r.Bottom));
        if(actor.Ghost)dc.PushOpacity(.78);
        dc.DrawRoundedRectangle(new SolidColorBrush(fill),new Pen(new SolidColorBrush(stroke),1),r,8,8);
        dc.DrawText(f,new Point(p.X-f.Width/2,y+(height-f.Height)/2));
        if(actor.Ghost)dc.Pop();
        if(zoom!=1)dc.Pop();
    }
    internal static string CreatureLabel(WorldActor actor)=>$"{actor.Name} • Lv {Math.Max(1,actor.Level)}";
    internal (Rect Bounds,FormattedText Text,double HealthY) CreaturePlate(WorldActor actor,Point foot,double dpi,double authoredScale=1)
    {
        var definition=definitions.GetValueOrDefault(ResolveKey(actor.VisualAssetKey));double size=Size(actor,definition??new JsonObject()),actorTop=28+96-size;
        size*=authoredScale*(actor.Creature?.EventScale??1);
        double offset=Math.Max(2,actorTop+Math.Round(size*Math.Clamp(definition.Num("visibleTopRatio",.2),0,1))-22-5);double originY=foot.Y-actorTop-size*definition.Num("footAnchorRatio",.88);
        var text=new FormattedText(CreatureLabel(actor),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),10,Brushes.White,dpi){MaxTextWidth=136,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis};
        return(new Rect(foot.X-(text.Width+14)/2,originY+offset,text.Width+14,22),text,originY+Math.Max(0,offset-7-3));
    }
    public void DrawCreaturePlate(DrawingContext dc,WorldActor actor,Point foot,double dpi,bool selected,double authoredScale=1,double zoom=1)
    {
        var (r,text,healthY)=CreaturePlate(actor,foot,dpi,authoredScale);var info=actor.Creature;var disposition=info?.Disposition??"neutral";
        var fill=disposition switch{"passive"=>Color.FromArgb(218,31,78,49),"hostile"=>Color.FromArgb(224,103,35,35),_=>Color.FromArgb(220,87,70,31)};
        var stroke=selected?Color.FromRgb(255,207,104):disposition switch{"passive"=>Color.FromRgb(143,223,154),"hostile"=>Color.FromRgb(255,124,110),_=>Color.FromRgb(231,202,113)};
        if(info?.LifeState=="defeated")dc.PushOpacity(.82);
        if(zoom!=1)dc.PushTransform(IndoorScene.LabelTransform(zoom,foot.X,r.Bottom));
        dc.DrawRoundedRectangle(new SolidColorBrush(fill),new Pen(new SolidColorBrush(stroke),selected?2:1),r,9,9);dc.DrawText(text,new Point(foot.X-text.Width/2,r.Y+(22-text.Height)/2));
        if(zoom!=1)dc.Pop();
        if(selected||info?.HealthRatio<.999||info?.LifeState=="defeated"){
            var health=new Rect(foot.X-41,healthY,82,7);dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(220,35,27,24)),new Pen(new SolidColorBrush(Color.FromArgb(220,235,215,172)),1),health,3,3);
            if((info?.HealthRatio??1)>0)dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(88,192,92)),null,new Rect(health.X+1,health.Y+1,80*(info?.HealthRatio??1),5),2,2);
        }if(info?.WorldEvent==true)EventRank(dc,info.Rank,r);
        if(info?.LifeState=="defeated")dc.Pop();
    }
    public void Dispose(){disposed=true;frames.Clear();recentlyUsed.Clear();}
}



