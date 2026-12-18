using System.Windows;

namespace IRLMMO.Desktop;

// WorldMapFollowerEngine offsets are physical pixels. Our projected map and the
// 160x144 avatar, 46dp companion and class-pet frames use logical layout units.
internal sealed record FollowerTuning(double TrailMin,double TrailMax,double SideMin,double SideMax,
    double Speed,double IdleMin,double IdleMax,double Clearance,double Radius,double IdleSpeed,double Snap)
{
    internal static readonly FollowerTuning Assistant=new(132,168,8,28,220,112,148,96,184,54,1100);
}

// Presentation state only. Track each assistant relative to the previous one
// in the formation, and each pet relative to its own player.
internal sealed class FollowerTrack(string id,string owner,int zoom,FollowerTuning tuning)
{
    const double Density=AndroidDisplay.ReferencePixelsPerDp;
    internal readonly string Owner=owner;
    internal readonly int Zoom=zoom;
    readonly Random random=new(id.ToLowerInvariant().Aggregate(0,(h,c)=>unchecked(h*31+c))^0x51A17A11);
    readonly double world=512*Math.Pow(2,zoom);
    Point position,target;
    Point? prior;
    long at,walkUntil,motionUntil,next;
    bool trailing;
    double angle=90,idleHeading=90,behind,lateral;
    Vector forward=new(1,0);
    internal bool Right {get;private set;}
    internal bool Walking(long now)=>now<walkUntil;
    internal GeoPoint Location=>ToGeo(position);
    internal GeoPoint ToGeo(Point point)=>new(Math.Atan(Math.Sinh(Math.PI*(1-2*point.Y/world)))*180/Math.PI,
        ((point.X/world*360)%360+360)%360-180);
    internal Point Target=>position;
    internal readonly FollowerPlacement Placement=new();
    // Keep just the last link of the predecessor's walk. A corner should lead
    // the next actor toward that corner, never out past the walked path.
    readonly LinkedList<(Point Foot,double Distance)> path=new();
    FollowerTrack? predecessor;
    Point sample;
    double length,reverseTravel,facingAnchor;
    bool turningBack;
    Point Trail(Point p,double gap){
        if(path.Count==0){
            length=0;sample=p-forward*gap;
            path.AddLast((sample,0));
        }
        double step=(p-sample).Length;
        if(step>.5){
            length+=step;sample=p;
            path.AddLast((p,length));
        }
        double atDistance=length+(p-sample).Length-gap;
        while(path.First?.Next is {} second&&second.Value.Distance<=atDistance)path.RemoveFirst();
        var from=path.First!.Value;
        if(path.First.Next==null)return from.Foot;
        var to=path.First.Next.Value;
        double mix=Math.Clamp((atDistance-from.Distance)/(to.Distance-from.Distance),0,1);
        return from.Foot+(to.Foot-from.Foot)*mix;
    }
    internal Point FollowParty(Point parent,bool moving,bool right,FollowerTrack? previousLink,string name,
        FollowerSpace space,long now,Func<Point,Point,bool>? clear=null,Point? fallback=null){
        // Each link chases the previous visible position, including detours.
        if(predecessor!=previousLink){
            predecessor=previousLink;path.Clear();reverseTravel=0;
            next=0;
        }
        if(previousLink!=null){
            parent=previousLink.Placement.Foot;
            moving=previousLink.Placement.Walking(now);
            right=previousLink.Right;
        }
        if(prior is {} last&&Zoom>0)parent.X=last.X+Math.IEEERemainder(parent.X-last.X,world);
        bool reset=prior==null||now-at>1000||(parent-prior.Value).Length>tuning.Snap/Density;
        if(reset){prior=null;next=motionUntil=walkUntil=0;trailing=false;angle=idleHeading=90;}
        // Filter sub-pixel sync corrections before they become recorded steps.
        if(prior is {} anchor&&(parent-anchor).Length<.75)parent=anchor;
        bool facing=Right;
        Advance(parent,moving,right,now,previousLink==null?108:98,previousLink);
        var foot=Placement.Place(parent,position,name,space,now,clear,fallback);
        position=foot;
        // Resolve facing from actual travel after collision handling. Require
        // several pixels of sustained travel to reverse a walking sprite.
        if(reset)facingAnchor=foot.X;
        else{
            Right=facing;
            if(Math.Abs(foot.X-facingAnchor)>=4)Right=foot.X>facingAnchor;
            facingAnchor=Right?Math.Max(facingAnchor,foot.X):Math.Min(facingAnchor,foot.X);
        }
        return foot;
    }

    double Range(double min,double max)=>min+random.NextDouble()*(max-min);
    internal void Advance(WorldActor lead,long now)=>Advance(WorldMap.Pixel(lead.Point,Zoom),lead.Moving,lead.FacingRight,now);
    internal void Advance(Point p,bool walking,bool right,long now,double clearance=0,FollowerTrack? previousLink=null){
        if(prior!=null&&now<=at)return;
        double dt=Math.Clamp((now-at)/1000d,.001,.12);at=now;
        bool first=prior==null;
        Vector travel=default;
        if(prior is {} last){
            // Unwrap at the dateline before deriving a direction. Small WASD
            // steps can be well below Android's GPS bearing threshold.
            if(Zoom>0)p.X=last.X+Math.IEEERemainder(p.X-last.X,world);
            travel=p-last;
            if(travel.Length>tuning.Snap/Density){first=true;next=0;travel=default;path.Clear();}
            if(travel.Length>.05){
                var bearing=travel/travel.Length;
                if(previousLink==null||previousLink.turningBack||Vector.Multiply(bearing,previousLink.forward)>.45||
                    Vector.Multiply(previousLink.forward,forward)<-.6){
                    // Distinguish true changes of direction from the little
                    // lateral adjustments made by an idle or turning walker.
                    var nextHeading=previousLink?.forward??bearing;
                    // A single correction or key tap must not reverse the line.
                    bool reversing=Vector.Multiply(nextHeading,forward)<-.6||
                        previousLink?.turningBack==true&&Vector.Multiply(nextHeading,forward)<.99;
                    reverseTravel=reversing?reverseTravel+travel.Length:0;
                    if(!reversing||previousLink!=null||reverseTravel>=6){
                        if(reversing){path.Clear();turningBack=true;}
                        forward=nextHeading;reverseTravel=0;
                    }
                }
            }
        }else{
            forward=previousLink?.forward??new(0,-1);Right=right;path.Clear();reverseTravel=0;turningBack=false;
        }
        prior=p;
        if(previousLink?.trailing!=false&&(walking||travel.Length>.05))motionUntil=now+1400;
        bool moving=now<motionUntil;
        if(moving!=trailing){
            trailing=moving;next=0;
            if(!moving){
                // Stop around the point reached on the route. A small idle step
                // by one assistant should never send the next around a corner.
                reverseTravel=0;turningBack=false;
                var offset=position-p;
                angle=idleHeading=Math.Atan2(offset.Y,offset.X)*180/Math.PI;
            }
        }
        // Android trail offsets are physical pixels. In the Windows map the
        // player also has pets on both flanks and a vertical stack of two badges.
        if(moving){
            if(clearance>0){
                behind=clearance;lateral=0;
            }else if(now>=next){
                behind=Range(tuning.TrailMin,tuning.TrailMax)/Density;
                lateral=Range(tuning.SideMin,tuning.SideMax)/Density*(random.Next(2)==0?-1:1);
                next=now+random.Next(3500,6501);
            }
            // On a U-turn the old route is now in front. Walk directly back
            // through the line until behind this link, then record its trail again.
            double spacing=Math.Max(behind,clearance);
            if(turningBack&&Vector.Multiply(p-position,forward)>=spacing-3)turningBack=false;
            var anchor=turningBack?p-forward*spacing:Trail(p,spacing);
            target=anchor+new Vector(-forward.Y,forward.X)*lateral;
        }else if(clearance>0&&!first){
            // Rest where this link stopped. Re-rolling idle offsets on each
            // predecessor creates a perpetual wave of tiny chase corrections.
            target=position;
        }else{
            double radius=(target-p).Length*Density;
            bool crowded=radius<Math.Max(tuning.Clearance,clearance*Density-30);
            bool separated=radius>Math.Max(tuning.Radius,clearance*Density+30);
            if(next==0||crowded||separated||now>=next&&(position-target).Length<=2.5/Density){
                if(next!=0)angle=idleHeading+Range(-10,10);
                double radians=angle*Math.PI/180;
                target=p+new Vector(Math.Cos(radians),Math.Sin(radians))*Math.Max(clearance,Range(tuning.IdleMin,tuning.IdleMax)/Density);
                next=now+random.Next(2800,6201);
            }
        }
        if(first||(position-p).Length>=tuning.Snap/Density)position=target;
        var previous=position;
        var delta=target-position;
        double gap=delta.Length;
        if(gap>2.5/Density){
            // The unscaled Windows map can scroll faster than a scaled follower.
            // Match the leader's step plus bounded catch-up after a turn.
            double step=tuning.IdleSpeed/Density*dt;
            if(moving){
                double stride=tuning.Speed/Density*dt;
                step=Math.Max(stride,travel.Length+Math.Min(dt*180,gap*8*dt));
            }
            delta*=Math.Min(1,step/gap);position+=delta;
        }else position=target;
        var displacement=position-previous;
        if(displacement.Length>=.75/Density)walkUntil=now+350;
        if(Math.Abs(displacement.X)>=1.25/Density)Right=displacement.X>0;
        if(!Walking(now))Right=right;
    }
}

// PetFormation.kt. Each pet walks toward its own screen-side target. The
// measured owner displacement is subtracted before taking a step in world space.
internal sealed class CompanionFollowers
{
    internal sealed class Motion(string key,bool combat){
        readonly Random random=new(key.Aggregate(17,(hash,c)=>unchecked(hash*31+c)));
        readonly int sign=combat?1:-1;
        readonly double distance=combat?60:52,restY=combat?28:24;
        Vector offset,goal;
        GeoPoint previousOwner;
        double speed=20;
        long? at;
        long movingUntil,nextTarget,walkUntil;
        bool following;
        internal bool Right {get;private set;}
        internal bool Walking(long now)=>now<walkUntil;
        double Range(double min,double max)=>min+random.NextDouble()*(max-min);

        internal Vector Advance(WorldActor owner,Point anchor,int zoom,long now){
            if(at.HasValue&&now<=at.Value)return offset;
            // Reproject at the current zoom so camera and zoom changes do not
            // register as player steps. Wrap the longitude at the dateline.
            Vector travel=at.HasValue?anchor-WorldMap.Pixel(previousOwner,zoom):default;
            travel.X=Math.IEEERemainder(travel.X,512*Math.Pow(2,zoom));
            previousOwner=owner.Point;
            return Step(travel,owner.Moving,owner.FacingRight,now);
        }

        internal Vector Step(Vector travel,bool walking,bool right,long now){
            if(at.HasValue&&now<=at.Value)return offset;
            var elapsed=now-at;
            at=now;
            if(elapsed==null||elapsed>1000||travel.Length>120){
                offset=goal=new(sign*distance,restY);
                following=false;movingUntil=walkUntil=0;
                Right=right;
                nextTarget=now+random.Next(650,1701);
                return offset;
            }
            double dt=Math.Min(.12,elapsed.Value/1000d);
            if(walking||travel.Length>.05)movingUntil=now+400;
            bool moving=now<movingUntil;
            if(moving!=following){
                following=moving;
                nextTarget=moving?now:now+random.Next(450,1101);
            }
            if(now>=nextTarget){
                if(moving){
                    goal=new(sign*(distance+Range(-3,3)),restY+Range(-3,5));
                    nextTarget=now+random.Next(3500,6501);
                }else{
                    goal=new(sign*(distance+Range(-8,12)),Range(-24,34));
                    if((goal-offset).Length<16)goal.Y=offset.Y<5?31:-21;
                    speed=Range(16,26);
                    nextTarget=long.MaxValue;
                }
            }
            var previous=offset;
            offset-=travel;
            var delta=goal-offset;
            double gap=delta.Length;
            double step=moving?gap*(1-Math.Exp(-10*dt)):speed*dt;
            if(gap<=step+.35){
                offset=goal;
                if(nextTarget==long.MaxValue)nextTarget=now+random.Next(1500,4301);
            }else offset+=delta*(step/gap);
            offset.X=sign*Math.Clamp(sign*offset.X,distance-10,distance+14);
            offset.Y=Math.Clamp(offset.Y,-26,42);

            // Compare actual travel, not the change in offset. Idle walks can
            // be smaller than one logical pixel on a high refresh rate display.
            var displacement=travel+offset-previous;
            if(displacement.Length>dt*5)walkUntil=now+350;
            if(Math.Abs(displacement.X)>dt*8)Right=displacement.X>0;
            else if(!Walking(now))Right=right;
            return offset;
        }
    }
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
            var p=anchor+state.Advance(owner,anchor,zoom,now);
            var location=new GeoPoint(Math.Atan(Math.Sinh(Math.PI*(1-2*p.Y/world)))*180/Math.PI,
                ((p.X/world*360)%360+360)%360-180);
            result.Add(new WorldActor(pet.Name,location,pet.ClassPet?"class_pet":"companion",key,null,state.Right,
                pet.AssetKey,state.Walking(now),false,owner.Ghost));
        }
        foreach(var key in pets.Keys.Where(k=>!seen.Contains(k)).ToArray())pets.Remove(key);
        return result;
    }
}
