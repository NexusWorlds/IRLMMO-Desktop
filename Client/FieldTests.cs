using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckFieldActions(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool ok,string issue){if(!ok)throw new InvalidOperationException("Field actions: "+issue);}
        var before=(api,character,sheet,preview,map!.ActiveClassPet,map.Appearance,assistantAccess,interactionNotice,assistantSession,partyState);
        bool running=movementTimer.IsEnabled;movementTimer.Stop();
        switchTestDirectory=Directory.CreateTempSubdirectory("class-check-").FullName;
        var time=DateTimeOffset.Parse("2026-12-17T00:00:00Z");
        string key="hunter",petName="Wolf",cast="",ability="",target="";
        int hp=0,starts=0,completes=0,cancels=0,unknown=0;
        bool cooldown=true;
        var attempts=new List<string>();
        object Job(string id,string name,bool can)=>new{classId=id,className=name,level=50,isCurrentClass=key==id,canSwitch=can&&key!=id,
            role=id=="priest"?"healer":"damage",experience=12000,unspentProgressionPoints=2,switchRestrictionMessage="Unavailable during this quest."};
        JsonNode Sheet()=>JsonSerializer.SerializeToNode(new{characterId="local",serverTimeUtc=time,
            character=new{characterId="local",name="Wren",effectiveAppearance=SpineAvatar.PreviewAppearance},
            classes=new[]{Job("mage","Mage",false),Job("priest","Priest",true),Job("hunter","Hunter",true)},
            currentClass=Job(key,key=="hunter"?"Hunter":"Priest",false),activeEffects=Array.Empty<object>(),
            activeClassPet=key=="hunter"?new{classPetId="hunter-wolf:local",sourceClassId="hunter",displayName=petName,visualAssetKey="enemy.wolf.gray",isCombatCapable=true}:null,
            vitals=new{classPet=key=="hunter"?new{health=new{current=hp,maximum=130}}:null,health=new{current=97,maximum=120},classResource=new{current=40,maximum=65}}})!;
        JsonNode Projection()=>JsonSerializer.SerializeToNode(new{classId=key,serverTimeUtc=time,
            availableAbilityIds=key=="hunter"?new[]{"hunter_tend_companion","hunter_revive_companion","hunter_switch_companion"}:FieldPolicy.Support(key),
            hunterReviveCooldownEndsAt=cooldown?time.AddSeconds(67):time,
            activeAction=cast==""?null:new{abilityId=ability,clientActionId=cast,targetKey=target,completesAt=time.AddMilliseconds(50)},
            hunterCompanions=new[]{
                new{isSelected=true,isEligible=true,isDowned=hp==0,currentHealth=hp,maximumHealth=130,companionId="wolf",displayName=petName,visualAssetKey="enemy.wolf.gray"},
                new{isSelected=false,isEligible=true,isDowned=false,currentHealth=100,maximumHealth=130,companionId="bear",displayName="Bear",visualAssetKey="bear"}
            }})!;
        static HttpResponseMessage Reply(object value,bool conflict=false){
            var response=SelfTest.Json(JsonSerializer.Serialize(value));if(conflict)response.StatusCode=HttpStatusCode.Conflict;return response;
        }
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async req=>{
            var path=req.RequestUri!.AbsolutePath;
            var body=req.Content==null?null:JsonNode.Parse(await req.Content.ReadAsStringAsync());
            if(path=="/api/auth/login")return Reply(new{userId="test",sessionId="field",accessToken="a",refreshToken="r",accessTokenExpiresAt="2099-01-01T00:00:00Z"});
            if(path==GameplayPath("Character"))return Reply(Sheet());
            if(path=="/api/game/classes/switch"){
                string id=body.Str("clientActionId");attempts.Add(id);
                if(attempts.Count==2)throw new HttpRequestException("interrupted");
                bool reject=attempts.Count==1;
                if(!reject)key=body.Str("targetClassId");
                if(attempts.Count==4)throw new HttpRequestException("committed but response interrupted");
                return Reply(new{operation=new{clientActionId=id,targetClassId=body.Str("targetClassId"),
                    resultCode=reject?"inventory_full":"class_switch_completed",message=reject?"Free one more bag slot.":"Restored gear."},characterSheet=Sheet()},reject);
            }
            if(path==FieldPath)return Reply(Projection());
            if(path=="/api/game/class-companion/name"&&req.Method==HttpMethod.Put&&body.Str("companionId")=="wolf"){
                petName=body.Str("displayName");return Reply(new{resultCode="class_companion_renamed",projection=Projection()});
            }
            if(path==FieldPath+"/start"&&cast==""&&Guid.TryParse(body.Str("clientActionId"),out _)){
                starts++;ability=body.Str("abilityId");target=body.Str("targetKey");cast=body.Str("clientActionId");
                return Reply(new{resultCode="world_class_action_started",projection=Projection()});
            }
            if(path==FieldPath+"/complete"&&cast!=""&&cast==body.Str("clientActionId")){
                completes++;cast="";time=time.AddSeconds(1);
                if(ability=="hunter_revive_companion")hp=80;
                return Reply(new{resultCode="world_class_action_completed",projection=Projection()});
            }
            if(path==FieldPath+"/cancel"&&cast!=""&&cast==body.Str("clientActionId")){
                cancels++;cast="";return Reply(new{resultCode="world_class_action_cancelled",projection=Projection()});
            }
            unknown++;throw new InvalidOperationException(path);
        }},"field");
        void Capture(string scene)=>render("smoke-field-"+scene+".png",1440,900);
        void Press(string id){
            LayoutMerc();
            var button=descendants(root).OfType<Button>().LastOrDefault(x=>Equals(x.Tag,"ui."+id));
            Check(button?.IsEnabled==true,"missing "+id);
            button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,button));
        }
        async Task Ready(){
            for(int i=0;i<200&&(gameplayBusy||loadingClasses);i++)await Task.Delay(10);
            Check(!gameplayBusy&&!loadingClasses,"class timeout");LayoutMerc();
        }
        async Task Command(string id){
            var menu=fieldMenu!;
            Check(menu!=null&&menu.Items.Any(a=>a.Id==id&&a.Enabled),"command "+id);
            menu!.Ring.Activate(menu.Items.FindIndex(x=>x.Id==id));await fieldWork;
        }
        async Task Finish(){
            Check(completeAt>0,"completion scheduled");
            await Task.Delay(150);nextFieldUpdate=0;TickField();await fieldWork;
        }
        try{
            api=client;await client.LoginAsync("test","test");preview=false;assistantAccess=default;
            character=new JsonObject{["characterId"]="local"};ApplyClassSheet(Sheet());LayoutMerc();
            map.RefreshActorPositions(Environment.TickCount64);
            Check(await map.PrimePet("enemy.wolf.gray"),"pet sprite");
            Check(petCard!=null&&PetDown,"downed card");
            partyState=JsonNode.Parse("""{"party":{"members":[{"characterId":"friend","displayName":"Iona","currentClassId":"bard","level":50,"effectiveAppearance":{"hairStyle":2}}]}}""");
            RenderPartyHud();LayoutMerc();
            var partyFrame=hudElements.Single(x=>x.Value=="hud_party").Key;
            Check(Canvas.GetTop(partyFrame)>=Canvas.GetTop(petCard!)+petCard!.Height+4,"pet and party separation");
            async Task PrimeCards(){
                LayoutMerc();
                foreach(var actor in descendants(hud!).OfType<AnimatedAvatar>().ToArray())await actor.PrimeAsync();
            }
            var members=partyState!.At("party")!.At("members")!.AsArray();
            var friend=members[0]!;
            void CheckHealth(int index,double fill,Color start,Color end,string text){
                var card=(Canvas)partyHud!.Children[index];
                var hp=card.Children.OfType<Grid>().Single(g=>Canvas.GetTop(g)==31);
                var brush=(LinearGradientBrush)((Border)hp.Children[1]).Background;
                Check(brush.GradientStops[0].Color==start&&brush.GradientStops[1].Color==end,"party HP palette "+text);
                Check(Math.Abs(hp.Children[1].Clip.Bounds.Width-126*fill)<.001,"party HP width "+text);
                Check(hp.Children.OfType<TextBlock>().Single().Text==text,"party HP label "+text);
            }
            var green=Color.FromRgb(40,118,63);var bright=Color.FromRgb(72,197,119);
            CheckHealth(0,0,green,bright,"HP --/--");
            friend["currentHealth"]=200;friend["maximumHealth"]=200;
            friend["resourceKey"]="mana";friend["currentResource"]=60;friend["maximumResource"]=100;
            members.Add(JsonNode.Parse("""{"characterId":"second","displayName":"Rin","currentClassId":"dark_knight","currentHealth":50,"maximumHealth":200,"resourceKey":"corruption","currentResource":35,"maximumResource":100,"level":50,"effectiveAppearance":{"hairStyle":1}}"""));
            RenderPartyHud();await PrimeCards();
            CheckHealth(0,1,green,bright,"HP 200/200");
            CheckHealth(1,.25,Color.FromRgb(151,30,31),Color.FromRgb(225,61,48),"HP 50/200");
            Capture("party-health");
            members[1]!["currentHealth"]=51;
            RenderPartyHud();LayoutMerc();
            CheckHealth(1,.255,green,bright,"HP 51/200");
            members.RemoveAt(1);
            RenderPartyHud();
            await PrimeCards();
            SelfActions();await fieldWork;Capture("cooldown");
            Check(descendants(petCard!).OfType<WorldMap.PetImage>().Single().Drawn,"first pet portrait");
            Check(fieldMenu!.Items.Any(a=>!a.Enabled&&a.Label=="Revive 1:07"),"cooldown clock");
            await Command("close");cooldown=false;
            Check(map.PetPoint!=null,"local pet anchor");map.PressAt(map.PetPoint!.Value);await fieldWork;Capture("pet");
            await Command("hunter_revive_companion");Check(target=="wolf"&&starts==1,"stable companion id");
            Capture("cancel");await Command(FieldPolicy.PetCancel);Check(cancels==1,"cancel");
            await Command("close");SelfActions();await fieldWork;Capture("recovery");
            await Command("hunter_revive_companion");await Command("close");await Finish();
            Check(!PetDown&&hp==80&&completes==1&&fieldMenu==null,"revive after close");
            var stale=Projection();stale["serverTimeUtc"]=time.AddSeconds(-2);stale["hunterCompanions"]![0]!["isDowned"]=true;
            petHealth.Update(map.ActiveClassPet,stale,true);Check(!PetDown,"delayed projection");
            var wrong=map.ActiveClassPet! with {AssetKey="other"};
            Check(petHealth.For(wrong)==null&&FieldPolicy.Selected(Projection(),wrong)==null,"form change");
            await PrimeCards();
            petCard!.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent});
            await fieldWork;Capture("care");
            Check(fieldMenu!.Items.Any(a=>a.Id=="hunter_switch_companion:bear"&&a.Enabled),"switch companion");
            await Command("class_companion_rename");Capture("rename");
            var input=descendants(tradePrompt!).OfType<TextBox>().Single();input.Text="Ember";Press("positive");await fieldWork;
            Check(map.ActiveClassPet?.Name=="Ember"&&petName=="Ember","rename");
            await PrimeCards();OpenPanel("Classes");Capture("classes");Press("refresh");await Ready();
            Press("switch");Capture("confirm");Press("negative");Check(attempts.Count==0,"decline switch");
            Press("switch");Press("positive");await Ready();Capture("rejected");Press("positive");
            Check(key=="hunter"&&Journal()!.Pending("priest")==null,"rejection");
            Press("switch");Press("positive");await Ready();Capture("retry");Press("positive");
            Check(Journal()!.Pending("priest")==attempts[1],"persistent retry");
            ClosePanel("Classes");OpenPanel("Classes");Press("switch");Press("positive");await Ready();
            Check(attempts.Count==3&&attempts[0]!=attempts[1]&&attempts[1]==attempts[2]&&key=="priest"&&
                ActiveClassKey==key&&map.ActiveClassPet==null&&petCard==null&&!panels.ContainsKey("Classes"),"commit and clear pet");
            Check(!Directory.EnumerateFiles(switchTestDirectory).Any(),"journal cleanup");
            Check(Canvas.GetTop(partyFrame)==DesktopHudFrame(catalog,"hud_party",root.ActualWidth,root.ActualHeight)!.Value.Top,"party returns after switch");
            await PrimeCards();SelfActions();await fieldWork;Capture("support");await Command("priest_mend");
            Check(target=="self"&&ability=="priest_mend","self target");Capture("casting");await Finish();
            Check(completes==2&&starts==3&&unknown==0,"one completion per cast");
            await Command("close");
            assistantSession=client.SessionId;assistantAccess=new(true,true);
            SelfActions();LayoutMerc();((ContractRing)tradePrompt!).Activate(1);await fieldWork;
            Check(fieldMenu?.Items.Any(a=>a.Id=="priest_blessing_of_resolve"&&a.Enabled)==true,"staff self support");
            assistantAccess=default;
            await Command("close");OpenPanel("Classes");Press("switch");Press("positive");await Ready();
            Check(key=="hunter"&&ActiveClassKey=="hunter"&&map.ActiveClassPet!=null&&petCard!=null&&tradePrompt==null&&attempts.Count==4&&Journal()!.Pending("hunter")==null,"lost acknowledgement after commit");
            foreach(string support in new[]{"priest","paladin","bard","chloromancer"}){
                key=support;var rows=FieldPolicy.Commands(key,Projection(),null,false,false,0);
                Check(rows.Count==(key=="chloromancer"?1:2)&&rows.All(r=>r.Enabled),support+" support");
            }
            foreach(string petClass in new[]{"warlock","necromancer"}){
                key=petClass;hp=0;var data=Projection();string id=key=="warlock"?"warlock_rebind_demon":"necromancer_reanimate";
                data["availableAbilityIds"]=new JsonArray(id);
                var pet=new PetVisual("actor","Renamed","enemy.wolf.gray",true);
                Check(FieldPolicy.Commands(key,data,pet,true,false,0).Single()==new MapAction(id,FieldPolicy.Caption(id),true),petClass+" recovery");
                data["hunterCompanions"]![1]!["isSelected"]=true;
                Check(!FieldPolicy.Commands(key,data,pet,true,false,0).Single().Enabled,"ambiguous selection");
            }
        }finally{
            CloseTradePrompt();ClosePanel("Classes");ResetFieldActions();
            (api,character,sheet,preview,map.ActiveClassPet,map.Appearance,assistantAccess,interactionNotice,assistantSession,partyState)=before;
            RenderPartyHud();
            map.PetDown=false;map.MagicUntil=0;map.RefreshActorPositions(Environment.TickCount64);
            worldFeedback?.Stop();RefreshPlayerHud();LayoutHud();
            if(!Directory.EnumerateFiles(switchTestDirectory).Any())Directory.Delete(switchTestDirectory);
            switchTestDirectory=null;
            if(running)movementTimer.Start();
        }
    }
}
