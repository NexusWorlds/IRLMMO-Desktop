using System.Windows;

namespace IRLMMO.Desktop;

// World-space movement shared with PetFormation.kt. Snapshot neighbours once
// per frame so drawing a different member first cannot change the steering.
internal sealed class FollowerGroups
{
    readonly Dictionary<string,FollowerGroup> groups=new(StringComparer.OrdinalIgnoreCase);
    long sweep;
    internal FollowerGroup ForOwner(string id,long now){
        if(now>=sweep){
            foreach(var key in groups.Keys.Where(k=>now-groups[k].Used>1500).ToArray())groups.Remove(key);
            sweep=now+2000;
        }
        if(!groups.TryGetValue(id,out var group))groups[id]=group=new();
        group.Used=now;
        return group;
    }
}
internal sealed class FollowerGroup
{
    internal long Used;
    internal readonly Dictionary<int,RearMotion> Members=[];
}

internal sealed class RearMotion(string key)
{
    internal const int Cosmetic=-2,Combat=-1;
    readonly int phase=(int)((key.Aggregate(0,(h,c)=>unchecked(h*31+c))*1543L&0x7fffffff)%2903);
    Vector model;
    internal Vector Offset=>model-stride;
    internal bool Right {get;private set;}
    internal bool Walking(long now)=>now<walkingUntil;
    internal long Flourish {get;private set;}
    Vector speed,stride,previous,previousSpeed,drift;
    double heading,faceTravel,pace;
    long? last;
    long stillSince,walkingUntil,nextEmote,rest,nextWalk,walkEnd;

    internal Vector Step(long now,Vector travel,bool moving,bool facingRight,int slot,
        Point origin=default,FollowerSpace? space=null,Func<Point,Point,bool>? clear=null,Point? bend=null,
        double? spawnHeading=null,FollowerGroup? group=null)
    {
        if(last.HasValue&&now<=last.Value)return Offset;
        bool spawn=last==null||travel.Length>220;
        double dt=spawn?0:Math.Min(.1,(now-last!.Value)*.001);
        previous=model;previousSpeed=speed;
        last=now;
        if(group!=null)group.Members[slot]=this;
        int side=(slot&1)==0?-1:1;
        if(spawn){
            heading=spawnHeading??(facingRight?0:Math.PI);stillSince=now-1000;
            Right=facingRight;walkingUntil=rest=Flourish=0;faceTravel=pace=0;
            speed=stride=previousSpeed=default;
            nextWalk=now+1500+phase;walkEnd=0;
            var forward=new Vector(Math.Cos(heading),Math.Sin(heading));
            var across=new Vector(-forward.Y,forward.X);
            double back=slot switch{ Cosmetic=>42,Combat=>48,_=>92+46*(slot/2)+(side>0?4:0) };
            double lateral=side*(slot<0?25:28);
            var ideal=across*lateral-forward*back;
            var goal=ideal;
            if(clear!=null){
                double best=double.PositiveInfinity;
                bool crowded=true;
                void Try(Vector v){
                    double cost=(v-ideal).LengthSquared;
                    if(cost>=best||!clear(origin,origin+v))return;
                    double proximity=space?.Separation(origin+v)??0;
                    cost+=proximity;
                    if(cost<best){best=cost;goal=v;crowded=proximity>180;}
                }
                Try(ideal);
                if(best>0){
                    double line=slot switch{Cosmetic=>36,Combat=>69,_=>103+slot*36};
                    Try(-forward*line);
                    for(int i=1;i<=5;i++){
                        var rear=-forward*(back*(1-.16*i));
                        Try(rear+across*(lateral*.5));Try(rear);Try(rear-across*(lateral*.5));Try(rear+across*lateral);
                    }
                    if(bend is {} b&&Vector.Multiply(origin-b,forward)>8)Try(b-origin);
                    if(crowded){
                        for(int lane=0;lane<=5;lane++)for(int depth=0;depth<=3;depth++){
                            // Only the distant lanes may skirt a projecting corner.
                            if(depth==3&&lane<2)continue;
                            var rear=-forward*(depth==3?8:33+36*depth);
                            var reach=across*(side*(lane*36-(lane>=2?8:0)));
                            Try(rear+reach);
                            if(lane>0)Try(rear-reach);
                        }
                    }
                    if(!double.IsFinite(best))goal=default;
                }
            }
            return previous=model=goal;
        }

        // Ignore net displacements under ten logical pixels when at rest.
        // A continuous walk is accepted frame by frame after the first stride.
        stride+=travel;
        double forwardStep=stride.X*Math.Cos(heading)+stride.Y*Math.Sin(heading);
        double threshold=now-stillSince>=180?10:forwardStep>stride.Length*.65?(moving?.04:.35):3;
        bool accept=stride.Length>=threshold;
        var old=accept?model-stride:model;
        double radius=Math.Max(.001,old.Length);
        if(accept){
            heading=Math.Atan2(stride.Y,stride.X);stride=default;
            stillSince=now;nextWalk=now+1500+phase;walkEnd=0;
        }
        double sensed=accept?travel.Length:0;
        pace+=(Math.Min(260,sensed/dt)-pace)*(1-Math.Exp(-dt*12));
        var dir=new Vector(Math.Cos(heading),Math.Sin(heading));
        var normal=new Vector(-dir.Y,dir.X);
        double along=Vector.Multiply(old,dir),cross=Vector.Multiply(old,normal);
        bool active=now-stillSince<180,pet=slot<0;
        bool narrow=clear!=null&&!clear(origin,origin+normal*18)&&!clear(origin,origin-normal*18);
        double clock=now*.001+phase*.017;
        double keep=(pet?42:65)+(pet?5:14)*phase/2903.0;
        Vector desired=default;
        if(active){
            double distance=keep+(pet?7:12)*Math.Sin(clock*(1.33+phase*.00021));
            double behind=Math.Clamp((-along-33)/26,0,1);
            double seek=Math.Clamp((radius-distance)*4.3,0,pace+76)*behind;
            double align=pace*.29*behind*Math.Clamp((radius-keep+12)/17,0,1);
            double lateralSpeed=(pet?13:17)*Math.Sin(clock*1.9)*behind;
            if(along> -18&&along<Math.Max(65,pace*.74)&&Math.Abs(cross)<46){
                int away=Math.Abs(cross)<.01?side:Math.Sign(cross);
                lateralSpeed+=away*Math.Min(190,(46-Math.Abs(cross))*12);
            }
            desired=-old/radius*seek+dir*align+normal*lateralSpeed;
        }else{
            if(now>=nextWalk){
                double angle=clock*2.39996;
                drift=new Vector(Math.Cos(angle)*18,Math.Sin(angle)*18);
                walkEnd=now+720+(phase+now)%480;
                nextWalk=now+(pet?3900:5100)+(phase*17+now)%3200;
            }
            if(now<walkEnd)desired=drift;
            desired-=old/radius*Math.Clamp((radius-(pet?77:157))*2.8,0,78);
        }
        if(narrow&&active){
            double queue=slot switch{Cosmetic=>42,Combat=>85,_=>128+slot*43};
            // Follow only after the player passes in a one-body-wide corridor.
            desired=dir*Math.Clamp((-along-queue)*5+pace,0,pace+76)-normal*cross*6;
        }
        if(radius<40&&!narrow)desired+=old/radius*((40-radius)*10);
        if(group!=null)foreach(var other in group.Members.Values){
            if(other==this||now-other.last>180)continue;
            bool same=other.last==now;
            var diff=model-(same?other.previous:other.model);
            if(diff.Length<.001)diff=new Vector(side,0);
            double gap=diff.Length,zone=active?56:41;
            if(gap>=zone)continue;
            var relative=speed-(same?other.previousSpeed:other.speed);
            double closing=Math.Clamp(-Vector.Multiply(relative,diff)/gap,0,175);
            double push=Math.Min(208,(zone-gap)*7.5*44/gap+closing*Math.Min(1,(zone-gap)/12)*.81);
            desired+=diff/gap*push;
        }
        // A speed limit along the path keeps the leader ahead without rotating anyone.
        double excess=Math.Max(0,Vector.Multiply(desired,dir)-Math.Max(0,-along-(active?46:39))*12);
        desired-=dir*excess;
        speed+=(desired-speed)*(1-Math.Exp(-dt*(13+phase*.0015)));
        speed*=Math.Min(1,(sensed/dt+130)/Math.Max(1,speed.Length));
        if(!active&&speed.Length<1.5&&desired.Length<1.5)speed=default;
        var step=speed*dt;
        var actual=old-stride;
        if(clear!=null&&!clear(origin+actual,origin+actual+step)){
            bool blocked=bend.HasValue&&radius>keep+25&&!clear(origin+actual,origin);
            var toCorner=bend.GetValueOrDefault(origin)-(origin+actual);
            var via=toCorner*Math.Min(1,(sensed+dt*70)/Math.Max(1,toCorner.Length));
            if(blocked&&clear(origin+actual,origin+actual+via))step=via;
            else if(Math.Abs(step.X)>.001&&clear(origin+actual,origin+actual+new Vector(step.X,0)))step.Y=0;
            else if(Math.Abs(step.Y)>.001&&clear(origin+actual,origin+actual+new Vector(0,step.Y)))step.X=0;
            else step=default;
            speed=step/dt;
        }
        if(step.Length>dt*4)walkingUntil=now+205;
        faceTravel=Right?Math.Min(0,faceTravel+step.X):Math.Max(0,faceTravel+step.X);
        if(Math.Abs(faceTravel)>4){Right=!Right;faceTravel=0;}
        if(slot<0){
            if(Walking(now))rest=Flourish=0;
            else{
                if(rest==0)rest=now;
                if(now-rest>=1850&&now>=nextEmote){Flourish=now;nextEmote=now+10500+phase;}
            }
        }
        model=old+step;
        return Offset;
    }
}

internal sealed class FollowerTrack(string id,string owner,int zoom)
{
    internal readonly string Owner=owner;
    internal readonly int Zoom=zoom;
    readonly double world=512*Math.Pow(2,zoom);
    readonly RearMotion motion=new(id);
    internal readonly FollowerPlacement Placement=new();
    internal bool Right=>motion.Right;
    Point? prior;
    long? at;
    internal GeoPoint ToGeo(Point point)=>new(Math.Atan(Math.Sinh(Math.PI*(1-2*point.Y/world)))*180/Math.PI,
        ((point.X/world*360)%360+360)%360-180);

    internal Point FollowParty(Point parent,bool moving,bool right,int index,string name,
        FollowerSpace space,long now,Func<Point,Point,bool>? clear=null,Point? fallback=null,double? spawnHeading=null,FollowerGroup? group=null)
    {
        var travel=parent-(prior??parent);
        if(Zoom>0)travel.X=Math.IEEERemainder(travel.X,world);
        if(now>at||at==null){prior=parent;at=now;}
        var offset=motion.Step(now,travel,moving,right,index,parent,space,clear,fallback,spawnHeading,group);
        var foot=parent+offset;
        Placement.Place(foot,name,space,motion.Walking(now),now);
        return foot;
    }
}

internal sealed class CompanionFollowers
{
    internal sealed class Motion(string key,bool combat){
        readonly RearMotion track=new(key);
        GeoPoint? previousOwner;
        long? at;
        internal bool Right=>track.Right;
        internal long Flourish=>track.Flourish;
        internal bool Walking(long now)=>track.Walking(now);
        internal Vector Advance(WorldActor owner,Point anchor,int zoom,long now,FollowerGroup group){
            if(at.HasValue&&now<=at.Value)return track.Offset;
            Vector travel=previousOwner is {} last?anchor-WorldMap.Pixel(last,zoom):default;
            travel.X=Math.IEEERemainder(travel.X,512*Math.Pow(2,zoom));
            previousOwner=owner.Point;at=now;
            return track.Step(now,travel,owner.Moving,owner.FacingRight,combat?RearMotion.Combat:RearMotion.Cosmetic,group:group);
        }
        internal Vector Step(Vector travel,bool walking,bool right,long now,Point origin,FollowerSpace space,Func<Point,Point,bool> clear,double? spawnHeading=null,FollowerGroup? group=null)=>
            track.Step(now,travel,walking,right,combat?RearMotion.Combat:RearMotion.Cosmetic,origin,space,clear,spawnHeading:spawnHeading,group:group);
    }
    internal readonly FollowerGroups Groups=new();
    readonly Dictionary<string,Motion> pets=new();
    internal bool Active=>pets.Count>0;
    public IReadOnlyList<WorldActor> Sample(IEnumerable<(WorldActor owner,PetVisual pet)> pairs,int zoom,long now)
    {
        var result=new List<WorldActor>();var seen=new HashSet<string>();
        double world=512*Math.Pow(2,zoom);
        foreach(var (owner,pet) in pairs){
            if(owner.InCombat)continue;
            var key=owner.Id+":"+pet.Id;if(!seen.Add(key))continue;
            if(!pets.TryGetValue(key,out var state))pets[key]=state=new(key,pet.ClassPet);
            var anchor=WorldMap.Pixel(owner.Point,zoom);
            var p=anchor+state.Advance(owner,anchor,zoom,now,Groups.ForOwner(owner.Id,now));
            var location=new GeoPoint(Math.Atan(Math.Sinh(Math.PI*(1-2*p.Y/world)))*180/Math.PI,
                ((p.X/world*360)%360+360)%360-180);
            result.Add(new WorldActor(pet.Name,location,pet.ClassPet?"class_pet":"companion",key,null,state.Right,
                pet.AssetKey,state.Walking(now),false,owner.Ghost,Flourish:state.Flourish));
        }
        foreach(var key in pets.Keys.Where(k=>!seen.Contains(k)).ToArray())pets.Remove(key);
        return result;
    }
}
