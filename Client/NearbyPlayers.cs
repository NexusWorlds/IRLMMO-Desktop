using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

internal sealed record PetVisual(string Id,string Name,string AssetKey,bool ClassPet,bool CombatCapable=true)
{
    public static PetVisual? Parse(JsonNode? value,bool classPet)
    {
        var id=(classPet?value.Str("classPetId",value.Str("classCompanionId")):value.Str("characterCompanionId")).Trim();var asset=value.Str("visualAssetKey").Trim();
        return id.Length>0&&asset.Length>0?new(id,value.Str("displayName",classPet?"Pet":"Companion"),asset,classPet,value.Bool("isCombatCapable",true)):null;
    }
}
internal sealed record NearbyVisualRequest(string CharacterId,string AppearanceVersion,string EquipmentVersion)
{
    public string Path => "/api/game/nearby-players/"+Uri.EscapeDataString(CharacterId)+"/visual?appearanceVersion="+Uri.EscapeDataString(AppearanceVersion)+"&equipmentVisualVersion="+Uri.EscapeDataString(EquipmentVersion);
}

// Mirrors Android's roster/delta/disappearance protocol and bounded latest-state
// interpolation. All methods run on the owner's UI dispatcher. Local visuals are
// presentation only; they never generate a server position or a presence update.
internal sealed class NearbyPlayers(string localId)
{
    sealed class Entry(string id,GeoPoint point,long now)
    {
        public readonly string Id=id;
        public GeoPoint From=point,Target=point;
        public long Sequence=long.MinValue,Received=now,Started=now,Duration;
        public string Name="Nearby adventurer",Guild="",AppearanceVersion="",EquipmentVersion="";
        public int Level;
        public bool Facing,Running,Ghost,Combat,GuildInvite;
        public bool? PartyInvite;
        public PetVisual? Pet,ClassPet;
        public JsonNode? Appearance;
        public JsonNode[] Assistants=[];
        public NearbyVisualRequest? Pending;
        public long RetryAt,MovingUntil;
        public GeoPoint Sample(long now)
        {
            double f=Duration<=0?1:Math.Clamp((now-Started)/(double)Duration,0,1);
            // Linear interpolation avoids braking at every packet while walking continuously.
            var longitude=From.Longitude+Math.IEEERemainder(Target.Longitude-From.Longitude,360)*f;
            return new(From.Latitude+(Target.Latitude-From.Latitude)*f,((longitude+540)%360)-180);
        }
        public WorldActor Actor(long now)
        {
            bool moving=now<MovingUntil||now<Started+Duration&&From.Distance(Target)>=.15;
            return new WorldActor(Name,Sample(now),"player",Id,Appearance,Facing,"",moving,moving&&Running,Ghost,Combat,Guild,Level,AppearanceVersion:AppearanceVersion,EquipmentVersion:EquipmentVersion,PartyInvite:PartyInvite,GuildInvite:GuildInvite);
        }
    }
    readonly Dictionary<string,Entry> entries=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,(long seq,long until)> removed=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<(string,string,string),JsonNode> visuals=new();
    public int Count=>entries.Count;
    internal JsonNode[] Assistants(string owner)=>entries.GetValueOrDefault(owner)?.Assistants??[];
    static long Sequence(JsonNode? n)=>long.TryParse(n.Str("sequence"),out long value)?value:0;
    static bool Point(JsonNode? n,out GeoPoint point)
    {
        point=new(n.Num("latitude",double.NaN),n.Num("longitude",double.NaN));return point.Valid;
    }
    public void Accept(string eventName,JsonNode? payload,GeoPoint local,long now)
    {
        if(payload==null)return;
        Sweep(local,now);
        switch(eventName)
        {
            case "NearbyStateUpdated":
                // A roster is a response for its requesting character. A movement
                // broadcast can identify the moving character at the envelope level,
                // not the receiving client: Android processes each entry in players.
                var kind=payload.Str("updateKind").Trim();
                var roster=kind.Equals("roster",StringComparison.OrdinalIgnoreCase);
                var addressed=payload.Str("characterId").Trim();
                if(roster&&addressed.Length>0&&!addressed.Equals(localId,StringComparison.OrdinalIgnoreCase))return;
                if(payload.At("players") is not JsonArray)return;
                var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var player in payload.Rows("players")){
                    var id=player.Str("characterId").Trim();if(id.Length>0&&Point(player,out _))ids.Add(id);
                    Upsert(player,local,now,roster||kind.Equals("life_state",StringComparison.OrdinalIgnoreCase));
                }
                if(roster)foreach(var id in entries.Keys.Where(id=>!ids.Contains(id)).ToArray())Remove(id,entries[id].Sequence,now);
                break;
            case "PlayerAppeared": Upsert(payload.At("player"),local,now,false);break;
            case "PlayerDisappeared":
                var gone=payload.Str("characterId").Trim();var seq=Sequence(payload);
                if(entries.TryGetValue(gone,out var e)&&(seq<=0||seq>=e.Sequence))Remove(gone,Math.Max(seq,e.Sequence),now);
                break;
        }
    }
    void Remove(string id,long seq,long now)
    {
        entries.Remove(id);removed[id]=(seq,now+60000);
        if(removed.Count>512)removed.Remove(removed.Keys.First());
    }
    void Upsert(JsonNode? n,GeoPoint local,long now,bool equalRefresh)
    {
        var id=n.Str("characterId").Trim();
        if(id.Length==0||id.Equals(localId,StringComparison.OrdinalIgnoreCase)||!Point(n,out var point))return;
        var seq=Sequence(n);
        if(removed.TryGetValue(id,out var gone)&&gone.until>now&&seq<=gone.seq)return;
        if(local.Distance(point)>500){if(entries.TryGetValue(id,out var outer)&&seq>=outer.Sequence)Remove(id,seq,now);return;}
        bool isNew=!entries.TryGetValue(id,out var e);
        if(isNew){if(entries.Count>=256)return;entries[id]=e=new(id,point,now);}
        if(seq<e!.Sequence||seq==e.Sequence&&!equalRefresh)return;
        // An absent list is a movement delta. An explicit [] retires the line.
        if(n.At("partyAssistants") is JsonArray){
            e.Assistants=n.Rows("partyAssistants").Where(a=>a.Str("characterId")!=""&&a.Str("displayName")!=""&&a.Int("assistantFormationIndex")>0)
                .OrderBy(a=>a.Int("assistantFormationIndex")).Take(4).Select(a=>{
                    var member=a.DeepClone();
                    member["assistantSummonerCharacterId"]=id;
                    member["memberKind"]="party_assistant";
                    return member;
                }).ToArray();
        }
        if(seq>e.Sequence)
        {
            var current=e.Sample(now);var dx=Math.IEEERemainder(point.Longitude-current.Longitude,360);
            var distance=current.Distance(point);var interval=now-e.Started;
            e.From=isNew||distance>=150?point:current;e.Target=point;e.Started=now;
            e.Duration=isNew||distance>=150?0:Math.Clamp(interval,220,1000);
            if(Math.Abs(dx)>1e-9)e.Facing=dx>0;
            else if(n.At("headingDegrees")!=null){var horizontal=Math.Sin(n.Num("headingDegrees")*Math.PI/180);if(Math.Abs(horizontal)>.1)e.Facing=horizontal>0;}
            double speed=n.Num("speedMetersPerSecond");var motion=n.Str("movementState").ToLowerInvariant();
            e.MovingUntil=speed>=.5&&motion is not ("stationary" or "idle" or "unknown")?now+1500:0;
            e.Running=speed>=3.5||motion is "running" or "moving";
            e.Sequence=seq;
        }
        e.Received=now;e.Name=n.Str("displayName","Nearby adventurer");e.Guild=n.Str("guildTag").Trim().ToUpperInvariant();e.Level=Math.Max(0,n.Int("level"));
        if(n.At("canInviteToParty")!=null)e.PartyInvite=n.Bool("canInviteToParty");
        e.GuildInvite=n.Bool("canInviteToGuild");
        e.Ghost=n.Str("lifeState")=="ghost"||n.Str("worldState")=="ghost";
        e.Combat=n.Str("worldState") is "in_combat" or "encounter_locked";
        e.Pet=PetVisual.Parse(n.At("activeCompanion"),false);e.ClassPet=PetVisual.Parse(n.At("activeClassPet"),true);
        var av=n.Str("appearanceVersion").Trim();var eq=n.Str("equipmentVisualVersion").Trim();
        if(av!=e.AppearanceVersion||eq!=e.EquipmentVersion)
        {
            e.AppearanceVersion=av;e.EquipmentVersion=eq;e.Appearance=visuals.GetValueOrDefault((id.ToLowerInvariant(),av,eq));e.Pending=null;e.RetryAt=0;
        }
    }
    public void Sweep(GeoPoint local,long now)
    {
        foreach(var id in removed.Where(p=>p.Value.until<=now).Select(p=>p.Key).ToArray())removed.Remove(id);
        foreach(var e in entries.Values.Where(e=>now-e.Received>60000||local.Distance(e.Target)>500).ToArray())
            entries.Remove(e.Id); // a legitimate newer roster may bring an out-of-range player back.
    }
    public IReadOnlyList<WorldActor> Actors(GeoPoint local,long now)
    {
        Sweep(local,now);return entries.Values.Select(e=>e.Actor(now)).ToArray();
    }
    public IEnumerable<(WorldActor owner,PetVisual pet)> Pets(GeoPoint local,long now)
    {
        Sweep(local,now);
        foreach(var e in entries.Values){var a=e.Actor(now);if(e.Pet!=null)yield return (a,e.Pet);if(e.ClassPet!=null)yield return (a,e.ClassPet);}
    }
    public IReadOnlyList<NearbyVisualRequest> BeginVisualRequests(long now,int count)
    {
        var result=new List<NearbyVisualRequest>();
        foreach(var e in entries.Values.Where(e=>e.Appearance==null&&e.Pending==null&&e.RetryAt<=now&&e.AppearanceVersion.Length>0&&e.EquipmentVersion.Length>0).Take(count))
        {e.Pending=new(e.Id,e.AppearanceVersion,e.EquipmentVersion);result.Add(e.Pending);}
        return result;
    }
    public bool CompleteVisual(NearbyVisualRequest request,JsonNode? result,long now)
    {
        if(!entries.TryGetValue(request.CharacterId,out var e)||e.Pending!=request)return false;
        e.Pending=null;
        if(result==null||!result.Str("characterId").Equals(request.CharacterId,StringComparison.OrdinalIgnoreCase)||result.Str("appearanceVersion")!=request.AppearanceVersion||result.Str("equipmentVisualVersion")!=request.EquipmentVersion||result.At("effectiveAppearance") is not JsonObject appearance)
        {e.RetryAt=now+10000;return false;}
        e.Appearance=appearance.DeepClone();if(visuals.Count>=64)visuals.Remove(visuals.Keys.First());visuals[(e.Id.ToLowerInvariant(),request.AppearanceVersion,request.EquipmentVersion)]=e.Appearance;return true;
    }
    public void Clear(){entries.Clear();removed.Clear();visuals.Clear();}
}
