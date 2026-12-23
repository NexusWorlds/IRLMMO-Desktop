using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    static JsonNode PreviewCottage(string plan,bool owner=true,bool inside=false){
        var n=PreviewInstance();bool big=plan==IndoorScene.Expanded;
        n["activeFloorPlanDefinitionKey"]=plan;n["role"]=owner?"owner":"guest";
        n["zoneKey"]=inside?"interior":"front_yard";n["floorId"]=inside?"ground":"yard";
        n["positionXCm"]=inside?(big?56:-220):(big?0:-25);n["positionYCm"]=inside?(big?-500:-160):(big?-690:-260);
        return n;
    }
    static JsonNode CottageZones(string plan){
        bool big=plan==IndoorScene.Expanded;
        object Bounds(int minX,int minY,int maxX,int maxY)=>new{minX,minY,maxX,maxY};
        object Door(string transitionKey,string targetZoneKey,int anchorXCm,int anchorYCm)=>new{transitionKey,targetZoneKey,anchorXCm,anchorYCm,
            interactionRadiusCm=150,transitionKind=targetZoneKey==""?"exit_home":"internal"};
        var yard=new{
            walkableBounds=big?Bounds(-1308,-950,1312,676):Bounds(-635,-350,635,350),
            walkableRegions=big?new[]{Bounds(-1308,-764,1312,676),Bounds(-170,-950,170,-730)}:new[]{Bounds(-635,-290,635,350),Bounds(-100,-350,50,-280)},
            placementBounds=big?Bounds(-1278,-734,1282,646):Bounds(-610,-270,610,320),
            ownerEntrySpawn=new{xCm=big?0:-25,yCm=big?-690:-260}
        };
        object Zone(string key,params object[] transitions)=>new{zoneKey=key,displayName=key=="interior"?"Interior":"Front Yard",
            floorPlanDefinitionKey=plan,definitionVersion=big?3:1,environment=key=="interior"?"indoor":"outdoor",assetKey=IndoorScene.CottageAsset(plan,key),
            cameraPixelsPerCm=key=="interior"&&!big?1.05:1.0,geometryJson=key=="interior"?"{}":JsonSerializer.Serialize(yard),transitions};
        return JsonSerializer.SerializeToNode(new{zones=new[]{
            Zone("front_yard",Door("house_door","interior",big?0:-60,big?650:335),Door("front_gate","",big?0:-25,big?-830:-335)),
            Zone("interior",Door("interior_exit_door","front_yard",big?56:-180,big?-630:-285))
        }})!;
    }
    static void LoadPreviewCottage(IndoorView view){
        bool big=view.Local.PlanKey==IndoorScene.Expanded;
        int chest=big?-1090:-470,mail=big?-970:-485,y=big?-400:-200;
        object Placement(string id,bool yard,int positionXCm,int positionYCm)=>new{furnishingId=id,placementId="p-"+id,rowVersion=11,
            zoneKey=yard?"front_yard":"interior",floorId=yard?"yard":"ground",isMaterialized=true,placementState="active",layerType="furniture",positionXCm,positionYCm};
        object Service(string id,string displayName,string serviceType,bool yard,int positionXCm,int positionYCm)=>new{anchorId=id,furnishingId=id,displayName,serviceType,
            floorId=yard?"yard":"ground",zoneKey=yard?"front_yard":"interior",positionXCm,positionYCm,interactionRadiusCm=180,isMaterialized=true};
        view.Furnishings=JsonSerializer.SerializeToNode(new{layoutRevision=12,furnishings=new object[]{
            new{furnishingId="box",displayName="Shared Storage",itemDefinitionId="item.home.fixture.shared_storage_chest",fixtureKind="shared_storage_chest",isPermanentFixture=true,footprintWidthCm=100,footprintDepthCm=90,rowVersion=3},
            new{furnishingId="mail",displayName="Mailbox",itemDefinitionId="item.home.fixture.mailbox",fixtureKind="mailbox",isPermanentFixture=true,footprintWidthCm=60,footprintDepthCm=60,rowVersion=3},
            new{furnishingId="table",displayName="Simple Table",itemDefinitionId="item.home.furniture.simple_table",canReturnToInventory=true,isInventoryBacked=true,footprintWidthCm=110,footprintDepthCm=90,rowVersion=4},
            new{furnishingId="bed",displayName="Simple Bed",itemDefinitionId="item.home.furniture.simple_bed",placementEligibility="indoor",containerScope="home_staging",isInventoryBacked=true,footprintWidthCm=135,footprintDepthCm=90,rowVersion=5}},
            placements=new[]{Placement("box",false,chest,0),Placement("mail",true,mail,y),Placement("table",false,0,0)}});
        view.Services=JsonSerializer.SerializeToNode(new{services=new[]{Service("box","Shared Storage","shared_storage",false,chest,0),Service("mail","Mailbox","mailbox",true,mail,y)}});
        view.Roster=JsonSerializer.SerializeToNode(new{instanceId=view.Local.Id,homeId=view.Home,currentOccupants=1,maximumOccupants=5,
            occupants=new[]{new{characterId=view.Local.Character,displayName="Preview adventurer",role=view.Local.Role,zoneKey=view.Local.Zone,connectionState="connected"}}});
        view.LoadRooms(CottageZones(view.Local.PlanKey));
    }
    static JsonNode PreviewMail()=>JsonNode.Parse("""
        {"unreadCount":1,"messages":[{"mailId":"demo","folder":"inbox","subject":"Welcome home","body":"Your furniture is ready.","senderName":"Morgan","recipientName":"Preview adventurer","sentAt":"2026-12-15T21:00:00Z","mailKind":"player","unclaimedGold":10,"hasUnclaimedValue":true,"goldAmount":10}]}
        """)!;
    void PreviewStorage(IndoorView view,JsonNode service,string kind=""){
        var storage=JsonNode.Parse("""{"instanceId":"demo","capacitySlots":16,"occupiedSlots":1,"contentRevision":3,"items":[{"storageSlot":0,"displayName":"Copper Ore","storageItemId":"ore","quantity":4,"rowVersion":12,"iconKey":"icon_inventory_copper_ore"}]}""")!;
        storage["storageKind"]=kind;var bag=ExampleBag();bag["grid"]=JsonNode.Parse("""{"capacitySlots":16,"occupiedSlots":2,"contentRevision":9}""");
        int slot=0;foreach(var item in bag.Rows("entries")){
            item["iconKey"]=slot==0?"icon_inventory_copper_ore":"icon_inventory_moonleaf";item["containerSlot"]=slot++;
            item["itemType"]=kind switch{"weapons_rack"=>"weapon","jewelry_stand"=>"accessory","wardrobe"=>"armor",_=>"material"};
        }
        RenderStorage(view,service,storage,bag);
    }
    static void CheckCottageContracts(Action<bool,string> check){
        foreach(var plan in new[]{IndoorScene.Starter,IndoorScene.Expanded}){
            var rooms=CottageZones(plan).Rows("zones").Select(n=>new IndoorScene(n)).ToDictionary(z=>z.Zone);
            var yard=rooms["front_yard"];var house=rooms["interior"];
            var local=new IndoorMovement(PreviewCottage(plan));var guest=new IndoorMovement(PreviewCottage(plan,false,true));
            var bad=PreviewCottage(plan);bad["floorId"]="front_yard";
            bool rejected=false;try{_=new IndoorMovement(bad);}catch(InvalidOperationException){rejected=true;}
            check(rejected,"Cottage rejects guild courtyard floor identity "+plan);
            check(local.Cottage&&local.Floor=="yard"&&local.Role=="owner"&&yard.Allowed(local.Location)&&yard.Nearest(local.Location)?.Exit==true,"Owner entry and gate "+plan);
            check(guest.Cottage&&guest.Floor=="ground"&&guest.Role=="guest"&&house.Allowed(guest.Location)&&house.Nearest(guest.Location)?.Target=="front_yard","Guest resume inside "+plan);
            check(yard.Camera==1d/3&&Math.Abs(house.Camera-(plan==IndoorScene.Starter?.35:1d/3))<.00001,"Android camera density "+plan);
            var transition=PreviewCottage(plan,true,true);transition["zoneRevision"]=3;transition["stateVersion"]=10;
            check(local.ChangeZone(transition,rooms)&&local.Floor=="ground"&&!local.ChangeZone(PreviewCottage(plan),rooms),"Door rejects stale yard snapshot "+plan);
            var item=JsonNode.Parse("""{"furnishingId":"f","placementEligibility":"indoor","rowVersion":7,"footprintWidthCm":40,"footprintDepthCm":40}""")!;
            var draft=new FurnitureDraft(item,null,new Point(2,1),12);
            var layout=JsonNode.Parse("""{"layoutRevision":12}""")!;
            check(draft.Position==new Point()&&yard.Reject(draft,layout)!=null&&house.Reject(draft,layout)==null,"Indoor eligibility and position snap "+plan);
            draft.Position=house.Spawn;check(house.Reject(draft,layout)!=null,"Protected doorway "+plan);
            var hanging=item.DeepClone();
            hanging["itemDefinitionId"]="item.home.furniture.frostlight_bell_wreath";
            hanging["footprintWidthCm"]=102;hanging["footprintDepthCm"]=10;hanging["layerType"]="floor_decoration";
            var mount=new FurnitureDraft(hanging,null,new Point(0,0),12);
            check(house.Reject(mount,layout)!=null&&yard.FindMount(mount,new Point(0,0))==null,"Reject floating and indoor-only yard hangings "+plan);
            var outdoor=hanging.DeepClone();outdoor["placementEligibility"]="indoor_or_outdoor";
            var wreath=new FurnitureDraft(outdoor,null,new(),12);
            check(yard.Reject(wreath,layout)!=null,"Reject lawn anchor "+plan);
            var yardMount=yard.FindMount(wreath,new Point(-380,780))!.Value;
            wreath.Position=new Point(yardMount.X,yardMount.Y);
            check(yardMount.Angle==0&&yardMount.X<0&&yard.Reject(wreath,layout)==null,"Face cottage wall "+plan);
            var otherWall=yard.FindMount(wreath,yard.CenterOf(wreath),15)!.Value;
            check(otherWall!=yardMount&&otherWall.Angle==0,"Cycle separate front wall panels "+plan);
            foreach(var angle in new[]{0,90,270}){
                var m=house.FindMount(mount,angle==0?new Point(0,760):house.CenterOf(mount),angle==0?0:1)!.Value;
                mount.Position=new Point(m.X,m.Y);mount.Angle=m.Angle;
                check(mount.Angle==angle&&house.Reject(mount,layout)==null&&mount.Request(local,"lease",false).Command.Int("rotationDegrees")==angle,"Wall snap and command "+plan+" "+angle);
            }
            var (method,command)=draft.Request(local,"lease",false);
            check(method=="PlaceFurnishing"&&command.Str("roomId")=="main"&&command.Str("floorId")=="ground"&&command.Long("expectedZoneRevision")==3&&command.Long("expectedFurnishingRowVersion")==7,"Editor command versions "+plan);
        }
        var offer=JsonNode.Parse("""{"canPurchase":true,"offerKey":"home/a","offerVersionToken":"v1"}""")!;
        var cat=JsonNode.Parse("""{"canPurchase":true,"isOwner":true,"ownerUserId":"owner","homeRowVersion":37,"goldRowVersion":8}""")!;
        var purchase=UnlockPlan(new("village","owner","npc.vendor.furniture.v1",1),cat,offer);
        var body=JsonSerializer.SerializeToNode(purchase.Body);
        check(purchase.Path.EndsWith("/home%2Fa/unlock")&&body.Long("expectedHomeRowVersion")==37&&body.Long("expectedGoldRowVersion")==8&&body.Str("expectedOfferVersionToken")=="v1","Merchant unlock carries current versions without activating the plan");
        var stale=JsonNode.Parse("""{"layoutRevision":11}""");
        var indoorItem=JsonNode.Parse("""{"footprintWidthCm":60,"footprintDepthCm":40,"furnishingId":"trial"}""")!;
        var trial=new FurnitureDraft(indoorItem,null,new(),12);
        var room=new IndoorScene(CottageZones(IndoorScene.Starter).Rows("zones").Last());
        check(room.Reject(trial,stale)!=null,"Stale furniture selection blocked");
        var occupied=JsonNode.Parse("""{"layoutRevision":12,"furnishings":[{"furnishingId":"rug","itemDefinitionId":"item.home.rug","footprintWidthCm":60,"footprintDepthCm":60}],"placements":[{"isMaterialized":true,"placementState":"active","zoneKey":"interior","floorId":"ground","furnishingId":"rug","positionXCm":0,"positionYCm":0}]}""")!;
        check(room.Reject(trial,occupied)==null,"Rug may overlap a furnishing");
        occupied["furnishings"]![0]!["itemDefinitionId"]="item.home.furniture.simple_table";
        check(room.Reject(trial,occupied)!=null,"Solid furnishing prevents overlapping placement");
        var success=JsonNode.Parse("""{"operation":{"resultCode":"class_switch_completed","message":"Stored 3 replaced or incompatible item(s) in specialized Home storage."},"characterSheet":{}}""")!;
        check(GameplayActions.ClassOutcome(success).Contains("Stored 3"),"Class switch displays the server's remote equipment result");
        var full=JsonNode.Parse("""{"operation":{"resultCode":"inventory_full","message":"Make 1 more bag slot(s) available before switching classes."},"characterSheet":{}}""")!;
        bool blocked=false;
        try{GameplayActions.ClassOutcome(full);}catch(InvalidOperationException ex){blocked=ex.Message.Contains("1 more bag slot");}
        check(blocked,"Blocked class switch keeps server space requirement");
        check(RequiresMiniGame("home.station.alchemy.v1")&&RequiresMiniGame("home.station.blacksmith_anvil.v1"),"Station interactions cannot bypass profession minigames");
    }
    async Task CheckHousingRequests(IndoorView view,JsonNode chest,Action<string,int,int> render){
        if(!preview||!view.Owner)throw new InvalidOperationException("Housing tests require local preview.");
        var calls=new List<(string Path,JsonNode? Body)>();
        var storage=JsonNode.Parse("""{"instanceId":"demo","capacitySlots":16,"contentRevision":31,"layoutRevision":2,"items":[{"storageSlot":0,"storageItemId":"ore","displayName":"Ore","rowVersion":12,"quantity":4}]}""")!;
        var bag=ExampleBag();bag["grid"]=JsonNode.Parse("""{"contentRevision":15,"rowVersion":6,"capacitySlots":16}""");
        var plans=JsonNode.Parse("""{"homeId":"test","homeRowVersion":5,"floorPlans":[{"displayName":"Starter Cottage","definitionKey":"home.starter_cottage.v1","isUnlocked":true,"isActive":true,"layoutRevision":12},{"displayName":"Expanded Cottage","definitionKey":"home.expanded_cottage.v1","isUnlocked":true,"layoutRevision":1}]}""")!;
        var fake=new SelfTest.FakeHandler{Handle=async req=>{
            var path=req.RequestUri!.AbsolutePath;
            var body=req.Content==null?null:JsonNode.Parse(await req.Content.ReadAsStringAsync());
            calls.Add((req.Method+" "+path,body));
            return path switch{
                "/api/auth/login"=>SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}"""),
                HomeApi+"/equipment-storage/box"=>SelfTest.Json("""{"equipmentStorage":{"instanceId":"demo","anchorId":"box","storageKind":"wardrobe","inventoryContentRevision":23,"capacitySlots":64,"items":[]}}"""),
                "/api/game/classes/switch"=>SelfTest.Json("""{"operation":{"resultCode":"class_switch_completed","message":"Restored 1 slot."},"characterSheet":{}}"""),
                HomeApi+"/storage"=>SelfTest.Json(JsonSerializer.Serialize(new{storage})),
                HomeApi+"/storage/withdraw"=>new HttpResponseMessage(HttpStatusCode.Conflict){Content=new StringContent("""{"message":"Storage changed. Refresh to continue."}""")},
                BagApi=>SelfTest.Json(bag.ToJsonString()),
                HomeApi+"/floor-plans"=>SelfTest.Json(JsonSerializer.Serialize(new{catalogue=plans})),
                HomeApi+"/visitor-access/permission"=>SelfTest.Json("{}"),
                HomeApi+"/visitor-access"=>SelfTest.Json("""{"visitorAccess":{"homeId":"test","permissionPreset":"guild","homeRowVersion":6}}"""),
                MailApi+"/messages/demo" or MailApi+"/messages/demo/read"=>SelfTest.Json("""{"mail":{"mailId":"demo","senderName":"Morgan","subject":"First letter","folder":"inbox","rowVersion":24,"goldAmount":10,"attachments":[{"lineNumber":6,"attachmentId":"x","quantity":2,"itemName":"Ore"}]}}"""),
                MailApi+"/messages/demo/claim-items"=>SelfTest.Json("""{"mail":{"success":true}}"""),
                "/api/game/world/progression"=>SelfTest.Json("""{"goldBalance":15}"""),
                _=>throw new InvalidOperationException("Unexpected fixture request "+path)
            };
        }};
        using var test=new GameApi("https://test.invalid",fake,"offline-housing");
        await test.LoginAsync("test@example.invalid","fixture");
        var previous=api;movementTimer.Stop();api=test;preview=false;
        void Capture(string name)=>render("smoke-home-"+name+".png",1440,900);
        try{
            await LoadStorage(view,chest);
            var req=StorageTransfer(view,chest,storage,bag,storage.Rows("items").Single(),false,2,3);
            await LoadStorage(view,chest,req);Capture("storage-stale");
            var transfer=calls.Single(x=>x.Path=="POST "+HomeApi+"/storage/withdraw").Body;
            if(transfer.Int("quantity")!=2||transfer.Int("preferredDestinationSlot")!=3||transfer.Long("expectedSourceRowVersion")!=12||
                transfer.Long("expectedInventoryContentRevision")!=15||transfer.Long("expectedStorageContentRevision")!=31||housingBusy||
                !panels["Housing"].IsEnabled||calls.Count(x=>x.Path=="GET "+HomeApi+"/storage")!=1)throw new InvalidOperationException("Rejected transfer was retried or stale.");
            var equipment=chest.DeepClone();equipment["serviceType"]="equipment_storage";
            storage["inventoryContentRevision"]=22;
            var gear=StorageTransfer(view,equipment,storage,bag,bag.Rows("entries").First(),true,1,4);
            if(gear.Path!=HomeApi+"/equipment-storage/box/deposit"||JsonSerializer.SerializeToNode(gear.Body).Long("expectedInventoryContentRevision")!=22)
                throw new InvalidOperationException("Equipment storage used the wrong authority.");
            RenderStorage(view,equipment,storage,bag);
            var change=GameplayActions.SwitchClass(JsonNode.Parse("""{"classId":"mage"}""")!);
            int first=calls.Count;
            GameplayActions.ClassOutcome(await test.SendAsync(change.Method,change.Path,change.Body));
            await RefreshClassStorage(view);
            if(!calls.Skip(first).Select(c=>c.Path).SequenceEqual(new[]{"POST /api/game/classes/switch","GET "+HomeApi+"/equipment-storage/box","GET "+BagApi})||
                calls[first].Body is not JsonObject payload||payload.Count!=2||payload.Str("targetClassId")!="mage"||!Guid.TryParse(payload.Str("clientActionId"),out _))
                throw new InvalidOperationException("Remote switch must refresh the fixture and bag without client transfers.");
            await ManageCottage(view);Capture("plans");
            await HomeAccess(view,HttpMethod.Put,"/visitor-access/permission",new{permissionPreset="guild",expectedHomeRowVersion=5});
            if(calls[^2].Path!="PUT "+HomeApi+"/visitor-access/permission"||calls.Last().Path!="GET "+HomeApi+"/visitor-access")throw new InvalidOperationException("Missing visitor permissions reload.");
            await CheckCraftStations(view,chest,Capture);
            await MailDetail(view,"demo");Capture("mail-detail");
            var msg=JsonNode.Parse("""{"mailId":"demo","rowVersion":24}""");
            await MailDetail(view,"demo","claim-items",msg,["x"]);
            var claim=calls.Single(x=>x.Path=="POST "+MailApi+"/messages/demo/claim-items").Body;
            if(claim.Long("expectedMailRowVersion")!=24||claim.Long("expectedInventoryRowVersion")!=6||claim.At("attachmentIds")?[0]?.ToString()!="x")throw new InvalidOperationException("Mail version mismatch.");
            ClosePanel("Housing");
            var actor=new WorldActor("Furniture",default,"npc","furniture",VillageNpc:new("test","owner","npc.vendor.furniture.v1",1));
            var offer=JsonNode.Parse("""{"displayName":"Expanded Cottage","description":"Expanded floor plan","unitPrice":500,"placementLimit":60,"maximumOccupants":5}""")!;
            OpenPanel("NPC");RenderPlanOffer(actor,JsonNode.Parse("""{"characterGold":1000}""")!,offer);Capture("merchant");ClosePanel("NPC");
        }finally{preview=true;api=previous;ClosePanel("Housing");}
    }
    async Task CheckCottageScreen(Action<string,int,int> render){
        foreach(bool owner in new[]{true,false}){
            var plan=owner?IndoorScene.Starter:IndoorScene.Expanded;
            await EnterWorldAsync(true,PreviewCottage(plan,owner));
            if(owner){
                OpenPanel("Character");RenderClassConfirm(DemoData.Character,DemoData.Character.Rows("classes").Last());
                render("smoke-home-switch.png",1440,900);ClosePanel("Character");
            }
            var view=indoor!;
            void Capture(string name){
                if(!view.Ready||catalog.Art(view.Scene!.Asset)==null||root.Children.Contains(map!)||view.Tavern||view.Hall)throw new InvalidOperationException("Home scene isolation.");
                view.InvalidateVisual();render("smoke-home-"+name+".png",1440,900);
                if(view.DrawnPets!=(view.Editing?0:1))throw new InvalidOperationException("Home companion visibility "+name);
                if(view.ActualWidth!=root.ActualWidth||view.ActualHeight!=root.ActualHeight)throw new InvalidOperationException("Home viewport clipped.");
            }
            await view.PrimeAsync();Capture(owner?"yard":"expanded-yard");
            var hanging=JsonNode.Parse("""{"furnishingId":"yard-lights","itemDefinitionId":"item.home.furniture.frostlight_lights","displayName":"Festival lights","footprintWidthCm":205,"footprintDepthCm":10,"layerType":"floor_decoration","placementEligibility":"indoor_or_outdoor"}""")!;
            if(owner){
                await BeginDecoration(view);
                view.SelectFurniture(hanging);
                view.PositionDraft(new Point(-370,440));
                var selected=view.Draft!;
                if(view.Scene!.Reject(selected,view.Furnishings)!=null||selected.Position.X>=0)throw new InvalidOperationException("Yard mounting failed.");
                view.Nudge(new Vector(0,1));
                view.RotateDraft(15);
                if(selected.Shift.Y!=2||selected.Position.X<=0||selected.Angle!=0||view.Scene.Reject(selected,view.Furnishings)!=null)throw new InvalidOperationException("Yard section switch lost offset.");
                Capture("yard-wall-edit");
                await FinishDecoration(view);
                await CheckRoomFormation(view,"home-party-four",render);
            }else{
                var snapshot=view.Furnishings!.DeepClone();
                snapshot["furnishings"]!.AsArray().Add(hanging);
                foreach(int y in new[]{790,-910}){
                    if(y<0){hanging=hanging.DeepClone();hanging["furnishingId"]="yard-garland";snapshot["furnishings"]!.AsArray().Add(hanging);}
                    var test=new FurnitureDraft(hanging,null,new(),snapshot.Long("layoutRevision"));
                    var m=view.Scene!.FindMount(test,new Point(-385,y))!.Value;
                    snapshot["placements"]!.AsArray().Add(new JsonObject{
                        ["furnishingId"]=hanging.Str("furnishingId"),["zoneKey"]="front_yard",["floorId"]="yard",
                        ["positionXCm"]=m.X,["positionYCm"]=m.Y,["rotationDegrees"]=m.Angle,
                        ["isMaterialized"]=true,["placementState"]="active",["layerType"]="floor_decoration"
                    });
                }
                view.Scene!.Furnish(snapshot);
                Capture("expanded-yard-walls");
                view.Scene.Furnish(view.Furnishings);
            }
            if(RoomMenu(view).Any(row=>row.Item1=="Edit Mode")!=owner||RoomMenu(view).Any(row=>row.Item1=="Home Access")!=owner)throw new InvalidOperationException("Home permissions.");
            var mail=view.Services.Rows("services").Last();view.Local.Location=view.Local.Server=IndoorMovement.Position(mail)+new Vector(100,0);
            if(view.NearbyRings!=0||LocationDestination(view).Title!=(owner?"Home":"Inside"))throw new InvalidOperationException("Unexpected distant ring or room destination.");
            Capture(owner?"near-mail":"near-mail-guest");
            if(view.NearbyRings!=1)throw new InvalidOperationException("Mailbox proximity ring missing.");
            var station=mail.DeepClone();station["displayName"]="Alchemy";station["serviceType"]="crafting_station";
            station["positionXCm"]=mail.Int("positionXCm")+280;station["furnishingId"]="station";
            var services=(JsonArray)view.Services.At("services")!;services.Add(station);
            Capture(owner?"near-station":"near-station-guest");
            if(view.NearbyRings!=2)throw new InvalidOperationException("Station radius boundary.");
            station["positionXCm"]=mail.Int("positionXCm")+281;
            if(view.CanReach(station))throw new InvalidOperationException("Station beyond reach.");
            services.Remove(station);
            OpenRoomService(view,mail);Capture(owner?"mail":"mail-guest");
            if(owner){
                var data=PreviewMail();data.Rows("messages").First()["folder"]="sent";
                RenderMailFolder(view,data,"sent");Capture("sent");
                var example=JsonNode.Parse("""{"inventoryItemId":"fixture","quantity":4,"eligibleQuantity":3,"rowVersion":2,"name":"Copper Ore","iconKey":"icon_inventory_copper_ore","containerSlot":0,"bindingStatus":"unbound","bindingRule":"Bind on Equip","isTradeable":true}""")!;
                if(MailEligible(example)!=3)throw new InvalidOperationException("Mail eligibility.");
                example["reservedQuantity"]=1;if(MailEligible(example)!=0)throw new InvalidOperationException("Reserved mail attachment.");
                example["reservedQuantity"]=0;
                RenderCompose(view,new JsonObject{["entries"]=new JsonArray(example)});Capture("compose");
                TradeQuestion("ui963",()=>{},"Copper Ore","Choose 1 to 3.",new System.Windows.Controls.TextBox{Text="1"},"ServicePrompts.editor.json","Set");
                Capture("mail-quantity");CloseTradePrompt();
            }
            ClosePanel("Housing");
            var door=view.Scene!.Doors.Single(d=>!d.Exit);
            view.Local.Location=view.Local.Server=door.Anchor-new Vector(0,100);await UseRoomDoor(view,door);
            if(view.Local.Floor!="ground"||view.Scene!.Furniture.Count!=2)throw new InvalidOperationException("Home interior transition.");
            Capture(owner?"interior":"expanded-interior");
            if(!owner){
                var old=view.Furnishings!;
                var seasonal=old.DeepClone();
                foreach(var (key,x,angle) in new[]{("frostlight_lights",-1240,90),("frostlight_icicles",1075,270)}){
                    var id="item.home.furniture."+key;
                    var spec=FurnitureArt.Find(id);
                    seasonal["furnishings"]!.AsArray().Add(JsonSerializer.SerializeToNode(new{furnishingId=key,displayName=key,
                        itemDefinitionId=id,footprintWidthCm=spec.Int("width"),footprintDepthCm=10,layerType="floor_decoration"}));
                    seasonal["placements"]!.AsArray().Add(JsonSerializer.SerializeToNode(new{furnishingId=key,zoneKey="interior",floorId="ground",
                        isMaterialized=true,placementState="active",layerType="floor_decoration",positionXCm=x,positionYCm=345,rotationDegrees=angle}));
                }
                view.Scene.Furnish(seasonal);
                Capture("wall-strings");
                view.Scene.Furnish(old);view.InvalidateVisual();
            }
            if(owner){
                var old=view.Furnishings!;
                var next=old.DeepClone();
                foreach(var (key,x,y) in new[]{("hearth_chair",115,-130),("jade_fern",135,140),("spell_library",-115,170),("ember_hearth",310,20)}){
                    next["furnishings"]!.AsArray().Add(JsonSerializer.SerializeToNode(new{furnishingId=key,displayName=key,
                        itemDefinitionId="item.home.furniture."+key,footprintWidthCm=100,footprintDepthCm=80}));
                    next["placements"]!.AsArray().Add(JsonSerializer.SerializeToNode(new{furnishingId=key,zoneKey="interior",floorId="ground",
                        isMaterialized=true,placementState="active",layerType="furniture",positionXCm=x,positionYCm=y}));
                }
                view.Scene!.Furnish(next);
                if(view.Scene.Furniture.Count!=6||view.Scene.Furniture.First(p=>p.Id=="hearth_chair").Width!=136)
                    throw new System.IO.InvalidDataException("Furniture size or binding");
                foreach(var (key,x,y) in new[]{("frostlight_lights",0,245),("frostlight_bell_wreath",-420,245),("frostlight_stockings",340,135)}){
                    next["furnishings"]!.AsArray().Add(JsonSerializer.SerializeToNode(new{furnishingId=key,displayName=key,
                        itemDefinitionId="item.home.furniture."+key,footprintWidthCm=100,footprintDepthCm=10}));
                    next["placements"]!.AsArray().Add(JsonSerializer.SerializeToNode(new{furnishingId=key,zoneKey="interior",floorId="ground",
                        isMaterialized=true,placementState="active",layerType="floor_decoration",positionXCm=x,positionYCm=y}));
                }
                view.Scene.Furnish(next);
                if(view.Scene.Furniture.Count!=9||!view.Scene.Furniture.First(p=>p.Id=="frostlight_lights").Bounds.IsEmpty)
                    throw new System.IO.InvalidDataException("Wall decor should not block the floor");
                view.InvalidateVisual();Capture("furniture-workshop");
                view.Scene.Furnish(old);view.InvalidateVisual();
            }
            if(owner)await CheckGearAliases(render,true);
            ActivateHudButton("location");Capture(owner?"owner":"visitor");CloseHudMenu();
            var chest=view.Services.Rows("services").First();view.Local.Location=view.Local.Server=IndoorMovement.Position(chest)+new Vector(120,0);
            OpenRoomService(view,chest);
            if(panels.ContainsKey("Housing")!=owner)throw new InvalidOperationException("Guest storage permissions.");
            if(owner){
                Capture("storage");
                foreach(string kind in new[]{"shared","wardrobe","weapons_rack","jewelry_stand"}){
                    RenderStoredItem(kind,kind,JsonNode.Parse("""{"displayName":"Preview","rarity":"Common","iconKey":"icon_inventory_copper_ore","quantity":3,"storageSlot":0}""")!,false,null,()=>{});
                    Capture(kind+"-detail");
                }
                TradeQuestion("ui957",()=>{},"Store Copper Ore","Quantity (1-3)",new System.Windows.Controls.TextBox{Text="2"},PanelDocument("Storage"),"Confirm");
                Capture("storage-quantity");CloseTradePrompt();
                await CheckHousingRequests(view,chest,render);
                foreach(string kind in new[]{"wardrobe","weapons_rack","jewelry_stand"}){PreviewStorage(view,chest,kind);Capture(kind);}
                ClosePanel("Housing");RenderHomeAccess(view,JsonNode.Parse("""{"homeId":"test","permissionPreset":"friends"}""")!);Capture("access");ClosePanel("Housing");
                await BeginDecoration(view);view.SelectFurniture(view.Furnishings.Rows("furnishings").First());
                var camera=view.Scene.CameraAt(view.EditCenter!.Value,view.ActualWidth,view.ActualHeight);
                if(!view.EditBounds(view.Draft!,camera).Pick.IsEmpty)throw new InvalidOperationException("Cannot pick up a permanent fixture.");
                if(view.Draft!.Rules.CanRotate||view.Draft.Rules.Mode!="Fixed")throw new InvalidOperationException("Fixture controls");
                view.SelectFurniture(view.Furnishings.Rows("furnishings").ElementAt(2));
                camera=view.Scene.CameraAt(view.EditCenter!.Value,view.ActualWidth,view.ActualHeight);
                var controls=view.EditBounds(view.Draft!,camera);
                if(controls.Pick.IsEmpty)throw new InvalidOperationException("Missing Pick Up.");
                view.EditPress(controls.Left.TopLeft+new Vector(21,21));
                if(view.Draft?.Angle!=270)throw new InvalidOperationException("Directional table turn failed.");
                view.RotateDraft(15);
                if(view.Draft?.Angle!=0)throw new InvalidOperationException("Directional table return failed.");
                var flat=view.Draft.Item.DeepClone();
                flat["itemDefinitionId"]="item.home.furniture.woven_rug";
                flat["displayName"]="Woven rug";
                view.SelectFurniture(flat);
                controls=view.EditBounds(view.Draft!,camera);
                view.EditPress(controls.Left.TopLeft+new Vector(21,21));
                if(view.Draft?.Angle!=345)throw new InvalidOperationException("Left rotation failed.");
                view.EditPress(controls.Right.TopLeft+new Vector(21,21));
                view.EditPress(controls.Right.TopLeft+new Vector(21,21));
                if(!view.Editing||view.Draft?.Angle!=15||view.Scene.Reject(view.Draft,view.Furnishings)!=null||view.Draft.Request(view.Local,"x",false).Method!="RotateFurnishing")throw new InvalidOperationException("Furniture rotation failed.");
                for(int n=0;n<16;n++)view.Nudge(new Vector(1,0));
                var fine=view.Draft.Request(view.Local,"x",false);
                if(fine.Method!="MoveFurnishing"||fine.Command.At("adjustment").Int("x")!=25)throw new InvalidOperationException("Nudge cap and wire");
                view.Nudge(new Vector());
                if(view.Draft.Shift.X!=0)throw new InvalidOperationException("Reset offset");
                view.Draft.Position=new Point(0,150);
                if(view.Draft.Request(view.Local,"x",false).Method!="MoveFurnishing"||view.Draft.Request(view.Local,"x",true).Method!="RemoveFurnishing")throw new InvalidOperationException("Furniture actions.");
                Capture("edit");
                bool picked=false;var previous=view.PickUp;view.PickUp=()=>picked=true;
                view.EditPress(view.EditBounds(view.Draft,camera).Pick.TopLeft+new Vector(42,17));view.PickUp=previous;
                if(!picked)throw new InvalidOperationException("Pick Up hit target.");
                var previousDraft=view.Draft;var previousCenter=view.EditCenter;
                var books=flat.DeepClone();books["itemDefinitionId"]="item.home.furniture.tabletop_books";books["furnishingId"]="books";
                books["footprintWidthCm"]=22;books["footprintDepthCm"]=10;books["layerType"]="floor_decoration";
                var table=new IndoorScene.Furnishing("desk","Desk","item.home.furniture.simple_table",new Point(190,40),180,125,0,Rect.Empty){
                    Rules=new IRLMMO.Placement.PositionRules(Surface:new IRLMMO.Placement.Shelf())};
                view.Scene.Furniture.Add(table);
                view.SelectFurniture(books);view.EditCenter=new Point(150,50);
                var top=view.Scene.Tables().First(t=>t.Id=="desk");
                view.PositionDraft(top.Resolve(new()));
                view.RotateDraft(15);
                if(view.Draft!.Shift.ParentFurnishingId!="desk"||view.Draft.Angle!=0||!view.EditBounds(view.Draft,camera).Left.IsEmpty)
                    throw new InvalidOperationException("Tabletop attachment and disabled rotate");
                view.Nudge(new Vector(1,0));
                if(view.Draft.Shift.U<=500)throw new InvalidOperationException("Move on surface");
                Capture("tabletop");
                view.PositionDraft(new Point(-103,7));
                if(view.Draft.Shift.Attached||view.VisualBase(view.Draft)!=new Point(-103,7))throw new InvalidOperationException("Free detach");
                view.Scene.Furniture.Remove(table);
                var wallItem=flat.DeepClone();
                wallItem["itemDefinitionId"]="item.home.furniture.frostlight_bell_wreath";wallItem["displayName"]="Hollybell wreath";
                wallItem["footprintWidthCm"]=102;wallItem["footprintDepthCm"]=10;wallItem["layerType"]="floor_decoration";
                view.SelectFurniture(wallItem);
                view.PositionDraft(new Point(-583,180));
                if(view.Draft!.Angle!=90||view.Scene.Reject(view.Draft,view.Furnishings)!=null)throw new InvalidOperationException("Left wall placement");
                view.Nudge(new Vector(0,-25));Capture("wall-left");
                camera=view.Scene.CameraAt(view.EditCenter!.Value,view.ActualWidth,view.ActualHeight);
                view.EditPress(view.EditBounds(view.Draft,camera).Right.TopLeft+new Vector(21,21));
                if(view.Draft.Angle!=270||view.Draft.Request(view.Local,"x",false).Method!="MoveFurnishing")throw new InvalidOperationException("Wall transfer");
                Capture("wall-right");
                view.Draft=previousDraft;view.EditCenter=previousCenter;view.InvalidateVisual();
                FurnitureList(view,true);Capture("staged");await FinishDecoration(view);
                Capture("after-edit");
            }
            var exit=view.Scene!.Doors.Single();view.Local.Location=view.Local.Server=exit.Anchor+new Vector(0,120);await UseRoomDoor(view,exit);
            if(view.Local.Floor!="yard"||view.Scene!.Furniture.Count!=1||view.Editing)throw new InvalidOperationException("Yard return failed.");
            await TravelRoom(false);
        }
    }
}
