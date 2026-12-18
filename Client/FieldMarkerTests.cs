using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;
public sealed partial class MainWindow
{
    async Task CheckMapEvents(Action<string> capture){
        static void Check(bool ok,string test){
            if(!ok)throw new InvalidOperationException("Field markers / "+test);
        }
        var view=map!;var origin=view.Position;
        var old=view.Entrances;
        JsonNode Door(string id,double n,double e){
            var p=origin.Offset(n,e);
            return JsonSerializer.SerializeToNode(new{dungeonSiteId=id,entranceLatitude=p.Latitude,entranceLongitude=p.Longitude})!;
        }
        object Event(bool bone,int phase,double n,double e,bool grace=false){
            var p=origin.Offset(n,e);
            return new{id=bone?"bone":"slime",displayName=bone?"Bone Rising":"Slime Bloom",
                eventDefinitionId=bone?"world_event.minor.bone_rising.v1":"world_event.minor.slime_bloom.v1",
                anchorLatitude=p.Latitude,anchorLongitude=p.Longitude,anchorName="Alder Grove",fogRadiusMeters=45,
                status=grace?"resolution_grace":"active",serverTimeUtc="2026-01-01T12:00:00Z",phaseEndsAt="2026-01-01T12:08:45Z",
                currentPhase=phase,completedGroups=phase==3?0:1,requiredGroups=phase==3?1:3,
                props=new[]{new{groupNumber=1,state="spent"},new{groupNumber=2,state="active"}},
                creatures=new[]{new{groupNumber=3,status="engaged"},new{groupNumber=2,status="active"}}};
        }
        object[] events=[Event(true,2,0,1200),Event(false,1,1300,0)];
        int calls=0;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=request=>{
            if(request.RequestUri!.AbsolutePath=="/api/auth/login")return Task.FromResult(SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"events"}"""));
            Check(request.RequestUri.AbsolutePath=="/api/game/world-events/nearby"&&request.Method==HttpMethod.Get,"read only");
            calls++;
            return Task.FromResult(SelfTest.Json(JsonSerializer.Serialize(new{events})));
        }},"offline-field-events");
        await client.LoginAsync("fixture@example.invalid","fixture");
        var session=fieldEvents=new(this,client,view,MyCharacterId,worldLifetime!.Token);
        view.SelectEvent=session.Select;
        try{
            view.Entrances=[Door("west",0,-1200),Door("south",-1300,0),Door("east",0,1210)];
            await session.Poll();capture("edges");
            var markers=view.Markers();
            Check(markers.Count==5&&markers.All(m=>m.Anchor!=m.Center&&m.Label.Left>=0&&m.Label.Right<=view.ActualWidth&&
                m.Label.Top>=0&&m.Label.Bottom<view.ActualHeight),"clamp all edges");
            Check(!markers.Any(m=>markers.Any(b=>m!=b&&m.Hit.IntersectsWith(b.Hit))),"separate same-edge hits");
            void Tap(string id,bool cancel=false){
                var m=view.Markers().Single(x=>x.Row.Str("id")==id);
                var p=new Point(m.Label.X+m.Label.Width/2,m.Label.Y+m.Label.Height/2);
                Check(view.PressAt(p),"marker capture");view.ReleaseAt(cancel?new Point(-100,-100):p);
                Check((tradePrompt==null)==cancel,"mouse release identity");
            }
            Tap("bone",true);Tap("bone");capture("graves");
            var bone=view.FieldEvents.Single(e=>e.Str("id")=="bone");
            Check(EventMarkers.TimeLeft(bone,3000)=="08:42"&&EventMarkers.State(bone).First().EndsWith("Broken"),"server time and graves");
            events=[Event(true,1,0,1200)];await session.Poll();capture("restless");
            Check(EventMarkers.State(view.FieldEvents.Single()).Single().EndsWith("1 standing"),"undead groups");
            events=[Event(true,3,0,1200,true)];await session.Poll();capture("grace");
            Check(EventMarkers.TimeLeft(view.FieldEvents.Single(),200)=="DEADLINE REACHED","grace");
            events=[Event(false,1,0,0)];await session.Poll();capture("docked");
            Check(tradePrompt==null&&view.Markers().Single(m=>!m.Dungeon).Docked,"expired status closes and in-area docks");
            var dock=view.Markers().Single(m=>m.Docked);
            var bar=DesktopHudFrame(catalog,"hud_bar",view.ActualWidth,view.ActualHeight)!.Value;
            Check(Math.Abs(dock.Center.X-view.ActualWidth/2)<.01&&Math.Abs(dock.Label.Bottom-bar.Top+8)<.01,"Android centered action bar dock");
            Tap("slime");capture("slime");
            events=[Event(false,2,0,0)];await session.Poll();capture("packs");
            Check(EventMarkers.State(view.FieldEvents.Single()).Count()==3,"phase update");
            events=[Event(false,3,0,0)];await session.Poll();capture("bloomheart");
            Check(EventMarkers.State(view.FieldEvents.Single()).Single().StartsWith("Bloomheart"),"slime boss");
            var close=MercButtons(tradePrompt!).Single(b=>Equals(b.Tag,"ui.positive"));
            close.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Check(tradePrompt==null,"close");
            events=[];await session.Poll();Check(calls==7&&view.FieldEvents.Length==0,"remove ended events");
        }finally{
            session.ClearPhase();CloseTradePrompt();view.Entrances=old;view.FieldEvents=[];view.SelectEvent=null;fieldEvents=null;view.InvalidateVisual();
        }
    }
}
