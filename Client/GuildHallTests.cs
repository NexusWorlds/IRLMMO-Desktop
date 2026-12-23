using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    static void CheckHallContracts(Action<bool,string> check){
        var stale=JsonNode.Parse("""{"characterId":"abc","connectionState":"offline"}""")!;
        check(RosterPresence(stale,"ABC")=="Online"&&RosterPresence(stale,"def")=="Offline","Self presence in a private room does not change another character");
        stale["connectionState"]="hidden";
        check(RosterPresence(stale,"abc")=="Live status hidden","Guild privacy status preserved");
        var rooms=HallSnapshot().Rows("zones").Select(z=>new IndoorScene(z)).ToDictionary(z=>z.Zone);
        foreach(var room in rooms.Values){
            foreach(var (width,height) in new[]{(960,600),(1440,900),(1920,1080),(3440,1440)}){
                var camera=room.CameraAt(room.Spawn,width,height);
                var a=camera.Screen(room.Art.BottomLeft);
                var b=camera.Screen(room.Art.TopRight);
                static bool Fits(double lo,double hi,double size)=>hi-lo<=size
                    ?Math.Abs(lo+hi-size)<.001:lo<=.001&&hi>=size-.001;
                var delta=camera.Screen(new Point(300,300))-camera.Screen(new Point());
                check((delta-new Vector(100,-100)).Length<.001&&Fits(a.X,b.X,width)&&Fits(a.Y,b.Y,height),
                    $"{room.Zone} preserves Android scale and camera bounds at {width}x{height}");
            }
        }
        check(IndoorView.DoorLabelTop(new(1076,624),new(1036,624))+22<=624-68&&
            IndoorView.DoorLabelTop(new(720,730),new(720,664))==679,
            "Treasury stair caption clears the player plate and unobstructed labels stay by the door");
        // HomeArtCatalog shell bounds and local camera defaults. Tests exercise
        // the projection only, without opening a live player housing session.
        foreach(var (plan,zone,w,h,pixels,expectedWidth) in new[]{
            ("home.starter_cottage.v1","interior",1400,1000,1.05,490d),
            ("home.starter_cottage.v1","front_yard",1448,1086,1d,482.66667),
            ("home.expanded_cottage.v1","interior",2896,2172,1d,965.33333),
            ("home.expanded_cottage.v1","front_yard",2896,2172,1d,965.33333)}){
            var bounds=new Rect(-w/2,-h/2,w,h);
            var scale=IndoorScene.LogicalScale(plan,pixels);
            var camera=IndoorScene.ProjectRoom(bounds,scale,new(-220,-160),1920,1080);
            check(camera.Center==new Point()&&Math.Abs(camera.Screen(bounds.TopRight).X-
                camera.Screen(bounds.TopLeft).X-expectedWidth)<.001,$"{plan} {zone} keeps its Android proportions");
        }
        check(rooms.Count==7&&rooms.Values.Select(r=>r.Asset).Distinct().Count()==7&&rooms.Values.All(r=>
            r.Doors.All(d=>d.Exit?r.Zone=="front_yard":rooms[d.Target].Doors.Any(back=>back.Target==r.Zone))),"Android guild rooms and reciprocal door links");
        var guild=JsonNode.Parse("""{"guild":{"guildId":"g","status":"active","members":[{"characterId":"me","role":"member"}],"progression":{"level":12,"features":[{"key":"guild.feature.housing.v1","isUnlocked":true,"unlockLevel":12}]}}}""")!;
        check(CanEnterHall(guild,"me")&&!CanEnterHall(guild,"stranger"),"Hall access requires active membership");
        guild["guild"]!["progression"]!["level"]=11;
        check(!CanEnterHall(guild,"me"),"Hall level gate");
        var local=new IndoorMovement(PreviewHall());var start=local.Location;
        var yard=rooms[local.Zone];local.Move(yard,new(0,1),200);
        check((local.Location-start).Length==60,"Courtyard movement uses 300 cm/s");
        var request=JsonSerializer.SerializeToNode(local.Transition(yard.Doors.Single(d=>!d.Exit)));
        check(request.Str("expectedZoneKey")=="front_yard"&&request.Long("expectedZoneRevision")==2&&request.Long("expectedStateVersion")==9,"Door request carries the last confirmed revisions");
        var change=PreviewHall();change["zoneKey"]="interior";change["floorId"]="interior";
        change["stateVersion"]=10;change["zoneRevision"]=3;
        check(local.ChangeZone(change,rooms)&&!local.ChangeZone(change,rooms)&&!local.Accept(PreviewHall())&&local.Speed==450,"Hall rejects duplicate transitions and old movement");
        check(local.DisplayLocation==local.Server&&!local.Animating,"Floor transition resets the courtyard stride");
        var opened=DateTimeOffset.UnixEpoch;
        var chatter=new MerrickChatter("demo",opened);
        check(new[]{6,4,3,7,11,1,11,13}.Select((j,i)=>chatter.Due(i)==opened.AddSeconds(12+48*i+j)).All(x=>x),"Tavern timing matches Kotlin seeded jitter");
        var roster=JsonNode.Parse("""{"instanceId":"demo","occupants":[{"characterId":"preview","displayName":"Penny","connectionState":"connected","floorId":"interior","zoneKey":"interior"}]}""")!;
        var person=new IndoorMovement(PreviewInstance());
        var exchanges=IndoorView.Posts.ToDictionary(p=>p.Role,p=>new[]{"First|Reply"});
        MerrickChatter.Remark? Hear(int i,int delta=0)=>chatter.Poll(chatter.Due(i).AddSeconds(delta),person,roster,true,exchanges);
        check(Hear(0,-1)==null&&Hear(0)?.Text==MerrickChatter.Lines["house"][24]&&Hear(0)==null,"Deterministic opening remark played once");
        person.Server=new(-1230,1740);
        var board=Hear(1)?.Text;
        check(MerrickChatter.Lines["atBoard"].Any(s=>s.Replace("{name}","Penny")==board),"Board aside addresses a connected patron");
        var line=Hear(2);
        check(line is {Text:"First",Reply:"Reply"}&&IndoorView.Posts.Any(p=>p.Role==line.Speaker),"Mercenary slot uses roster line and bartender response");
        chatter.PlayerSpoke(chatter.Due(3).AddSeconds(-20));
        chatter.PlayerSpoke(chatter.Due(3).AddSeconds(-13));
        check(Hear(3)==null&&Hear(4,6)==null&&Hear(5)!=null,"Local conversation suppresses remarks and stale lines are skipped");
        var gear=JsonNode.Parse("""{"bindingRule":"bind_on_equip","bindingStatus":"bound","stackLimit":1,"equipmentSlotType":"head"}""")!;
        check(DepositRestriction(gear)==null&&DepositRestriction(JsonNode.Parse("""{"bindingStatus":"soul_bound"}""")!)!=null&&
            DepositRestriction(JsonNode.Parse("""{"category":"Quest Items"}""")!)!=null&&DepositRestriction(JsonNode.Parse("""{"isMoveLocked":true}""")!)!=null,"Bank applies Android storage eligibility and bind-on-equip exception");
        var rules=JsonNode.Parse("""{"view":"officer","deposit":"member","withdraw":"owner","revision":2}""")!;
        check(!ValidRanks(rules),"Guild deposit requires at least view rank");
        var balance=JsonNode.Parse("""{"revision":1,"gold":500,"personalGold":20,"canWithdraw":false}""");
        check(ValidGold(balance,"donate",20)&&!ValidGold(balance,"donate",21)&&!ValidGold(balance,"withdraw",1),"Bank enforces balance and withdrawal permissions");
    }
    async Task CheckHallScreen(Action<string,int,int> render){
        await TravelRoom(true,hall:true);
        var view=indoor??throw new InvalidOperationException("Missing Guild Hall.");
        await view.PrimeAsync();
        void Capture(){
            if(!view.Ready||catalog.Art(view.Scene!.Asset)==null||root.Children.Contains(map!))throw new InvalidOperationException("Guild Hall art or isolation failed.");
            view.InvalidateVisual();render("smoke-hall-"+view.Local.Zone+".png",1440,900);
            if(view.DrawnPets!=1)throw new InvalidOperationException("Guild companion missing in "+view.Local.Zone);
            if(view.ActualWidth!=root.ActualWidth||view.ActualHeight!=root.ActualHeight)throw new InvalidOperationException("Guild Hall viewport is clipped.");
        }
        Capture();
        var arrival=view.Local.Location;
        view.Local.Location=view.Local.Server=new(500,-350);
        if(view.CanDecorate||RoomMenu(view).Any(x=>x.Item1=="Edit Mode")||!RoomMenu(view).Any(x=>x.Item1=="View Furnishings"))
            throw new InvalidOperationException("Member or temporary courtyard exposed editing.");
        view.HallManager=true;
        if(view.Owner||!view.CanDecorate||!RoomMenu(view).Any(x=>x.Item1=="Edit Mode")||RoomMenu(view).Any(x=>x.Item1=="Housing Management"))
            throw new InvalidOperationException("Hall permission did not enable only decoration.");
        ActivateHudButton("location");
        render("smoke-hall-manager.png",1440,900);
        CloseHudMenu(false);
        RoomMenu(view).Single(x=>x.Item1=="Edit Mode").Item3();
        if(!view.Editing||RoomMenu(view).Any(x=>x.Item1=="Courtyard star"))throw new InvalidOperationException("Edit action did not take the preview lease.");
        render("smoke-hall-edit.png",1440,900);
        RoomMenu(view).Single(x=>x.Item1=="Finish Editing").Item3();
        if(view.Editing||!RoomMenu(view).Any(x=>x.Item1=="Courtyard star"))throw new InvalidOperationException("Finish editing did not restore courtyard actions.");
        view.HallManager=false;
        foreach(var (stage,label) in new[]{(0,"Fresh courtyard"),(1,"Snow mound"),(2,"Sapling preview"),(3,"Reinforced body"),(4,"Scarf and face"),(6,"Heart glowing"),(7,"Guardian awakened")}){
            view.ProjectState=new JsonObject{["active"]=true,["stage"]=stage,["caption"]=stage==0?"Snow mound":label,["trophies"]=stage==0?new JsonArray():new JsonArray(new JsonObject{["spot"]=1})};
            if(stage==2)view.ProjectState["art"]="item.home.furniture.frostlight_sapling";
            view.InvalidateVisual();render($"smoke-hall-snow-{stage}.png",1440,900);
            if(view.StarBox.IsEmpty||!view.StarBox.IntersectsWith(new Rect(0,0,1440,900))||FurnitureArt.Image("item.home.furniture.frostlight_snowman")==null)
                throw new InvalidOperationException("Courtyard construction or trophy art missing at stage "+stage);
        }
        view.ProjectState=null;
        view.Local.Location=view.Local.Server=arrival;
        await CheckRoomFormation(view,"hall-party-four",render);
        foreach(string target in new[]{"interior","commons","gallery","sun","gallery","moon","gallery","commons","interior","treasury","interior","front_yard"}){
            var door=view.Scene!.Doors.Single(d=>d.Target==target);
            if(!view.Scene!.Allowed(door.Anchor))throw new InvalidOperationException("Unreachable door "+door.Key);
            view.Local.Location=view.Local.Server=door.Anchor;
            await UseRoomDoor(view,door);
            if(view.Local.Zone!=target||!view.Scene!.Allowed(view.Local.Location))throw new InvalidOperationException("Door failed to reach "+target);
            if(target=="treasury"){
                var service=view.Services.Rows("services").Single();
                view.Local.Location=view.Local.Server=IndoorMovement.Position(service)-new Vector(140,0);
                Capture();
                view.RoomClick(new Point(5,5));
                view.RoomClick(new Point(860,450));
                if(bank!=null)throw new InvalidOperationException("Stale enlarged vault target.");
                // At 1440x900 the camera is clamped to (620,870) cm.
                view.RoomClick(new Point(720+830d/3,450-100d/3));
                var b=bank??throw new InvalidOperationException("Missing Guild Bank.");
                RenderItemDetail(b.Storage!,b.Storage.Rows("items").Single(),b);render("smoke-bank-inspect.png",1440,900);
                BankQuantity(b,b.Storage.Rows("items").Single(),false,3);render("smoke-bank-quantity.png",1440,900);
                var transfer=BankItemRequest(view.Local.Id,b.Storage.Rows("items").Single(),false,2,3,b.Storage!,b.Bag!);
                var body=JsonSerializer.SerializeToNode(transfer.Body);
                if(body.Int("expectedStorageContentRevision")!=3||body.Int("expectedInventoryContentRevision")!=12||body.Int("expectedSourceRowVersion")!=10||
                    body.Int("preferredDestinationSlot")!=3||!transfer.Path.EndsWith("/withdraw"))throw new InvalidOperationException("Bank transfer version mismatch.");
                foreach(string tab in new[]{"items","gold","donors","log","access"}){
                    await LoadBank(b,tab);render("smoke-bank-"+tab+".png",1440,900);
                }
                ClosePanel("Guild");
            }else Capture();
        }
        await TravelRoom(false);
        if(indoor!=null||!root.Children.Contains(map!))throw new InvalidOperationException("Guild Hall exit failed.");
    }
}
