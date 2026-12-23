using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckArena(Action<string,int,int> render){
        if(!preview)throw new InvalidOperationException();
        arena=new(this);arena.Open();
        try{await arena.Check(render);}finally{arena?.Close();}
    }
    sealed partial class SnowArena
    {
        internal async Task Check(Action<string,int,int> render){
            void Capture(string key)=>render("smoke-"+key+".png",1280,760);
            Capture("arenaLobby");
            if(ui!.Elements["arena_teams"] is not System.Windows.Controls.Button||!ui.Actions.ContainsKey("ui.practice"))throw new Exception("Missing queue action");
            if(ui.Elements["arena_duel"] is not System.Windows.Controls.Button || !ui.Actions.ContainsKey("ui.duel"))throw new Exception("Missing duel action");
            ArenaTitle="Snowcap Ridge";Allowed=["teams","solo"];Show("Lobby");Capture("arenaRestricted");
            if(ui.Actions.ContainsKey("ui.duel")||!labels.ContainsKey("line")||labels["title"]!=ArenaTitle||ui.Actions.ContainsKey("ui.guild")||!ui.Actions.ContainsKey("ui.teams")||ui.Elements.ContainsKey("arena_practice"))
                throw new Exception("Restricted arena modes");
            ArenaTitle="";Allowed=null;Show("Lobby");
            SetCaption("line","Queued · teams · 4 ready. Back cancels.");Capture("arenaWaiting");
            var rules=JsonNode.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"arena-rules.test.json")))!;
            var walls=string.Concat(rules!["rows"]!.AsArray().Select(r=>r!.GetValue<string>())).Select((c,i)=>(c,i))
                .Where(w=>w.c=='W').Select(w=>new[]{w.i,w.i==333?2:4}).ToArray();
            var actors=new[]{"Snowcap","Bramble","Holly","Frost"}.Select(name=>new{name,appearance=SpineAvatar.PreviewAppearance.ToJsonString()});
            Begin(JsonSerializer.SerializeToNode(new{me=0,mode="teams",actors,rules})!);
            if(terrain?.Objects.Count(o=>o.Str("arenaRole")=="clock")!=4 || walls.Length!=26)
                throw new Exception("Missing authored arena props");
            foreach(var guest in views.Values)await guest.Refresh(false);
            object Actor(double x,double y,int team)=>new{x,y,team,ammo=3,hits=1,score=8,throws=20,frozen=2,thaws=1,best=6.5};
            var data=JsonSerializer.SerializeToNode(new{players=new[]{Actor(9.5,8.5,0),Actor(6.5,7.5,0),Actor(13.5,9.5,1),Actor(28,10,1)},
                remaining=136000,time=12500,scores=new[]{12,9},piles=new[]{new{x=8.5,y=8.5,id=5},new{x=12.5,y=7.5,id=9}},
                walls,shots=new[]{new{x=10,y=8,dx=1,dy=0,born=12400}},fx=Array.Empty<object>()})!;
            data["players"]![0]!["take"]=400;
            Update(data);Capture("arenaSigns");
            // As in TrainingTests, the offline tree has no PresentationSource. Test the rendered target directly.
            DependencyObject? hit=null;
            VisualTreeHelper.HitTest(layer,
                o=>o is UIElement e&&(!e.IsHitTestVisible||e.Visibility!=Visibility.Visible)?
                    HitTestFilterBehavior.ContinueSkipSelfAndChildren:HitTestFilterBehavior.Continue,
                r=>{hit=r.VisualHit;return HitTestResultBehavior.Stop;},
                new PointHitTestParameters(new Point(68,layer.ActualHeight-68)));
            if(ui!.Elements.ContainsKey("arena_stick") || hit!=this)
                throw new Exception("Former joystick location should hit the arena, got "+(hit?.GetType().Name??"no visual"));
            if(Tile!=48 || (Project(data["piles"]![0]!)-Center).Length!=48)
                throw new Exception("Arena tile and pickup projection must use phone scale");
            if(!labels["tip"].Contains("Collecting")||labels["clock"]!="2:16")throw new Exception("Pickup and timer");
            if(ui!.Elements["arena_clock"].Visibility!=Visibility.Hidden)throw new Exception("Visible board repeated in HUD");
            this.rules!["team1"]="Elks";
            foreach(var o in terrain.Objects.Where(o=>o.Str("arenaRole")=="blue"))o["arenaRole"]="blueScore";
            foreach(var o in terrain.Objects.Where(o=>o.Str("arenaRole")=="red"))o["arenaRole"]="redName";
            Update(data);Capture("arenaSplit");
            if(labels["blue"]!="Elks  12"||ui.Elements["arena_blue"].Visibility!=Visibility.Visible)
                throw new Exception("Partial signs must leave the HUD visible");
            this.rules.AsObject().Remove("team1");
            foreach(var o in terrain.Objects.Where(o=>o.Str("arenaRole")=="blueScore"))o["arenaRole"]="blue";
            foreach(var o in terrain.Objects.Where(o=>o.Str("arenaRole")=="redName"))o["arenaRole"]="red";
            data["players"]![0]!["x"]=16.0;data["players"]![0]!["y"]=12.0;
            data["piles"]=JsonNode.Parse("""[{"x":14.5,"y":12.5,"id":12},{"x":17.5,"y":12.5,"id":13}]""");
            data["players"]![0]!["x"]=15.85;
            Update(data);Capture("arenaFog");
            if(Math.Abs(Sight.Width/Tile-8.3)>.001 || Sight.Contains(Center+new Vector(4.2*Tile,0)) ||
                !Sight.Contains(Center-new Vector(4.1*Tile,0)) || ui.Elements["arena_clock"].Visibility!=Visibility.Visible)
                throw new Exception("Fogged side board must restore the clock on wide screens");
            // Verify the same sight line in a smaller window.
            Update(data);render("smoke-arenaPlay.png",720,540);
            if(Tile!=48 || ui!.Elements.ContainsKey("arena_stick"))
                throw new Exception("Arena scale or keyboard-only controls changed after resize");
            if(ui.Elements["arena_clock"].Visibility!=Visibility.Visible)throw new Exception("Off-screen clock not restored");
            data["players"]![0]!["take"]=0;data["players"]![0]!["ice"]=3200;data["players"]![0]!["rescue"]=730;
            Update(data);render("smoke-arenaFrozen.png",720,540);
            data["players"]![0]!["ice"]=0;data["players"]![0]!["shield"]=1700;
            Update(data);if(!labels["tip"].Contains("Protected"))throw new Exception("Immunity");
            data["done"]=true;data["winner"]=0;
            Update(data);Reward(JsonNode.Parse("""{"eligible":true,"credit":9}""")!);
            Capture("arenaResults");
            if(labels["reward"]!="+9 Frostlight Tokens")throw new Exception("Reward");
            ui!.Actions["ui.again"]();if(page!="Lobby")throw new Exception("Play again");
            Begin(JsonSerializer.SerializeToNode(new{me=0,mode="duel",actors=actors.Take(2),rules})!);
            foreach(var guest in views.Values)await guest.Refresh(false);
            data["players"]=JsonSerializer.SerializeToNode(new[]{Actor(9.5,8.5,0),Actor(12.5,8.2,1)});
            data["done"]=false;
            Update(data);Capture("arenaDuel");
            if(labels["blue"]!="Snowcap  12"||labels["red"]!="Bramble  9")throw new Exception("Duel scores");
            data["done"]=true;Update(data);
            if(labels["result"]!="Snowcap wins!")throw new Exception("Duel result");
            ui!.Actions["ui.back"]();
        }
    }
}
