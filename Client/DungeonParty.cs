using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// DungeonAssistantTrail in centimetres. Sample the leader's walkable route through turns.
internal sealed class DungeonTrail(DungeonMap map)
{
    readonly List<(Point P,double Distance)> path=[];
    bool Clear(Point a,Point b){
        int steps=Math.Max(1,(int)Math.Ceiling((b-a).Length/18));
        for(int i=1;i<=steps;i++)if(!map.Allowed(a+(b-a)*((double)i/steps)))return false;
        return true;
    }
    void Append(Point p){
        if(path.Count==0)path.Add((p,0));
        else if(p!=path[^1].P)path.Add((p,path[^1].Distance+(p-path[^1].P).Length));
    }
    void Start(Point p,double facing){
        path.Clear();List<Point> best=[];
        foreach(int offset in new[]{180,90,-90,0}){
            double a=(facing+offset)*Math.PI/180;
            var line=new List<Point>{p};
            for(int i=1;i<=24;i++){
                var next=p+new Vector(Math.Cos(a),Math.Sin(a))*(18*i);
                if(!Clear(line[^1],next))break;
                line.Add(next);
            }
            if(line.Count>best.Count)best=line;
        }
        best.Reverse();foreach(var item in best)Append(item);
    }
    internal void Observe(Point p,double facing){
        if(path.Count==0||(p-path[^1].P).Length>210){Start(p,facing);return;}
        var last=path[^1].P;
        if((p-last).Length<2)return;
        if(!Clear(last,p)){
            var corner=new Point(p.X,last.Y);
            if(!Clear(last,corner)||!Clear(corner,p))corner=new Point(last.X,p.Y);
            if(!Clear(last,corner)||!Clear(corner,p)){Start(p,facing);return;}
            Append(corner);
        }
        Append(p);
        while(path.Count>2&&path[^1].Distance-path[1].Distance>=470)path.RemoveAt(0);
    }
    internal Point At(int index,int count){
        double spacing=Math.Min(105,(path[^1].Distance-path[0].Distance)/count);
        double target=path[^1].Distance-spacing*(index+1);
        for(int i=1;i<path.Count;i++){
            var (end,d)=path[i];var (start,from)=path[i-1];
            if(d>=target)return start+(end-start)*Math.Clamp((target-from)/(d-from),0,1);
        }
        return path[0].P;
    }
}

internal sealed partial class WorldMap
{
    internal void DungeonPlate(DrawingContext dc,WorldActor actor,Point foot,double scale){
        double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        creatures.DrawCreaturePlate(dc,actor,foot,dpi,false,scale,IndoorScene.DungeonZoom);
    }
}

internal sealed partial class IndoorView
{
    readonly Dictionary<string,DungeonTrail> trails=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Guest> followers=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,double> facings=new(StringComparer.OrdinalIgnoreCase);
    JsonNode[] assistants=[];
    HashSet<string>? activeHires;
    internal IEnumerable<string> AssistantIds=>followers.Keys;
    internal bool OnFloor(string id)=>followers.ContainsKey(id)||guests.ContainsKey(id);
    readonly Dictionary<string,JsonObject> partyLooks=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,DungeonMemberLook> runLooks=new(StringComparer.OrdinalIgnoreCase);
    internal JsonNode? DungeonGuestAppearance(string id)=>guests.TryGetValue(id,out var actor)?actor.Appearance:null;
    internal void SyncDungeonLooks(JsonNode? snapshot){
        partyLooks.Clear();
        foreach(var m in snapshot.At("party").Rows("members")){
            if(m.Str("characterId")==""||m.Str("memberKind").Equals("party_assistant",StringComparison.OrdinalIgnoreCase))continue;
            if(m.At("effectiveAppearance") is JsonObject {Count:>0} outfit)
                partyLooks[m.Str("characterId")]=outfit;
        }
        foreach(var (id,g) in guests)
            if(runLooks.TryGetValue(id,out var look))g.SetOutfit(look.Resolve(partyLooks.GetValueOrDefault(id)));
    }

    // Old servers send a JSON string containing only the base outfit. Position updates can omit either field.
    sealed class DungeonMemberLook {
        JsonObject basic=new();
        JsonObject? effective;
        string? previousBase,previousEffective;
        static JsonObject? Read(JsonNode? value,ref string? previous){
            if(value is JsonObject obj){previous=null;return obj.Count>0?obj:null;}
            if(value is not JsonValue scalar||!scalar.TryGetValue<string>(out var json)||json==previous)return null;
            previous=json;
            try{return JsonNode.Parse(json) is JsonObject {Count:>0} look?look:null;}
            catch(System.Text.Json.JsonException){return null;}
        }
        internal void Update(JsonNode member){
            basic=Read(member.At("appearance"),ref previousBase)??basic;
            if(member is not JsonObject row||!row.TryGetPropertyValue("effectiveAppearance",out var value))return;
            if(value==null){effective=null;previousEffective=null;}
            else effective=Read(value,ref previousEffective)??effective;
        }
        internal JsonObject Resolve(JsonObject? party)=>effective??party??basic;
    }
    internal void ResetTrails(){trails.Clear();roomTracks.Clear();}
    internal void ApplyDungeon(JsonNode state,bool partyFromRun=true){
        var map=Scene!.Dungeon!;
        map.ApplyEvents(state);
        if(state.At("adventureTags") is JsonObject tags){
            var levels=state.At("adventureLevels");
            foreach(var placement in map.Objects){
                if(placement.Int("kind")!=0)continue;
                var key=placement.Str("id");
                int level=levels.Int(key),locked=tags.Int(key);
                if(level>0)placement["adventureBase"]=level;
                level=locked>0?locked:placement.Int("adventureBase",placement.Int("level"));
                if(level!=placement.Int("level"))placement["level"]=level;
                if(placement.Bool("adventureAssist")!=(locked>0))placement["adventureAssist"]=locked>0;
            }
        }
        if(state is JsonObject row && (row.ContainsKey("npcQuests") || row.ContainsKey("quest"))){
            npcQuestStates.Clear();
            foreach(var q in state.Rows("npcQuests").Where(q=>!q.Bool("turnedIn"))){
                var giver=q.Str("offerNpcId");
                string indicator=!q.Bool("accepted")?"quest":q.Int("progress")>=q.Int("required",1)?"quest_complete":"quest_active";
                npcQuestStates[giver]=CombineQuestMarker(npcQuestStates.GetValueOrDefault(giver,"none"),indicator);
            }
        }
        if(state.At("quest") is {} quest){
            questNpc=quest.Str("id")==""?"":quest.Str("offerNpcId");
            questState=questNpc==""||state.Bool("questTurnedIn")?"none":!state.Bool("questAccepted")?"quest":
                quest.Int("progress")>=quest.Int("required")?"quest_complete":"quest_active";
        }
        static HashSet<string> Ids(JsonArray ids)=>ids.Select(n=>n!.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(state.At("open") is JsonArray open)map.Open=Ids(open);
        if(state.At("defeated") is JsonArray defeated)map.Defeated=Ids(defeated);
        if(state.At("offDuty") is JsonArray offDuty)map.Defeated.UnionWith(Ids(offDuty));
        if(partyFromRun&&state.At("assistants") is JsonArray)
            assistants=state.Rows("assistants").Where(m=>m.Str("memberKind").Equals("party_assistant",StringComparison.OrdinalIgnoreCase)&&m.Str("characterId")!=""&&m.Str("assistantSummonerCharacterId")!="")
                .OrderBy(m=>m.Int("assistantFormationIndex")>0?m.Int("assistantFormationIndex"):int.MaxValue).ToArray();
        // An omitted delta keeps the previous hire set. An explicit [] parks all paid hires.
        if(partyFromRun&&state.At("activeHires") is JsonArray active)activeHires=Ids(active);
        if(state.At("members") is JsonArray){
            var seen=new HashSet<string>();
            foreach(var member in state.Rows("members")){
                string id=member.Str("characterId");
                if(id==""||id==Local.Character||!seen.Add(id))continue;
                var pos=IndoorMovement.Position(member);
                if(!runLooks.TryGetValue(id,out var look))runLooks[id]=look=new();
                look.Update(member);
                var outfit=look.Resolve(partyLooks.GetValueOrDefault(id));
                if(!guests.TryGetValue(id,out var g)||g.Name!=member.Str("name"))
                    guests[id]=g=new(id,member.Str("name"),outfit,pos);
                else g.SetOutfit(outfit);
                g.Cosmetic=RoomPet(member,false,g.Cosmetic);
                g.ClassPet=RoomPet(member,true,g.ClassPet);
                facings[id]=member.Num("facingDegrees",facings.GetValueOrDefault(id));
                g.Right=facings[id] is >=0 and <180;
                if(g.To!=pos){g.From=(pos-g.To).Length>210?pos:g.At(Environment.TickCount64);g.To=pos;g.Changed=Environment.TickCount64;}
            }
            foreach(var id in guests.Keys.Except(seen).ToArray()){guests.Remove(id);runLooks.Remove(id);trails.Remove(id);facings.Remove(id);}
        }
        // SyncParty also calls this method with an assistant-only delta.
        facings[Local.Character]=state.Num("facingDegrees",facings.GetValueOrDefault(Local.Character,Local.Left?180:0));
        ProjectParty(Environment.TickCount64);
        InvalidateVisual();
    }
    readonly Dictionary<string,FollowerTrack> roomTracks=new(StringComparer.OrdinalIgnoreCase);
    IndoorScene? partyScene;
    internal IEnumerable<Point> AssistantFeet=>followers.Values.Select(g=>g.To);
    void ProjectParty(long now,FollowerSpace? space=null){
        if(Scene is not {} room)return;
        if(room!=partyScene){
            partyScene=room;trails.Clear();roomTracks.Clear();followers.Clear();
        }
        if(room.Dungeon==null)return; // Social rooms keep party HUD and pets only.
        var present=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var group in assistants.Where(m=>activeHires==null||!m.Str("displayName").StartsWith("[ai] ",StringComparison.Ordinal)||activeHires.Contains(m.Str("characterId")))
            .GroupBy(m=>m.Str("assistantSummonerCharacterId"),StringComparer.OrdinalIgnoreCase)){
            bool mine=group.Key.Equals(Local.Character,StringComparison.OrdinalIgnoreCase);
            var owner=mine?player:guests.GetValueOrDefault(group.Key);
            if(owner==null||Editing&&mine)continue;
            Point lead=mine?Local.DisplayLocation:owner.At(now);
            bool moving=mine?Local.Animating:now-owner.Changed<190,right=mine?!Local.Left:owner.Right;
            Point origin=room.Logical(lead);
            DungeonTrail? trail=null;
            if(room.Dungeon!=null&&space!=null){
                if(!trails.TryGetValue(group.Key,out trail))trails[group.Key]=trail=new(room.Dungeon);
                trail.Observe(lead,facings.GetValueOrDefault(group.Key));
            }
            int i=0;
            foreach(var m in group){
                string id=m.Str("characterId");
                if(guests.ContainsKey(id)||!present.Add(id))continue;
                var look=m.At("effectiveAppearance")??m.At("appearance")??EmptyAppearance;
                if(!followers.TryGetValue(id,out var g)||g.Name!=m.Str("displayName")||!JsonNode.DeepEquals(g.Appearance,look))
                    followers[id]=g=new(id,m.Str("displayName"),look,lead);
                // Roster changes take effect immediately. Position after reserving players and pets.
                if(space==null)continue;
                if(!roomTracks.TryGetValue(id,out var track)||track.Owner!=group.Key)
                    roomTracks[id]=track=new FollowerTrack(id,group.Key,0);
                var fallback=trail!=null?room.Logical(trail.At(i,group.Count())):origin;
                var foot=track.FollowParty(origin,moving,right,i++,g.Name,space,now,room.ClearPath,fallback,
                    -facings.GetValueOrDefault(group.Key,right?0:180)*Math.PI/180,roomGroups.ForOwner(group.Key,now));
                g.IsFollower=true;
                var pos=room.ToRoom(foot);
                if(track.Placement.Walking(now))g.Changed=now;
                g.Right=track.Right;
                g.From=g.To=pos;
            }
        }
        space?.FitBadges(now);
        foreach(string id in followers.Keys.Where(k=>!present.Contains(k)).ToArray()){
            followers.Remove(id);roomTracks.Remove(id);
        }
    }
    static readonly JsonNode EmptyAppearance=new JsonObject();
    internal Action<JsonNode>? SelectDungeon;
    readonly List<(Rect Area,JsonNode Spawn)> dungeonTargets=[];
    void DrawDungeon(DrawingContext dc,DungeonMap map,IndoorScene.Projection camera){
        map.Draw(dc,camera,VisualTreeHelper.GetDpi(this).PixelsPerDip * (Scene?.WorldZoom??1),catalog);
        WorldLight.Personal(dc,camera.Screen(Local.DisplayLocation),map.Tile*camera.Scale*3.4);
        dungeonTargets.Clear();
        if(map.Project.Claim is {} claim)dungeonTargets.Add((map.Project.ParcelHit,new JsonObject{["id"]="@gift:"+claim}));
        if(!map.Project.Hit.IsEmpty)dungeonTargets.Add((map.Project.Hit,new JsonObject{["id"]="@community"}));
        foreach(var n in map.Objects.Where(n=>n.Int("kind") is 0 or 1)){
            var id=n.Str("id");
            var (cellX,cellY)=map.ActorCell(n);
            var patrol=map.Patrols.GetValueOrDefault(id);
            if(!map.Seen(cellX,cellY)||map.Defeated.Contains(id)||!map.Content.TryGetValue(n.Str("contentId"),out var record))continue;
            Point foot=camera.Screen(map.Anchor(n));
            bool npc=n.Int("kind")==1;
            double scale=npc?1:Math.Clamp(n.Num("scale",1),.1,10);
            if(foot.X < -160*scale||foot.X>camera.Width+160*scale||foot.Y < -80||foot.Y>camera.Height+160*scale)continue;
            if(npc){
                if(!dungeonNpcs.TryGetValue(id,out var g))dungeonNpcs[id]=g=new(id,n.Str("name"),record.At("appearance")??new JsonObject(),map.Anchor(n));
                long clock=Environment.TickCount64;
                bool moving=patrol?.Moving(clock)==true;
                bool flip=patrol?.Right==true&&n.At("walkPath")!=null;
                if(patrol!=null)g.To=map.Anchor(n);
                if(!g.Pending&&clock-g.LastFrame>(moving?50:500))_=g.Refresh(moving);
                if(flip)dc.PushTransform(new ScaleTransform(-1,1,foot.X,foot.Y));
                if(g.Frame!=null)dc.DrawImage(g.Frame,new Rect(foot.X-80,foot.Y-144*.82,160,144));
                if(flip)dc.Pop();
            }else{
                dc.PushTransform(new ScaleTransform(scale,scale,foot.X,foot.Y));
                var creature=new WorldActor(n.Str("name"),default,"creature",id,FacingRight:patrol?.Right==true,Moving:patrol?.Moving(Environment.TickCount64)==true,VisualAssetKey:record.Str("visualAssetKey"),Level:n.Int("level"),
                    Creature:new(n.Bool("interactable"),map.Tile/100.0,"",false,n.Int("startsAs") switch{2=>"hostile",1=>"neutral",_=>"passive"}));
                labels.DrawActorVisual(dc,creature,foot);
                dc.Pop();
                labels.DungeonPlate(dc,creature,foot,scale);
            }
            if(npc){
                var plateTop=foot.Y-64;
                if(patrol!=null&&patrol.Line.Length>0&&Environment.TickCount64<patrol.SpokeAt+5000)
                    WorldMap.PaintSpeech(dc,patrol.Line,foot,plateTop-12,Environment.TickCount64,patrol.SpokeAt,patrol.SpokeAt+5000,
                        VisualTreeHelper.GetDpi(this).PixelsPerDip,camera.Width,camera.Height);
                dc.PushTransform(IndoorScene.LabelTransform(IndoorScene.DungeonZoom,foot.X,plateTop+22));
                labels.NameplateText(dc,n.Str("name"),foot.X,plateTop);
                dc.Pop();
                labels.DrawQuestIndicator(dc,DungeonQuestIndicator(n.Str("contentId")),new Point(foot.X,plateTop+80));
            }
            if(n.Bool("interactable"))dungeonTargets.Add((npc ? new Rect(foot.X-28,foot.Y-110,56,115) : new Rect(foot.X-40*scale,foot.Y-80*scale,80*scale,95*scale),n));
        }
        var origin=camera.Screen(default);
        double size=map.Tile*camera.Scale;
        foreach(var m in map.Markers.Concat(map.Interactions.Props)){
            int kind=m.Int("kind");
            if(!map.Interactions.Props.Contains(m) && !map.Interactions.Direct(m) &&
                (((kind is <9 or >11) && !map.Route(m)) || m.Bool("opening")))continue;
            var cell=m.At("cell");
            int x=cell.Int("x"),y=cell.Int("y");
            if(!map.Seen(x,y))continue;
            if(kind==4 && m.At("spriteTiles") is JsonArray {Count:>0} tiles){
                foreach(var piece in tiles){
                    int col=x+piece.At("offset").Int("x"),row=y+piece.At("offset").Int("y");
                    if(map.Seen(col,row))dungeonTargets.Add((new Rect(origin.X+col*size,
                        origin.Y+(row+m.Num("verticalOffsetTiles"))*size,size,size),m));
                }
                continue;
            }
            double scale=kind==11?DungeonMap.DisplayScale(m,size):1;
            double radius=Math.Max(14,size*.53*Math.Min(1.4,scale));
            var center=new Point(origin.X+(x+.5)*size,origin.Y+(y+m.Num("verticalOffsetTiles")+1-scale/2)*size);
            if(kind==7)dungeonTargets.Add((map.RouteLabel(m,center,size),m));
            dungeonTargets.Add((new Rect(center.X-radius,center.Y-radius,2*radius,2*radius),m));
        }
    }
    async Task PrimeDungeon(DungeonMap dungeon){
        foreach(var n in dungeon.Objects.Where(n=>n.Int("kind") is 0 or 1)){
            if(!dungeon.Content.TryGetValue(n.Str("contentId"),out var record))continue;
            if(n.Int("kind")==0){await labels.PrimePet(record.Str("visualAssetKey"));continue;}
            var id=n.Str("id");
            if(!dungeonNpcs.TryGetValue(id,out var g))dungeonNpcs[id]=g=new(id,n.Str("name"),record.At("appearance")??new JsonObject(),dungeon.Anchor(n));
            await g.Refresh(false);
        }
    }
    readonly Dictionary<string,string> npcQuestStates=new();
    static string CombineQuestMarker(string a,string b) =>
        a=="quest_complete"||b=="quest_complete"?"quest_complete":
        a=="quest"||b=="quest"?"quest":a=="quest_active"||b=="quest_active"?"quest_active":"none";
    internal string DungeonQuestIndicator(string contentId)=>CombineQuestMarker(
        contentId==questNpc?questState:"none",npcQuestStates.GetValueOrDefault(contentId,"none"));
    string questNpc="",questState="none";
    void DrawPartyNames(DrawingContext dc,(Guest g,Point foot)[] visible,long now){
        double zoom=Scene?.WorldZoom??1;
        foreach(var (g,q) in visible){
            if(staff.ContainsKey(g.Id)){DrawStaff(dc,g,q,now);continue;}
            if(roomTracks.TryGetValue(g.Id,out var track)){
                var member=assistants.First(m=>m.Str("characterId")==g.Id);
                if(!track.Placement.Visible)continue;
                bool overhead=track.Placement.Overhead;
                var stack=FollowerSpace.Badge(q,0,overhead);
                if(zoom!=1)dc.PushTransform(IndoorScene.LabelTransform(zoom,q.X,overhead?stack.Bottom:stack.Top));
                labels.DrawAssistantBadges(dc,g.Name,member.Int("level"),member.Str("assistantRoleKey","AI"),q,overhead);
                if(zoom!=1)dc.Pop();
                continue;
            }
            double top=namesBelow.Contains(g.Id)?q.Y+5:q.Y-144*.82+54;
            if(zoom!=1)dc.PushTransform(IndoorScene.LabelTransform(zoom,q.X,top>q.Y?top:top+22));
            labels.NameplateText(dc,g.Name,q.X,top,g.Id,namesBelow.Contains(g.Id));
            if(zoom!=1)dc.Pop();
            labels.DrawBubble(dc,g.Id,q,top);
        }
    }
    readonly Dictionary<string,Guest> dungeonNpcs=[];
}
