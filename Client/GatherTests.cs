using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

internal sealed partial class GatherCanvas
{
    internal void TestStroke(bool strike,bool reverse=false){
        var a=strike?new Point(.5,.64):new Point(reverse?.88:.12,.67);
        var b=strike?new Point(.5,.24):new Point(.5,.67);
        var c=strike?new Point(.5,.74):new Point(reverse?.12:.88,.67);
        input.Begin(a,0);input.Move(b,180);
        cursor=new(c.X*ActualWidth,c.Y*ActualHeight);
        if(input.End(c,380))Accepted();
    }
    internal void TestElapsed(int ms)=>Advance(hit+ms);
}

public sealed partial class MainWindow
{
    internal static void CheckStrokes(UiCatalog catalog,Action<bool,string> check){
        var sweep=new GatherStroke(false);
        sweep.Begin(new(.9,.5),0);check(!sweep.End(new(.1,.5),300),"Sickle rejects wrong direction");
        sweep.Begin(new(.1,.5),0);check(!sweep.End(new(.18,.5),300),"Sickle rejects a tap");
        sweep.Begin(new(.1,.5),0);sweep.Cancel();check(!sweep.End(new(.95,.5),400),"Lost capture cancels");
        var mine=new GatherStroke(true);
        mine.Begin(new(.5,.25),0);check(!mine.End(new(.5,.75),200),"Straight down cannot mine");
        mine.Begin(new(.5,.25),0);mine.Move(new(.5,.21),40);check(!mine.End(new(.5,.75),200),"Short lift rejected");
        for(int j=0;j<3;j++){
            mine.Begin(new(.5,.72),100);
            for(int i=1;i<104;i++)mine.Move(new(.5,i==37?.1:.6),100+20*i);
            check(mine.End(new(.5,.85),2300),"Mining accepts a full lift and strike "+j);
        }
        var rows=mine.Evidence.Rows("strokes").ToArray();
        check(rows.Length==3&&rows.All(s=>s.Rows("points").Count()==48&&s.Rows("points").Any(p=>p.Num("y")==.1)
            &&s.Rows("points").First().Int("timeMilliseconds")==0&&s.Rows("points").Last().Int("timeMilliseconds")==2200),"Long strikes retain the apex and endpoints");
        check(GatherRequest.Definitive("interaction_expired")&&!GatherRequest.Definitive("http_503"),"Gather recovery distinguishes transport and expiry");
        foreach(var name in new[]{"herbalism_harvest_stage_","mining_ore_stage_"})
            check(Enumerable.Range(0,4).All(i=>catalog.Art(name+i)!=null),name+" four Android stages");
        foreach(var name in new[]{"herbalism_sickle","herbalism_leaf_particle","mining_pickaxe_first_person","fantasy_rocks_tall_01","hud_gui_resource_leaf","resource_node_ore","resource_node_herb"})
            check(catalog.Art(name)!=null,name+" Android art");
        check(DungeonMap.AutomaticNode("harvest_1234ABCDEF567890",0)=="resource_node_ore"&&
            DungeonMap.AutomaticNode("harvest_1234ABCDEF567890",1)=="resource_node_herb"&&
            DungeonMap.AutomaticNode("harvest_custom",0)==null&&DungeonMap.AutomaticNode("harvest_1234ABCDEF567890",2)==null,
            "automatic harvest frames and authored overrides");
        foreach(var key in new[]{"gather_reward","gather_herb_swipe","gather_pickaxe_strike"})
            check(MediaArchive.Has("audio/"+key),key+" sound");
        foreach(var item in new[]{"wild_herb","wild_fiber","brightroot","moonleaf","starbloom","copper_ore","gemstone","iron_ore","coal","manganite_ore","chromite_ore","graveiron_ore"})
            check(catalog.Art(Gathering.Icon(item))!=null,"Gather reward icon "+item);
    }
    async Task CheckGatherScreens(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException("Gathering / "+reason);}
        Require(preview,"offline fixture only");
        var original=api;var old=gathering;var view=map!;var player=view.Position;
        var dir=Directory.CreateTempSubdirectory("irlmmo-gather-").FullName;
        var owner=MyCharacterId;
        bool learned=false,expire=false;
        string who=owner,action="",saved="";
        int starts=0,posts=0;
        object Site(string id,double east,double range,bool ore){
            var pos=player.Offset(28,east);
            return new{resourceSpawnId=id,resourceDefinitionId=ore?"copper_ore_vein":"wild_herb_patch",name=ore?"Copper Ore Vein":"Wild Herb Patch",
                latitude=pos.Latitude,longitude=pos.Longitude,interactionRadiusMeters=range,rewardQuantity=1,isInRange=false,isAvailable=true,
                rewardItemDefinitionId=ore?"copper_ore":"wild_herb",rewardItemName=ore?"Copper Ore":"Wild Herb"};
        }
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async req=>{
            string path=req.RequestUri!.AbsolutePath;
            HttpResponseMessage Reply(object value)=>SelfTest.Json(JsonSerializer.Serialize(value));
            if(path=="/api/auth/login")return Reply(new{accessToken="fake",refreshToken="fake",accessTokenExpiresAt="2099-01-01T00:00:00Z",userId="fixture"});
            if(path=="/api/game/professions")return Reply(new{characterId=who,professions=new[]{
                new{professionId="herbalism",isUnlocked=learned},new{professionId="mining",isUnlocked=true}}});
            if(path=="/api/game/world/cells/cell/resources")return Reply(new{worldCellKey="cell",presenceStatus="current",serverTimeUtc=DateTimeOffset.UtcNow,
                resources=new[]{Site("herb",-51,65,false),Site("ore",51,65,true),Site("far",-180,5,true),Site("outside",550,5,false)}});
            var body=JsonNode.Parse(await req.Content!.ReadAsStringAsync())!;
            bool ore=path.Contains("/ore/");
            if(path.EndsWith("/interaction")){
                starts++;action=body.Str("clientActionId");
                Require(Guid.TryParse(action,out _)&&body.Str("inputMode")=="standard","begin body");
                if(expire){
                    var rejection=Reply(new{resultCode="resource_cooldown_active",message="Rejected"});
                    rejection.StatusCode=HttpStatusCode.Conflict;return rejection;
                }
                return Reply(new{success=true,interactionSessionId="session-"+action,interactionType=ore?"mining_pickaxe_strike_v1":"herbalism_sickle_sweep_v1"});
            }
            Require(path=="/api/game/world/resources/"+(ore?"ore":"herb")+"/gather","unexpected path "+path);
            posts++;
            Require(body.Str("clientActionId")==action&&body.Str("interactionSessionId")=="session-"+action,"same action and session");
            var directions=body.At("interactionEvidence").Rows("strokes").Select(s=>s.Str("direction"));
            Require(directions.SequenceEqual(ore?Enumerable.Repeat("raise_then_strike",3):new[]{"left_to_right","right_to_left","left_to_right"}),"stroke payload");
            if(ore&&saved==""){saved=body.ToJsonString();throw new HttpRequestException("dropped reply");}
            if(ore)Require(saved==body.ToJsonString(),"replayed evidence changed");
            return Reply(new{success=true,isReplay=ore,reward=new{availableAt=DateTimeOffset.UtcNow.AddMinutes(2),
                interactionScore=new{score=87,band="excellent"},yieldItems=new[]{
                    new{itemDefinitionId=ore?"copper_ore":"wild_herb",quantityAwarded=4,inventoryQuantity=12},
                    new{itemDefinitionId=ore?"gemstone":"wild_fiber",quantityAwarded=1,inventoryQuantity=3}},
                professionProgression=new{professionName=ore?"Mining":"Herbalism",previousLevel=9,newLevel=ore?9:10,experienceAwarded=60,bonusExperienceAwarded=30}}});
        }});
        void Capture(string name){
            gathering?.ShowDetails();radar?.InvalidateVisual();
            render("smoke-gather-"+name+".png",1440,900);
        }
        void Click(string text){
            var b=descendants(tradePrompt!).OfType<Button>().Single(b=>Equals(b.Content,text));
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
        }
        bool Text(string contains)=>tradePrompt!=null&&descendants(tradePrompt).OfType<TextBlock>().Any(t=>t.Text.Contains(contains));
        try{
            await client.LoginAsync("","",default);
            api=client;var work=gathering=new Gathering(this,view,dir);
            await work.ReadCell("cell");
            Require(view.Sites.Length==4,"resource discovery");
            who="other";await work.ReadSkills();Require(!view.Contacts().Any(),"wrong character unlocks");
            who=owner;await work.ReadSkills();Require(view.Contacts().Count()==2,"locked herbalism still visible on map");
            learned=true;await work.ReadSkills();Require(view.Contacts().Count()==3,"learned and within detection");
            var herb=view.Site("herb")!;var ore=view.Site("ore")!;
            Require(!view.SiteActions(view.Site("far")!)[1].Enabled,"distance gate");
            Require(!view.SiteActions(herb with{Available=false})[1].Enabled,"depleted without timestamp");
            Require(view.SiteActions(herb with{Available=false,Until=DateTimeOffset.UtcNow.AddSeconds(-1)})[1].Enabled,"expired cooldown");
            view.Spectral=true;Require(!view.Contacts().Any()&&view.Site("ore")==null,"ghost isolation");view.Spectral=false;
            var anchor=view.ActorScreenPoint(WorldMap.GatherMarker(herb));
            Require(view.PressAt(anchor)&&view.SelectedSite==herb,"direct gather press");
            Require(view.FinishLeftPress(anchor+new Vector(120,0))&&work.Surface==null,"drag off node cancels");
            Require(view.PressAt(anchor),"press before capture loss");
            view.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0)
                {RoutedEvent=System.Windows.Input.Mouse.LostMouseCaptureEvent});
            Require(!view.FinishLeftPress(anchor)&&starts==0,"capture loss cancels node and stale release");
            Capture("herb");
            Require(view.PressAt(anchor),"second direct gather press");
            Require(view.FinishLeftPress(anchor)&&!view.FinishLeftPress(anchor)&&starts==1,"only one release starts a gather");
            Require(work.Surface!=null&&view.DetailsSite=="","direct tap opens herbalism without a radial");
            Click("×");Require(posts==0&&tradePrompt==null,"cancel without submitting");
            await work.Begin(herb);var stage=work.Surface!;
            Capture("sweep");
            stage.TestStroke(false);stage.TestStroke(false,true);stage.TestStroke(false);
            stage.TestElapsed(849);Require(posts==0,"finish delay");stage.TestElapsed(850);
            Require(Text("Wild Fiber")&&Text("60 Herbalism XP (+30 bonus XP)")&&posts==1,"confirmed yields and XP");
            Capture("harvest");Click("Done");
            await Task.Delay(1020);Capture("level");levelUp!.Stop();
            Require(!view.SiteActions(view.Site("herb")!)[1].Enabled,"receipt cooldown");
            Require(!view.Contacts().Any(c=>c.Site.Id=="herb"),"cooling resource absent from radar");
            view.SelectActor(WorldMap.GatherMarker(view.Site("herb")!));work.Action("herb","details");Capture("cooldown");
            var orePoint=view.ActorScreenPoint(WorldMap.GatherMarker(ore));
            Require(view.PressAt(orePoint)&&view.FinishLeftPress(orePoint)&&work.Surface!=null,"direct click opens mining");
            stage=work.Surface!;Capture("strike");
            for(int i=0;i<3;i++)stage.TestStroke(true);
            stage.TestElapsed(850);Require(posts==2&&view.PendingSites.ContainsKey("ore")&&view.SiteActions(ore)[1].Id=="recover","ambiguous receipt");
            Capture("recover");
            Require(new GatherJournal(client.BaseUri,client.UserId,"other",dir).Read().Length==0,"isolated journal");
            DungeonGatherRecovery Run(string id="one",string hash="art",bool staff=false)=>
                new(client.BaseUri,client.UserId,owner,id,hash,staff,folder:dir);
            var recovery=Run();
            var finish=JsonNode.Parse("""{"action":"finishHarvest","runId":"one","layoutSha256":"art","targetId":"herb","interactionSessionId":"s","harvestIndex":0,"interactionEvidence":{"strokes":[{},{},{}]}}""")!.AsObject();
            finish["clientActionId"]=Guid.NewGuid().ToString();
            Require(!recovery.Save(new JsonObject())&&recovery.Save(finish)&&!recovery.Save(finish),"only one completed harvest is durable");
            Require(!Run("two").Pending&&!Run(hash:"new").Pending&&!Run(staff:true).Pending,"scope to run, package and entry path");
            var restart=Run();
            Require(JsonNode.DeepEquals(restart.Take(0),finish)&&restart.Take(1)==null,"restart resumes original strokes once");
            restart.Defer(1000);
            Require(restart.Take(3999)==null&&JsonNode.DeepEquals(restart.Take(4000),finish),"delayed retry preserves id and index");
            restart.Complete(new JsonObject{["clientActionId"]="other"});
            Require(Run().Pending,"late unrelated receipt cannot clear another request");
            restart.Complete(finish);
            Require(!Run().Pending&&DungeonGatherRecovery.Rejected(new ApiException(HttpStatusCode.Conflict,"test_dungeon_unavailable","ended"))&&
                !DungeonGatherRecovery.Rejected(new HttpRequestException("lost")),"cleared confirmed harvest and distinguished network loss");
            var journal=new GatherJournal(client.BaseUri,client.UserId,owner,dir);
            var other=new GatherRequest("another",Guid.NewGuid().ToString(),"fixture",new JsonObject());
            journal.Save(other);Require(journal.Read().Length==2,"independent pending nodes");
            journal.Remove(other);Require(journal.Read().Single().Spawn=="ore","removal preserves earlier receipt");
            Require(view.SiteActions(herb)[1].Enabled,"another node can be used while recovery waits");
            view.ClearSelection();work.ShowDetails();
            work=gathering=new Gathering(this,view,dir);
            Require(view.PressAt(orePoint)&&view.FinishLeftPress(orePoint),"click pending ore to recover");
            Require(posts==3&&starts==3&&view.PendingSites.Count==0&&Text("Recovered safely")&&Text("Gemstone"),"recover once without restarting");
            Capture("ore");Click("Done");
            Require(new GatherJournal(client.BaseUri,client.UserId,owner,dir).Read().Length==0,"journal cleared");
            await work.ReadCell("cell");expire=true;
            view.SelectActor(WorldMap.GatherMarker(herb));await work.Begin(herb);
            Require(tradePrompt==null&&view.DetailsSite=="herb"&&posts==3,"rejected begin never submits");
        }finally{
            CloseTradePrompt();levelUp?.Stop();view.ClearSelection();gathering?.ShowDetails();
            view.Sites=[];view.Learned.Clear();view.PendingSites.Clear();view.GatherClock=TimeSpan.Zero;
            gathering=old;api=original;
            if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }
    }
}
