using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // Synthetic local room for preview only. Live clients require the complete zone snapshot.
    static JsonNode PreviewInstance()=>JsonNode.Parse("""
        {"instanceId":"demo","homeId":"test","characterId":"preview","state":"open","activeFloorPlanDefinitionKey":"public.tavern.v1",
         "zoneKey":"interior","floorId":"interior","zoneRevision":2,"stateVersion":9,"movementSequence":3,"positionXCm":0,"positionYCm":0}
        """)!;
    static void PreviewBank(BankSession b){
        b.Rights=JsonNode.Parse("""{"canView":true,"canDeposit":true,"canWithdraw":true,"canManage":true,"rules":{"view":"member","deposit":"member","withdraw":"officer","revision":4}}""");
        b.Balance=JsonNode.Parse("""{"gold":1200,"personalGold":1240,"revision":3,"capacitySlots":16,"maxSlots":48,"nextCost":500,"isLeader":true,"canWithdraw":true,"topDonors":[{"displayName":"Morgan","amount":"350"}]}""");
        b.Storage=JsonNode.Parse("""{"instanceId":"preview-hall","capacitySlots":16,"occupiedSlots":1,"contentRevision":3,"layoutRevision":5,"items":[{"storageItemId":"stored","storageSlot":0,"displayName":"Copper Ore","iconKey":"icon_inventory_copper_ore","category":"Materials","rarity":"Common","stackLimit":99,"quantity":3,"rowVersion":10}]}""");
        b.Bag=ExampleBag();b.Bag["grid"]=JsonNode.Parse("""{"capacitySlots":16,"occupiedSlots":2,"contentRevision":12}""");
        int i=0;foreach(var item in b.Bag.Rows("entries")){
            item["iconKey"]=i==0?"icon_inventory_copper_ore":"icon_inventory_moonleaf";item["containerSlot"]=i++;item["stackLimit"]=99;
        }
    }
    static JsonNode PreviewHall(){
        var n=PreviewInstance();n["instanceId"]="preview-hall";n["activeFloorPlanDefinitionKey"]=IndoorScene.GuildPlan;
        n["zoneKey"]="front_yard";n["floorId"]="front_yard";n["positionYCm"]=-1480;return n;
    }
    static JsonNode HallSnapshot()=>JsonNode.Parse(ClientData.Text("guild-hall-v1.json"))!;
    static void LoadPreview(IndoorView view){
        if(view.Cottage){LoadPreviewCottage(view);return;}
        if(view.Hall){
            view.Furnishings=JsonNode.Parse("""
                {"furnishings":[{"furnishingId":"vault","displayName":"Guild Bank","fixtureKind":"shared_storage_chest","footprintWidthCm":140,"footprintDepthCm":120}],
                "placements":[{"furnishingId":"vault","zoneKey":"treasury","floorId":"treasury","placementState":"active","layerType":"furniture","isMaterialized":true,"positionXCm":1450,"positionYCm":970}]}
                """);
            view.Services=JsonNode.Parse("""
                {"services":[{"serviceType":"shared_storage","furnishingId":"vault","zoneKey":"treasury","floorId":"treasury","isMaterialized":true,"displayName":"Guild Bank","positionXCm":1450,"positionYCm":970,"interactionRadiusCm":430}]}
                """);
            view.LoadRooms(HallSnapshot());
        }else{
            view.Scene=PreviewRoom();view.Ready=true;
            foreach(var post in IndoorView.Posts)view.Exchanges[post.Role]=["First round's on me.|I'll believe it when I see the gold."];
            view.Chatter??=new MerrickChatter(view.Local.Id,DateTimeOffset.UtcNow.AddSeconds(-98));
        }
        var roster=JsonNode.Parse("""
            {"homeId":"test","occupants":[{"characterId":"preview","displayName":"Preview adventurer","connectionState":"connected","zoneKey":"interior","floorId":"interior"},
             {"characterId":"preview-visitor","displayName":"Fellow adventurer","connectionState":"connected","floorId":"interior","zoneKey":"interior","positionXCm":530,"positionYCm":380,"movementSequence":1,"effectiveAppearance":{"hairStyle":11,"topStyle":8,"helmetStyle":3}}]}
            """)!;
        roster["instanceId"]=view.Local.Id;roster["serverTimeUtc"]=DateTimeOffset.UtcNow.ToString("O");
        roster["occupants"]![0]!["zoneKey"]=view.Local.Zone;roster["occupants"]![0]!["floorId"]=view.Local.Zone;
        view.Occupants(roster);
    }
    private sealed partial class ChatSession
    {
        internal void CheckTavernRotation(IndoorView room){
            LoadPreview(room);
            var start=Environment.TickCount64;
            var origin=room.ServerTime!.Value;
            var testVoice=new MerrickChatter(room.Local.Id,origin);
            testVoice.Configure(JsonNode.Parse("""{"house":["The winter bell rings!"],"guests":["Hello"],"atBar":["Hello"],"atBoard":["Hello"],"withPet":["Hello"]}"""));
            if(testVoice.Poll(testVoice.Due(0),room.Local,room.Roster,true,room.Exchanges)?.Text!="The winter bell rings!")
                throw new InvalidOperationException("Published Merrick line was not used.");
            room.Chatter=new(room.Local.Id,origin);
            room.SyncTime=start;
            room.Exchanges.Clear();
            room.BindOffers(System.Text.Json.JsonSerializer.SerializeToNode(new{
                hireGold=500,renewGold=100,minutes=60,maxPeriods=3,
                roster=IndoorView.Posts.Select(p=>new{role=p.Role,name=p.Name,displayRole=p.Label,lines=new[]{p.Role+" speaks|Answer"}})
            })!);
            caps=new JsonObject{["localAvailable"]=true};
            shown.Add("local");
            HashSet<string> roles=[];
            int replies=0,house=0;
            for(int second=0;second<=570;second++){
                long now=start+second*1000;
                room.SyncClock(room.Roster!,now);
                var last=remarks.LastOrDefault();
                AdvanceTavern(room,now,true);
                if(remarks.LastOrDefault()==last)continue;
                var message=history[("local",remarks.Last())];
                if(room.Reply!=null){
                    if(room.ReplyAt!=now+6000)throw new InvalidOperationException("Incorrect bartender reply delay.");
                    roles.Add(message.Text.Split(' ')[0]);
                }else if(message.Text=="Answer"){
                    if(now!=room.ReplyAt)throw new InvalidOperationException("Delayed bartender reply.");
                    replies++;
                }else house++;
            }
            if(house!=8||replies!=4||!roles.SetEquals(IndoorView.Posts.Select(p=>p.Role))||remarks.Count!=12)
                throw new InvalidOperationException($"Tavern rotation failed ({house} remarks, {roles.Count} mercenaries, {replies} replies).");
        }
    }
    static IndoorScene PreviewRoom(){
        object Box(int minX,int minY,int maxX,int maxY)=>new{minX,minY,maxX,maxY};
        var walkable=Box(-2820,-2070,2820,2000);
        var fixtures=new List<object>();
        void Put(string kind,int x,int y,int w,int h,bool blocks=true)=>fixtures.Add(new{assetKey="tavern_"+kind+"_v1",bounds=Box(x,y,x+w,y+h),blocksMovement=blocks});
        Put("bar",-380,1260,1200,280);
        for(int i=0;i<5;i++)Put("stool",-322+i*225,1088,134,134);
        Put("hearth",1270,1610,680,330);
        Put("rug",-450,-1100,900,1500,false);
        Put("casks",-2160,1420,420,430);Put("planter",2020,1380,300,390);
        foreach(int x in new[]{-2090,1630})foreach(int y in new[]{-1200,-400,420}){
            Put("table",x,y,460,280);Put("stool",x+160,y-160,134,134);Put("stool",x+160,y+320,134,134);
        }
        var geometry=new{artBounds=Box(-3200,-2400,3200,2400),floor=new{floorId="interior",roomId="interior",walkableBounds=walkable,walkableRegions=new[]{walkable}},fixtures};
        return new IndoorScene(new JsonObject{["floorPlanDefinitionKey"]=IndoorScene.Plan,["zoneKey"]="interior",["definitionVersion"]=1,
            ["assetKey"]=IndoorScene.Shell,["artWidthPixels"]=1448,["artHeightPixels"]=1086,["cameraPixelsPerCm"]=.18,["transitions"]=new JsonArray(new JsonObject()),
            ["geometryJson"]=System.Text.Json.JsonSerializer.Serialize(geometry)});
    }
    internal static void CheckInstanceContracts(Action<bool,string> check){
        CheckHallContracts(check);CheckCottageContracts(check);
        var patrol=new NpcPatrol(JsonNode.Parse("""{"walkPath":[{"x":4,"y":2},{"x":5,"y":2}]}""")!);
        patrol.Sync(JsonNode.Parse("""{"elapsed":100}""")!,1000);
        check(patrol.Position(1400)==new Point(4.5,2)&&patrol.Moving(1400),"NPC walks between waypoints");
        patrol.Sync(JsonNode.Parse("""{"elapsed":500,"paused":true}""")!,1400);
        check(patrol.Position(8500)==new Point(4.5,2)&&!patrol.Moving(8500),"NPC holds while talking");
        patrol.Sync(JsonNode.Parse("""{"elapsed":500}""")!,8500);
        check(patrol.Position(10000)==new Point(4,2)&&patrol.Right,"NPC resumes from the stopped step and reverses");
        var timed=new NpcPatrol(JsonNode.Parse("""{"walkPath":[{"x":4,"y":2},{"x":5,"y":2}],"walkTimes":[500,2000]}""")!);
        timed.Sync(JsonNode.Parse("""{"elapsed":0}""")!,100);
        check(timed.Position(350)==new Point(4.5,2)&&timed.Position(600)==new Point(5,2),"Fast approach ends exactly at a waypoint");
        check(timed.Position(1600)==new Point(4.5,2),"Slow return uses the second edge");
        timed.Speak(0,"Evening!",1600);
        check(timed.Line=="Evening!"&&timed.Slot==0,"NPC bubble independent of the chat session");
        timed.Sync(JsonNode.Parse("""{"elapsed":1500,"paused":true}""")!,1600);
        check(timed.Position(9900)==new Point(4.5,2)&&timed.Line=="","Conversation pauses timed walk and quiets bubble");
        timed.Sync(JsonNode.Parse("""{"elapsed":1500}""")!,9900);
        check(timed.Position(10900)==new Point(4,2),"Timed walk loops after resume");
        var member=new NpcPatrol(JsonNode.Parse("""{"kind":0,"walkPath":[{"x":4,"y":3},{"x":5,"y":3}],"walkTimes":[500,2000]}""")!);
        member.Sync(JsonNode.Parse("""{"elapsed":1500}""")!,9900);
        check(member.Position(10200)-timed.Position(10200)==new Vector(0,1)&&!member.Right,"Patrol member keeps formation and turns with its leader");
        member.Sync(JsonNode.Parse("""{"elapsed":0,"pursuit":[{"x":4,"y":3},{"x":4,"y":4}],"travel":100}""")!,11000);
        check(member.Position(11150)==new Point(4,3.5)&&member.Position(11900)==new Point(4,4)&&!member.Moving(11900),"Chase path stops at its destination");
        member.Sync(JsonNode.Parse("""{"elapsed":0}""")!,12000);
        check(member.Position(12250)==new Point(4.5,3),"Chase clears on patrol resume");
        var escort=new NpcPatrol(JsonNode.Parse("""{"walkPath":[{"x":1,"y":3},{"x":2,"y":3}]}""")!);
        escort.Sync(JsonNode.Parse("""{"elapsed":800,"stopAt":1000}""")!,1000);
        check(escort.Position(1600)?.X==2&&!escort.Moving(1600),"no prediction through a conditional waypoint");
        escort.Sync(JsonNode.Parse("""{"elapsed":1000,"paused":true,"stopAt":1000}""")!,1700);
        check(escort.Position(2500)?.X==2&&!escort.Moving(2500),"hold exact conditional stop");
        escort.Sync(JsonNode.Parse("""{"elapsed":1000,"stopAt":3000}""")!,3000);
        check(escort.Position(3500)?.X==1.5&&escort.Moving(3500),"release at server phase");
        var standing=new NpcPatrol(JsonNode.Parse("""{"kind":0}""")!);
        standing.Sync(JsonNode.Parse("""{"elapsed":0,"stepMs":100,"pursuit":[{"x":7,"y":3},{"x":6,"y":3}]}""")!,1000);
        check(standing.Temporary&&standing.Position(1050)?.X==6.5&&standing.Moving(1050)&&!standing.Moving(3500),"stationary hostile uses the live approach track");
        var guard=new NpcPatrol(JsonNode.Parse("""{"patrolLeader":"chief"}""")!);
        guard.Sync(JsonNode.Parse("""{"elapsed":0,"stepMs":100,"pursuit":[{"x":2.1,"y":4.2},{"x":2.3,"y":4.1}]}""")!,100);
        check(guard.Position(150) is Point p0 && (p0-new Point(2.2,4.15)).Length<.001&&guard.Moving(150)&&!guard.Moving(300),"Independent guard motion retains fractional samples");
        var scene=PreviewRoom();var actor=new IndoorMovement(PreviewInstance());
        foreach(int hz in new[]{30,60,120,144}){
            var walking=new IndoorMovement(PreviewInstance());
            bool continuous=true;
            for(int i=0;i<hz;i++){
                if(i==0||i*10/hz!=(i-1)*10/hz)walking.Move(scene,new(1,0),100);
                var before=walking.DisplayLocation;
                walking.AdvanceVisual(1d/hz);
                var after=walking.DisplayLocation;
                continuous&=after.X>before.X&&after.X<=walking.Location.X&&after.Y==0&&
                    (i<hz/3||Math.Abs(after.X-before.X-walking.Speed/(double)hz)<.01);
            }
            check(continuous&&walking.Sequence==13&&walking.Location==new Point(450,0),
                $"Indoor {hz} Hz frames cover one second without pauses or extra movement packets");
            walking.Move(scene,default,0);
            for(int i=0;i<hz/4;i++)walking.AdvanceVisual(1d/hz);
            check(walking.DisplayLocation==walking.Location&&!walking.Animating,$"Indoor {hz} Hz key release finishes the last stride");
        }
        long sample=1000;
        check(IndoorMovement.Sample(ref sample,1099)==0&&IndoorMovement.Sample(ref sample,1100)==100&&
            IndoorMovement.Sample(ref sample,1510,true)==0&&IndoorMovement.Sample(ref sample,1520)==0&&
            IndoorMovement.Sample(ref sample,1610)==100&&IndoorMovement.Sample(ref sample,3600)==100,
            "Room pauses and queue pressure do not accumulate extra movement");
        var backlog=new IndoorMovement(PreviewInstance());
        for(int i=0;i<=IndoorMovement.QueueLimit;i++)backlog.Move(scene,new(1,0),100);
        var oldest=PreviewInstance();oldest["movementSequence"]=4;oldest["positionXCm"]=45;
        var ahead=backlog.Location;
        check(ahead.X==270&&backlog.Accept(oldest)&&backlog.Location==ahead&&backlog.Server.X==45,
            "Oldest reply in a full dungeon queue preserves newer steps");
        check(backlog.Accept(oldest,true,relocated:true)&&backlog.Location==backlog.Server&&
            backlog.DisplayLocation==backlog.Server&&!backlog.Animating,"A warp overrides even a matching old prediction");
        var delayed=new IndoorMovement(PreviewInstance());
        delayed.Move(scene,new(1,0),100);
        delayed.AdvanceVisual(.016);
        delayed.Move(scene,new(1,0),100);
        var echo=PreviewInstance();echo["movementSequence"]=4;echo["positionXCm"]=45;
        var beforeReply=delayed.DisplayLocation;
        check(delayed.Accept(echo)&&delayed.Accept(echo)&&delayed.Location.X==90&&delayed.Server.X==45&&delayed.DisplayLocation==beforeReply,
            "A confirmed earlier step and its hub echo cannot undo newer prediction");
        echo["movementSequence"]=5;echo["positionXCm"]=90;
        check(delayed.Accept(echo,true)&&delayed.DisplayLocation==beforeReply,"A matching room snapshot keeps the in-progress stride");
        echo["positionXCm"]=12;echo["corrected"]=true;
        check(delayed.Accept(echo)&&delayed.Location.X==12&&delayed.DisplayLocation==delayed.Server,"Indoor correction clears the presentation trail");
        check(scene.CameraAt(new(0,1180),3440,1440).Screen(new(220,1645)) is { X: >1759 and <1760, Y: >423 and <425 },
            "Tavern stays at Android dp scale on an ultrawide monitor");
        check(scene.Fixtures.Single(f=>f.Key=="tavern_bar_v1").Fitted(618,260).Height*IndoorScene.Scale is >=80 and <=95&&
            scene.Fixtures.First(f=>f.Key=="tavern_stool_v1").Fitted(128,146).Height*IndoorScene.Scale is >=25 and <=35,"Tavern counter and seating use Android proportions");
        check(scene.Allowed(new(0,0))&&!scene.Allowed(new(0,1300))&&!scene.Allowed(new(2810,0))&&scene.Step(new(-145,1220),new(12,30))==new Point(-133,1220),"Tavern collision, avatar radius and wall sliding");
        var move=System.Text.Json.JsonSerializer.SerializeToNode(actor.Move(scene,new(1,1),100));
        check(Math.Abs((actor.Location-new Point()).Length-45)<.001&&move.Int("clientSequence")==4&&move.Int("expectedStateVersion")==9&&move.Int("expectedZoneRevision")==2&&move.At("latitude")==null,"normalized indoor movement uses instance versions and no geographic location");
        check(actor.Move(scene,default,100)!=null&&actor.Move(scene,default,100)==null,"indoor movement sends one release");
        var stale=PreviewInstance();stale["movementSequence"]=2;
        check(!actor.Accept(stale),"indoor ignores stale corrections");
        stale["movementSequence"]=5;stale["positionXCm"]=170;
        check(actor.Accept(stale)&&actor.Location.X==170,"indoor applies authoritative position correction");
        check(IndoorView.Hearing(299)==100&&IndoorView.Hearing(750)==50&&IndoorView.Hearing(1200)==0,"Android proximity voice attenuation");
    }
    async Task CheckRoomScreen(Action<string,int,int> render,Func<DependencyObject,IEnumerable<AnimatedAvatar>> VisualAvatars){
        await TravelRoom(true);
        if(indoor==null||map==null||root.Children.Contains(map))throw new InvalidOperationException("Tavern isolation failed.");
        map.SpeakerFor=id=>id==""?Speaker.Open:Speaker.Talking;
        var occupants=indoor.Roster!.DeepClone();
        var self=occupants["occupants"]![0]!;
        var visitor=occupants["occupants"]![1]!;
        var original=map.ActiveCompanion;
        self["activeCosmeticCompanion"]=JsonNode.Parse("""{"characterCompanionId":"bird","displayName":"Griffin","visualAssetKey":"pet.griffin"}""");
        self["activeClassCompanion"]=JsonNode.Parse("""{"classCompanionId":"pet","displayName":"Wolf","visualAssetKey":"enemy.wolf.gray"}""");
        visitor["positionXCm"]=960;
        visitor["activeCosmeticCompanion"]=JsonNode.Parse("""{"characterCompanionId":"visitor-dog","displayName":"Pug","visualAssetKey":"pet.pug"}""");
        indoor.Occupants(occupants);
        VerifyMerc(map.ActiveClassPet?.Id=="pet"&&map.ActiveCompanion?.Id=="bird","room pet identities");
        var tavernOffers=System.Text.Json.JsonSerializer.SerializeToNode(new{
            hireGold=500,renewGold=100,minutes=60,maxPeriods=3,
            roster=IndoorView.Posts.Select(p=>new{role=p.Role,name=p.Name,displayRole=p.Label,lines=new[]{p.Role}})
        })!;
        indoor.BindOffers(tavernOffers);
        VerifyMerc(indoor.BartenderAppearance is JsonObject {Count:0},"legacy bartender look");
        var merrickLook=JsonNode.Parse("""{"schemaVersion":2,"hairStyle":4,"beardStyle":2,"eyesStyle":0,"browStyle":0,"mouthStyle":0,"eyewearStyle":-1,"topStyle":34,"bottomStyle":1,"glovesStyle":0,"bootsStyle":14,"helmetStyle":-1,"backStyle":17,"gearRightStyle":-1,"gearLeftStyle":20,"skinColor":"#E9B58E","hairColor":"#35515C","beardColor":"#35515C","browColor":"#35515C"}""")!;
        tavernOffers["bartenderAppearance"]=merrickLook.DeepClone();
        indoor.BindOffers(tavernOffers);
        VerifyMerc(JsonNode.DeepEquals(indoor.BartenderAppearance,merrickLook),"published bartender look");
        tavernOffers.AsObject().Remove("bartenderAppearance");
        indoor.BindOffers(tavernOffers);
        VerifyMerc(indoor.BartenderAppearance is JsonObject {Count:0},"bartender reset");
        tavernOffers["bartenderAppearance"]=merrickLook.DeepClone();
        indoor.BindOffers(tavernOffers);
        await indoor.PrimeAsync();indoor.InvalidateVisual();
        new ChatSession(this,CancellationToken.None).CheckTavernRotation(new IndoorView(PreviewInstance(),catalog,map));
        var at=Environment.TickCount64-165;
        chat!.Remark(indoor,new("demo-merc","tank","First round\u0027s on me.",true,DateTimeOffset.UtcNow,"Reply"),at);
        if(indoor.ReplyAt!=at+6000||indoor.Reply?.Text!="Reply")throw new InvalidOperationException("Tavern reply timing failed.");
        render("smoke-tavern-merc.png",1440,900);
        chat.Remark(indoor,new("demo-say","merrick",MerrickChatter.Lines["house"][24],true,DateTimeOffset.UtcNow),Environment.TickCount64-165);
        render("smoke-tavern.png",1440,900);
        VerifyMerc(indoor.DrawnPets==3,"local and visitor pets drawn");
        await CheckRoomFormation(indoor,"tavern-party-four",render);
        var otherFloor=occupants.DeepClone();
        otherFloor["occupants"]![1]!["floorId"]="upstairs";
        otherFloor["occupants"]!.AsArray().RemoveAt(0);
        indoor.Occupants(otherFloor);indoor.InvalidateVisual();root.UpdateLayout();
        render("smoke-tavern-pets.png",1440,900);
        VerifyMerc(indoor.DrawnPets==2,"retain local pets, exclude other floors");
        self["activeClassCompanion"]=null;self["activeCosmeticCompanion"]=null;
        visitor.AsObject().Remove("activeCosmeticCompanion");
        indoor.Occupants(occupants);
        VerifyMerc(map.ActiveCompanion==null&&map.ActiveClassPet==null,"explicit pet removal");
        map.ActiveCompanion=original;
        if(indoor.ActualWidth!=root.ActualWidth||indoor.ActualHeight!=root.ActualHeight||catalog.Art(IndoorScene.Shell)==null||indoor.Scene!.Fixtures.Any(f=>catalog.Art(f.Key)==null))
            throw new InvalidOperationException("Tavern surface or art missing.");
        if(ActivityScene()!="HOME"||indoor.Hearing("preview-visitor") is <=0 or >=100)throw new InvalidOperationException("Room presence or voice level mismatch.");
        indoor.Movement(JsonNode.Parse("""{"instanceId":"elsewhere","characterId":"preview-visitor","zoneKey":"interior","floorId":"interior","positionXCm":1700,"movementSequence":5}""")!);
        if(indoor.Hearing("preview-visitor")==0)throw new InvalidOperationException("Accepted movement from another room.");
        indoor.Movement(JsonNode.Parse("""{"instanceId":"demo","characterId":"preview-visitor","zoneKey":"interior","floorId":"interior","positionXCm":1700,"movementSequence":5}""")!);
        if(indoor.Hearing("preview-visitor")!=0)throw new InvalidOperationException("Distant peer remained audible.");
        indoor.Local.Location=new Point(0,1020);indoor.InvalidateVisual();render("smoke-tavern-board.png",1440,900);
        indoor.Local.Location=indoor.Local.Server=new Point(0,1180);indoor.InvalidateVisual();root.UpdateLayout();
        indoor.RoomClick(new Point(40,420));
        indoor.RoomClick(new Point(760,132));
        if(!panels.ContainsKey("NPC"))throw new InvalidOperationException("Clicking Merrick did not open dialogue.");
        root.UpdateLayout();
        foreach(var face in VisualAvatars(panelHosts["NPC"]))await face.PrimeAsync();
        VerifyMerc(JsonNode.DeepEquals(npcTarget?.Appearance,merrickLook),"bartender portrait matches room");
        render("smoke-merrick.png",1440,900);
        ClosePanel("NPC");
        ActivateHudButton("location");render("smoke-tavern-location.png",1440,900);
        CloseHudMenu();OpenSocial("Party voice");render("smoke-tavern-voice.png",1440,900);
        if(!VoiceCaption().Contains("Choose your party or nearby players"))throw new InvalidOperationException("Party and Tavern audio must have distinct entry points.");
        ClosePanel("Social");
        await CheckMercenaries(indoor,render);
        await CheckProject(render,VisualAvatars);
        indoor.Reset();
        if(ActivityScene()!=null||indoor.Ready||indoor.Scene!=null)throw new InvalidOperationException("Disconnected Tavern still published activity.");
        await TravelRoom(false);
        if(indoor!=null||!root.Children.Contains(map!))throw new InvalidOperationException("Tavern exit failed.");
        await CheckAssistants(render);
        await CheckHallScreen(render);await CheckCottageScreen(render);
    }
}
