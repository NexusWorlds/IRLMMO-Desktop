using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

// Android uses Kotlin's seeded Random for both the shuffle and the per-slot jitter.
// Sharing this sequence lets two clients see the same speaker and line.
internal sealed class MerrickChatter
{
    sealed class KotlinRandom {
        int x,y,z,w,v,add;
        internal KotlinRandom(long seed){
            x=(int)seed;y=(int)(seed>>32);w=0;z=0;v=~x;add=unchecked((x<<10)^(y>>>4));
            for(int i=0;i<64;i++)Next();
        }
        int Next(){
            int t=x^(x>>>2);x=y;y=z;z=w;w=v;
            v=t^(t<<1)^v^(v<<4);
            add=unchecked(add+362437);return unchecked(v+add);
        }
        internal int Below(int n){
            if((n&(n-1))==0)return Next()>>>(32-System.Numerics.BitOperations.Log2((uint)n));
            int bits,result;
            do{bits=Next()>>>1;result=bits%n;}while(unchecked(bits-result+n-1)<0);
            return result;
        }
    }
    static int Hash(string value){int h=0;foreach(char c in value)h=unchecked(31*h+c);return h;}
    static int Mod(long n,int count)=>(int)((n%count+count)%count);
    internal static readonly Dictionary<string,string[]> Lines=JsonSerializer.Deserialize<Dictionary<string,string[]>>(
        ClientData.Text("MerrickLines.json"))!;
    readonly Dictionary<string,string[]> choices=new();
    readonly DateTimeOffset opened;
    readonly string room;
    readonly int seed;
    long last=-1;
    DateTimeOffset quietUntil;
    internal sealed record Remark(string Id,string Speaker,string Text,bool? Right,DateTimeOffset At,string Reply="");
    internal MerrickChatter(string id,DateTimeOffset start){
        room=id;opened=start;seed=Hash(id.ToLowerInvariant());
        Configure(null);
    }
    internal void Configure(JsonNode? overrides){
        var groups=new[]{"house","guests","atBoard","atBar","withPet"};
        bool valid=overrides is JsonObject && groups.All(k=>overrides.At(k) is JsonArray a&&a.Count is >0 and <=100 &&
            a.All(l=>l is JsonValue && !string.IsNullOrWhiteSpace(l.ToString()) && l.ToString().Length<=160));
        var random=new KotlinRandom(seed);
        foreach(string group in groups){
            var lines=choices[group]=valid?overrides!.At(group)!.AsArray().Select(x=>x!.ToString()).ToArray():Lines[group].ToArray();
            for(int i=lines.Length-1;i>0;i--){int j=random.Below(i+1);(lines[i],lines[j])=(lines[j],lines[i]);}
        }
    }
    internal DateTimeOffset Due(long slot)=>opened.AddSeconds(12+48*slot+new KotlinRandom((long)seed^slot).Below(slot==0?8:17));
    internal void PlayerSpoke(DateTimeOffset at){var until=at.AddSeconds(14);if(until>quietUntil)quietUntil=until;}
    static bool Valid(string name)=>name.Length is >=1 and <=24&&name.Any(char.IsLetterOrDigit)&&
        name.All(c=>char.IsLetterOrDigit(c)||" '-_.".Contains(c))&&ChatProtocol.Filter(name,true)==name;
    internal Remark? Poll(DateTimeOffset now,IndoorMovement local,JsonNode? roster,bool listening,Dictionary<string,string[]> exchanges){
        if(local.Hall||local.Id!=room||roster.Str("instanceId")!=room)return null;
        long elapsed=now.ToUnixTimeSeconds()-opened.ToUnixTimeSeconds()-12;
        if(elapsed<0)return null;
        long slot=elapsed/48,round=slot/3;
        if(slot<=last)return null;
        var at=Due(slot);if(now<at)return null;
        last=slot;
        if(!listening||now>=at.AddSeconds(6)||at<quietUntil)return null;
        var patrons=roster.Rows("occupants").Where(p=>p.Str("connectionState").Equals("connected",StringComparison.OrdinalIgnoreCase)&&p.Str("floorId").Equals(local.Zone,StringComparison.OrdinalIgnoreCase)&&p.Str("zoneKey").Equals(local.Zone,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(!patrons.Any(p=>p.Str("characterId").Equals(local.Character,StringComparison.OrdinalIgnoreCase)))return null;
        var prefix="merrick:"+room;var key=prefix+":"+slot;
        if(slot%3==2){
            long hash=Hash(prefix);
            var post=IndoorView.Posts[Mod(hash+round,IndoorView.Posts.Length)];
            if(exchanges.TryGetValue(post.Role,out var lines)&&lines.Length>0){
                var parts=lines[Mod(hash+round/IndoorView.Posts.Length,lines.Length)].Split('|',2);
                return new(key,post.Role,parts[0],post.X<220,at,parts.Length>1?parts[1].Trim():"");
            }
        }
        if(slot%3==1){
            var people=patrons.Where(n=>Valid(n.Str("displayName").Trim())).OrderBy(n=>n.Str("characterId"),StringComparer.Ordinal).ToArray();
            if(people.Length>0){
                var person=people[Mod(round+(uint)seed,people.Length)];
                var p=person.Str("characterId").Equals(local.Character,StringComparison.OrdinalIgnoreCase)?local.Server:IndoorMovement.Position(person);
                string group=round%2==1?"guests":(p-new Point(-1230,1740)).Length<=400?"atBoard":
                    person.At("activeCosmeticCompanion")!=null||person.At("activeClassCompanion")!=null?"withPet":
                    (p-new Point(220,1645)).Length<=550?"atBar":"guests";
                var lines=choices[group];
                return new(key,"merrick",lines[Mod(round,lines.Length)].Replace("{name}",person.Str("displayName").Trim()),p.X>=220,at);
            }
        }
        var house=choices["house"];
        return new(key,"merrick",house[Mod(round*2+(slot%3==0?0:1),house.Length)],null,at);
    }
}
