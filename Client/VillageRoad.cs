using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace IRLMMO.Desktop;

// Mirrors VillageRoadEvidenceCollector. This is a layout hint only. The server
// chooses the actual anchor, candidate, restrictions and placement.
internal static class VillageRoadEvidence
{
    static uint JavaHash(string s)=>s.Aggregate(0u,(hash,c)=>unchecked(hash*31+c));
    static JsonObject Vertex(GeoPoint p)=>new(){["latitude"]=p.Latitude,["longitude"]=p.Longitude};
    static JsonObject Evidence(string id,string kind,List<GeoPoint> points,Dictionary<string,string>? tags=null){
        string Tag(string name)=>tags?.GetValueOrDefault(name)?.ToLowerInvariant()??"";
        string service=Tag("service") is {Length:>0} s?s:Tag("subclass");
        bool Flag(string key)=>Tag("brunnel")==key||Tag(key)=="true";
        return new(){
            ["sourceKind"]=tags==null?"adaptive_home_village_layout_v1":"first_party_vector_road_evidence_v1",
            ["sourceRevision"]=tags==null?"home-anchor-layout-v1":"openfreemap-transportation-v1:openmaptiles",
            ["featureId"]=id[..Math.Min(id.Length,180)],["roadClass"]=kind[..Math.Min(kind.Length,80)],
            ["serviceKind"]=service==""?null:service,["isTunnel"]=Flag("tunnel"),["isBridge"]=Flag("bridge"),
            ["isRailway"]=false,["isWaterway"]=false,["accessRestricted"]=Tag("access") is "private" or "no" or "restricted",
            ["capturedAtUtc"]=DateTimeOffset.UtcNow,["vertices"]=new JsonArray(points.Select(Vertex).ToArray())
        };
    }
    internal static JsonObject Collect(GeoPoint anchor,IEnumerable<KeyValuePair<(int z,int x,int y),List<MapFeature>>> tiles){
        if(!anchor.Valid)throw new InvalidOperationException("Waiting for your current location.");
        double best=75;JsonObject? result=null;int count=0;
        foreach(var ((z,x,y),features) in tiles){
            double scale=Math.Pow(2,z);
            foreach(var f in features){
                if(f.Layer!="transportation"||f.Type!=2||f.Extent<=0)continue;
                if(++count>750)break;
                List<GeoPoint>? line=null;int index=0;double closest=double.PositiveInfinity;
                foreach(var part in f.Parts){
                    var vertices=new List<GeoPoint>();
                    foreach(var p in part){
                        var v=new GeoPoint(Math.Atan(Math.Sinh(Math.PI*(1-2*(y+p.Y/f.Extent)/scale)))*180/Math.PI,
                            360*(x+p.X/f.Extent)/scale-180);
                        var distance=anchor.Distance(v);
                        if(v.Valid&&distance<closest){closest=distance;index=vertices.Count;line=vertices;}
                        vertices.Add(v);
                    }
                }
                if(line==null||closest>best)continue;
                var cropped=line.Skip(Math.Max(0,index-31)).Take(Math.Min(index+33,64)).Where(v=>v.Valid&&anchor.Distance(v)<=315).ToList();
                if(cropped.Count<2)continue;
                var tags=f.Tags;
                var kind=Regex.Replace(tags.GetValueOrDefault("class",tags.GetValueOrDefault("subclass","")).ToLowerInvariant(),"[^a-z0-9_]+","_").Trim('_');
                string id=tags.GetValueOrDefault("osm_id","");
                if(id=="")id=tags.GetValueOrDefault("id","");
                if(id=="")id="transportation-"+JavaHash(FormattableString.Invariant($"{z}/{x}/{y}/{kind}/{line[0].Latitude}/{line[0].Longitude}"));
                result=Evidence(id,kind==""?"mapped_road":kind,cropped,tags);best=closest;
            }
            if(count>750)break;
        }
        if(result!=null)return result;
        string canonical=FormattableString.Invariant($"{anchor.Latitude:F5}|{anchor.Longitude:F5}");
        // UUID.nameUUIDFromBytes in Java uses a version 3 UUID.
        var hash=MD5.HashData(Encoding.UTF8.GetBytes(canonical));
        hash[6]=(byte)((hash[6]&15)|48);hash[8]=(byte)((hash[8]&63)|128);
        var key="home-anchor-"+new Guid(hash,bigEndian:true).ToString()[..24];
        double bearing=JavaHash(canonical)%360*Math.PI/180,north=20*Math.Cos(bearing),east=20*Math.Sin(bearing);
        return Evidence(key,"home_anchor",[anchor.Offset(-north,-east),anchor.Offset(north,east)]);
    }
}
