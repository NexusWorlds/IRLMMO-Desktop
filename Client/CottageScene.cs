using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

internal sealed partial class IndoorScene
{
    internal const string Starter="home.starter_cottage.v1", Expanded="home.expanded_cottage.v1";
    internal static bool IsCottage(string plan)=>plan is Starter or Expanded;
    internal static string FloorFor(string plan,string zone)=>plan==DungeonMap.Plan?"test_dungeon":IsCottage(plan)?zone switch{
        "front_yard"=>"yard","interior"=>"ground",_=>throw new InvalidOperationException("Unknown Home zone.")
    }:zone;
    internal string Floor=string.Empty;
    internal Rect PlacementArea;
    internal readonly List<(string Name,Rect Bounds)> Clearances=[];
    internal static Rect Area(int x,int y,int u,int v)=>new(x,y,u-x,v-y);
    internal static string CottageAsset(string plan,string zone)=>zone=="front_yard"
        ?(plan==Expanded?"home_yard_expanded_cottage_v1":"home_yard_starter_v1")
        :(plan==Expanded?"home_shell_expanded_cottage_v1":"home_shell_starter_cottage_v1");

    // Android HomeFloorPlanGeometryCatalog owns interior walk regions. Unlike
    // yards, the interior zone packet only contains the enclosing rectangle.
    (Rect Art,Rect[] Regions,Point Spawn) CottageGeometry(string plan,JsonNode definition)
    {
        bool large=plan==Expanded,yard=Zone=="front_yard";
        Require(definition.Str("assetKey")==CottageAsset(plan,Zone)&&definition.Num("cameraPixelsPerCm")>0&&
            definition.Str("environment")==(yard?"outdoor":"indoor")&&definition.Int("definitionVersion")==(large?3:1));
        var art=large?Area(-1448,-1086,1448,1086):yard?Area(-724,-543,724,543):Area(-700,-500,700,500);
        if(yard){
            var data=JsonNode.Parse(definition.Str("geometryJson"));
            var walk=Bounds(data.At("walkableBounds"));
            var zones=data.Rows("walkableRegions").Select(Bounds).ToArray();
            PlacementArea=Bounds(data.At("placementBounds"));
            Require(zones.Length>0&&zones.All(walk.Contains)&&art.Contains(walk)&&art.Contains(PlacementArea));
            var start=data.At("ownerEntrySpawn");
            if(large)Clearances.AddRange([("house door",Area(-150,585,150,720)),("front fence",Area(-1360,-990,1360,-750)),
                ("front gate",Area(-190,-970,190,-760)),("center path",Area(-190,-875,190,690))]);
            else Clearances.AddRange([("house door",Area(-205,265,85,360)),("front fence",Area(-635,-360,635,-285)),
                ("front gate",Area(-175,-360,125,-255)),("center path",Area(-110,-330,110,330)),("mailbox",Area(-555,-285,-415,-115))]);
            return (art,zones,new Point(start.Int("xCm"),start.Int("yCm")));
        }
        if(large){
            PlacementArea=Area(-1248,-544,1082,706);
            Clearances.AddRange([("exit",Area(-90,-710,200,-500)),("left doorway",Area(-408,436,-168,706)),
                ("right doorway",Area(450,-100,900,190)),("storage",Area(-1248,-120,-1000,120))]);
            return (art,[Area(-1248,-544,-562,696),Area(-1248,436,-328,696),Area(-408,436,-168,706),
                Area(-268,-544,218,696),Area(-476,-544,1082,-14),Area(450,-100,900,190),Area(268,96,1082,696)],new Point(56,-500));
        }
        PlacementArea=Area(-530,-245,500,250);
        Clearances.AddRange([("exit",Area(-260,-250,-100,-110)),("storage",Area(-530,-80,-410,80)),("mailbox",Area(380,-80,500,80))]);
        return (art,[Area(-530,-245,180,250),Area(110,-120,280,110),Area(210,-245,500,140)],new Point(-220,-160));
    }
}
