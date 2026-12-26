using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace IRLMMO.Desktop;

internal static class SelfTest
{
    // Explicit opt-in native integration test, isolated from any real account entry.
    public static void TestCredentialVault()
    {
        var store = new WindowsCredentialStore(new Uri($"https://credential-self-test-{Guid.NewGuid():N}.invalid"));
        var dummy = new RememberedCredentials("vault-test@example.invalid", "Dummy password ! \u00e9");
        try
        {
            if (store.Read() != null) throw new Exception("Unexpected existing test credential.");
            store.Save(dummy);
            var loaded = store.Read();
            if (loaded?.Email != dummy.Email || loaded.Password != dummy.Password) throw new Exception("Credential Manager round trip failed.");
            store.Forget();
            if (store.Read() != null) throw new Exception("Credential Manager removal failed.");
        }
        finally { store.Forget(); }
    }

    public static async Task RunAsync()
    {
        var tests = new List<string>();
        var panel = UiCatalog.Brush(null,"fill","#F8101D30") as System.Windows.Media.LinearGradientBrush;
        Check(panel is { IsFrozen:true } && panel.GradientStops.Count==3 && panel.GradientStops[1].Color.ToString()=="#F81D2946" &&
            panel.GradientStops[1].Offset==.32,"website panel uses blue highlight and preserves opacity");
        Check(UiCatalog.Brush(null,"stroke","#50718B").ToString()=="#FFC9A360" &&
            UiCatalog.Brush(null,"fill","#B4000000").ToString()=="#B4000000" &&
            UiCatalog.Brush(null,"ink","#EDB253").ToString()=="#FFEDB253" &&
            UiCatalog.Brush(null,"fill","#932F49").ToString()=="#FF932F49","gold trim preserves shades, text and warning fills");
        ClientData.Test(Check);
        await DiscordAuthorization.CheckBrowser(Check);
        await SeasonTests.Run(Check);
        await IndoorPresenceTests.Run(Check);
        var decor=JsonNode.Parse(MediaArchive.Read("furniture/catalog.json")).Rows("entries").ToArray();
        Check(decor.Length>=38&&decor.All(row=>FurnitureArt.Image(row.Str("id")) is { IsFrozen:true }),"permanent furniture art pages decode");
        Check(FurnitureArt.Find("item.home.furniture.woven_rug")==null&&FurnitureArt.Find("item.home.fixture.mailbox")==null,"original rug and fixture art preserved");
        Check(new[]{"simple_chair","simple_table","simple_bed","wardrobe","weapons_rack","jewelry_stand"}.All(key=>
            new[]{0,90,180,270}.Select(angle=>FurnitureArt.Image("item.home.furniture."+key,angle)).Where(image=>image!=null).Distinct().Count()==4),
            "six original furniture designs have four decoded views");
        Check(FurnitureArt.Find("item.home.furniture.simple_bed").Bool("swapAxes"),"bed length follows the pillow");
        foreach(var run in FurnitureArt.Runs("home_shell_expanded_cottage_v1").DistinctBy(r=>r.Angle)){
            foreach(var suffix in new[]{"lights","icicles","garland"}){
                var id="item.home.furniture.frostlight_"+suffix;
                var art=FurnitureArt.Find(id);
                var plane=run.Plane(id);
                var size=run.Size(id,art.Int("width"),art.Int("depth"));
                Check(run.Side==0?plane.IsIdentity:plane.M11==0&&plane.M12*run.Side<0&&plane.M21*run.Side>0&&plane.M22>0&&
                    size.Width<size.Height&&size.Height<=art.Int("width")+1&&run.Plane(id+"_blue")==plane,
                    "Wall string and pick bounds "+suffix+" "+run.Angle);
            }
        }
        Check(FurnitureArt.Find("item.home.furniture.frostlight_lights").Int("liftCm")==115&&
            FurnitureArt.Find("item.home.furniture.rug_runner").Str("rotation")=="rotate","wall height and flat rug rotation");
        Check(FurnitureArt.Facing(new JsonObject{["rotation"]="directional"},-90)==3,"directional furniture wraps negative rotation");
        Check(FurnitureArt.Find("item.home.furniture.frostlight_tree_grand").Str("scope")=="guild","guild scale Frostlight tree available all year");
        Check(new[]{0,5,10,45,75,80,85,119,120}.Select(v=>SceneSun.Darkness(v)).SequenceEqual(new[]{1d,.5,0,0,0,.5,1,1,1}),"Sky transitions match the Android two-hour cycle");
        System.Windows.Media.Color? SkyColor(int minute, MapLighting? sky=null){
            var lightFrame=new System.Windows.Media.DrawingGroup();
            using(var context=lightFrame.Open())SceneSun.Shade(context,new Rect(0,0,200,200),minute,sky);
            if(lightFrame.Children.Count==0)return null;
            var layer=(System.Windows.Media.GeometryDrawing)lightFrame.Children.Single();
            return ((System.Windows.Media.SolidColorBrush)layer.Brush).Color;
        }
        Check(SkyColor(42)==null && SkyColor(100) is {A:140,R:9,G:20,B:66},"Unfiltered day and darker moonlit night");
        Check(SkyColor(5) is {A:70,R:9,G:20,B:66} && Enumerable.Range(0,11).All(m=>SkyColor(m)==SkyColor(85-m)),"Dawn and dusk use identical cool light with no warm layer");
        Check(SkyColor(100,new MapLighting{Mode="Indoor"}) is {A:49} && SkyColor(100,new MapLighting{Night=66}) is {A:87},"Indoor influence and explicit night brightness");
        SceneSun.Bright=true;
        Check(SkyColor(100) is {A:67},"Brighter nights softens the new moonlight");
        SceneSun.Bright=false;
        Check(DungeonMap.OffDuty(new JsonObject{["offDuty"]=new JsonArray("night-herb","watch")}).SetEquals(["night-herb","watch"]),"Off-duty marker strings from the server");
        var dawn=new SkyPhase(1000,1,false);
        var dusk=new SkyPhase(1000,0,true);
        Check(dawn.Moving(30999)&&!dusk.Moving(31000)&&dawn.Minute(16000)==5&&dusk.Minute(16000)==80,"staff 30-second sunrise and sunset");
        Check(dawn.Minute(31000)==10&&dusk.Minute(31000)==85&&dusk.Minute(2131000)==0&&dawn.Minute(3931000)==75&&dawn.Minute(7231000)==10,"cycle continues after staff transition");
        var sceneTest=new System.Windows.Media.DrawingGroup();
        using(var dc=sceneTest.Open()){
            var area=new Rect(0,0,200,200);
            Check(SceneSun.Shade(dc,area,100,new MapLighting{Mode="Fixed"})==0,"Fixed map uses day lamp power");
            SceneSun.Source(dc,new SceneLight{Day=0},new(80,80),16,0,100,area);
            Check(sceneTest.Bounds.IsEmpty,"Day-only suppression keeps lamp off");
        }
        using(var dc=sceneTest.Open())SceneSun.Source(dc,new SceneLight{Motion="Hearth"},new(80,80),16,1,100,new Rect(0,0,200,200));
        Check(sceneTest.Children.Count==11,"Hearth has one light pool and five animated two-tone flames");
        (int Count,byte Alpha,Rect Tip) LightFrame(SceneLight source,int ms) {
            using(var dc=sceneTest.Open())SceneSun.Source(dc,source,new(80,80),48,1,ms,new Rect(0,0,240,240));
            var pool=(System.Windows.Media.GeometryDrawing)sceneTest.Children[0];
            var fill=(System.Windows.Media.RadialGradientBrush)pool.Brush;
            return (sceneTest.Children.Count,fill.GradientStops[0].Color.A,sceneTest.Children.Count>1?sceneTest.Children[1].Bounds:Rect.Empty);
        }
        var candle=System.Text.Json.JsonSerializer.Deserialize<SceneLight>("""{"motion":"Pulse","flicker":"Candle"}""",new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        var originalSteady=SceneSun.Steady;
        SceneSun.Steady=false;
        var glow=LightFrame(candle,100);
        Check(glow.Count==1&&glow.Alpha!=LightFrame(candle,0).Alpha,"Candlelight changes intensity without drawing a flame");
        var visible=LightFrame(candle with {Motion="Flame"},100);
        Check(visible.Count==3&&visible.Alpha==glow.Alpha,"Flame overlay preserves candlelight");
        var fireplace=new SceneLight{Motion="Hearth",Flicker="Steady"};
        var hearth=LightFrame(fireplace,100);
        Check(hearth.Count==11&&hearth.Alpha==LightFrame(fireplace,0).Alpha&&hearth.Tip!=LightFrame(fireplace,0).Tip,"Hearth animation moves over a steady glow");
        Check(hearth.Tip==LightFrame(fireplace with {Flicker="Torch"},100).Tip,"Changing flicker leaves the artwork unchanged");
        Check(new[]{"Steady","Pulse","Candle","Torch","Hearth"}.Select(p=>SceneSun.Variation(p,1.2)).Distinct().Count()==5,"Distinct light flicker profiles");
        Check(LightFrame(new SceneLight{Motion="Flame"},100).Alpha==LightFrame(new SceneLight{Motion="Pulse"},100).Alpha,"Legacy flame keeps its original pulse");
        SceneSun.Steady=true;
        Check(LightFrame(candle,0)==LightFrame(candle,100),"Disable flicker overrides the authored light effect");
        SceneSun.Steady=originalSteady;
        foreach(var setting in new[]{"brightNight","softLight","steadyLight","carryLight","autoLight"}){
            var before=WorldLight.Enabled(setting);WorldLight.Toggle(setting,false);
            Check(WorldLight.Enabled(setting)!=before,"Local lighting preference "+setting);
            WorldLight.Toggle(setting,false);
        }
        var lampLight=new JsonObject{["glow"]="firelight"};
        
        Check(CueMixer.Read("night_crickets").Length==88200 && CueMixer.Read("day_birds").Max()>1000,"Outdoor cues");
        lampLight["nightBrightnessPercent"]=0;
        Check(FurnitureArt.GlowAlpha(lampLight,0,1)==0 && FurnitureArt.GlowAlpha(lampLight,0,.5)==67,"Night and dusk power");
        lampLight.AsObject().Remove("nightBrightnessPercent");
        Check(FurnitureArt.GlowAlpha(lampLight,0)==135,"unmodified furniture keeps original brightness");
        lampLight["brightnessPercent"]=0;
        Check(FurnitureArt.GlowAlpha(lampLight,942)==0,"off suppresses the glow even at peak pulse");
        lampLight["brightnessPercent"]=50;
        Check(FurnitureArt.GlowAlpha(lampLight,0)==67,"half strength matches Android");
        lampLight["brightnessPercent"]=200;
        Check(FurnitureArt.GlowAlpha(lampLight,942)==255,"bright pulse cannot wrap");
        lampLight["glow"]="none";
        Check(FurnitureArt.GlowAlpha(lampLight,0)==0,"brightness alone cannot add a light");
        ActorArchive.Test(Check);
        await UpdaterTests.Run(Check);
        await EventContinuityTests.Run(Check);
        await ClientTrafficTests.Run(Check);
        SessionEndTests.CheckCasts(Check);
        void Check(bool condition, string name) { if (!condition) throw new Exception("FAIL: " + name); tests.Add("PASS: " + name); }
        var origin = new GeoPoint(48.4284, -123.3656);
        var north = new Movement(origin, 500); var diagonal = new Movement(origin, 500);
        Check(north.Advance(1, 0, .1), "W advances north");
        Check(diagonal.Advance(1, 1, .1), "diagonal advances");
        Check(Math.Abs(north.Position.Distance(origin) - diagonal.Position.Distance(origin)) < .001, "diagonal speed normalized");
        var limit = new Movement(origin, 1);
        for (int i = 0; i < 30; i++) limit.Advance(1, 0, .1);
        Check(limit.Position.Distance(origin) <= 1, "live radius respected");
        CheckOutdoorResume(Check,origin);
        var unlimited = new Movement(origin, double.PositiveInfinity);
        for (int i = 0; i < 2000; i++) unlimited.Advance(1, 0, .1);
        Check(unlimited.Position.Distance(origin) > 500, "preview unlimited movement");
        var catalog = new UiCatalog();
        Check(catalog.Baseline.StartsWith("Alpha"), "Android baseline available");
        Check(catalog.Image("Account.editor.json", "valley") != null, "shared login background decoded");
        Check(catalog.Image("Account.editor.json", "compass") != null, "shared logo decoded");
        Check(catalog.Art("inv_copper_ore") != null && catalog.Art("inventory.material.copper_ore") != null, "Android alias and editor item artwork resolve to real icons");
        Check(catalog.Graphic("WorldHud.editor.json","hud_gui_social") != null && catalog.Graphic("WorldHud.editor.json","hud_gui_moderation") != null, "original Android vector HUD artwork is decoded");
        Check(catalog.Art("hud_gui_home") != null && catalog.Art("hud_gui_location") != null, "original Android system and location icons decoded");
        Check(MainWindow.DesktopHudFrame(catalog,"hud_bar",1440,900) is {} hudBar&&hudBar.Width==440&&hudBar.X==500,"desktop action bar remains centered at Android phone scale");
        Check(MainWindow.DesktopHudFrame(catalog,"hud_bar",360,720)?.Width==360,"action bar fits small viewport");
        Check(MainWindow.GoldBalance(JsonNode.Parse("""{"goldBalance":9876543210}"""))==9876543210L&&MainWindow.GoldBalance(JsonNode.Parse("""{"goldBalance":-1}"""))==null,"gold uses exact server integer and rejects invalid balance");
        var invite=SocialApi.Invite("  ab-12 ",null);
        Check(invite.Path=="/api/game/party/invites"&&((JsonNode)invite.Body).Str("targetSocialCode")=="AB-12"&&Guid.TryParse(((JsonNode)invite.Body).Str("clientActionId"),out _),"party invite uses existing Android target and idempotency fields");
        Check(SocialApi.Party("accept","ab/c").Path=="/api/game/party/invites/ab%2Fc/accept"&&SocialApi.FriendRequest("decline","r").Path=="/api/game/social/friend-requests/r/decline","party and friend mutations retain server identifiers");
        var fight=JsonNode.Parse("""{"combatSessionId":"session","stateVersion":10,"status":"active","participants":[{"participantId":"local","participantKind":"character","characterId":"me","team":"players","currentHealth":50,"maximumHealth":100,"formationLine":"front","loadout":{"combatAbilityIds":["a","b","c"],"utilityAbilityIds":["u"],"fallbackAbilityId":"f"}},{"participantId":"e","team":"enemies","currentHealth":25,"maximumHealth":50}]}""")!;
        var player=CombatApi.Player(fight,"me")!;
        var older=fight.DeepClone();older["stateVersion"]=9;
        Check(CombatApi.CanAccept(null,fight,"me")&&!CombatApi.CanAccept(fight,older,"me")&&!CombatApi.CanAccept(null,fight,"wrong"),"combat rejects stale or other-character session snapshots");
        Check(CombatApi.Slots(player).SequenceEqual(new[]{"a","b","c","u","","f","combat_bag","retreat"}),"combat slots use authoritative loadout and Android Bag");
        var attack=JsonNode.Parse("""{"targetRule":"enemy"}""")!;
        var target=CombatApi.Target(fight,player,attack,"e","");
        var action=JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(CombatApi.Action(fight,"a",target,"front")))!;
        Check(action.Str("targetParticipantId")=="e"&&action.Str("abilityId")=="a"&&action.Num("knownStateVersion")==10&&Guid.TryParse(action.Str("clientActionId"),out _),"combat action uses server target, idempotency and current revision");
        Check(CombatApi.Target(fight,player,JsonNode.Parse("""{"targetRule":"self"}"""),"e","")==player,"self-targeted combat ability selects controlled participant");
        var hunterFight=DemoData.CombatHunterSession;var hunterPlayer=CombatApi.Player(hunterFight,"hunter-local")!;var hunterDefs=DemoData.CombatHunterDefinitions;
        JsonNode Ability(string id)=>hunterDefs.Rows("abilities").Single(a=>a.Str("id")==id);
        var birdTarget=CombatApi.Target(hunterFight,hunterPlayer,Ability("hunter_read_the_sign"),"","");
        Check(CombatView.UsesHumanoid(hunterPlayer)&&hunterPlayer.Str("visualAssetKey").Length>0,"combat character with a nonempty visual asset key renders humanoid, not a creature");
        Check(birdTarget.Str("participantId")=="bird"&&CombatApi.Line(hunterPlayer)=="rear"&&CombatApi.RequestedLine(hunterPlayer,birdTarget)=="front","rear-line Hunter attack sends selected front-line enemy formation");
        Check(CombatApi.Target(hunterFight,hunterPlayer,Ability("hunter_tend_companion"),"bird","").Str("participantId")=="wolf"&&CombatApi.RequestedLine(hunterPlayer,CombatApi.OwnedPet(hunterFight,hunterPlayer))=="front","pet commands use owned combat pet and its line");
        Check(CombatApi.Target(hunterFight,hunterPlayer,Ability("hunter_trick_shot"),"bird","").Str("participantId")=="bird","Trick Shot selects a committed interruptible enemy cast");
        Check(CombatApi.EngineLabel(hunterFight,hunterPlayer).StartsWith("Wolf 80%")&&!CombatApi.EngineLabel(hunterFight,hunterPlayer).Contains("0 / 0"),"Hunter engine HUD shows companion health and orders instead of a zero resource pool");
        Check(CombatApi.PetMenu("hunter_pet_commands")&&CombatApi.PetCommands(hunterFight,hunterPlayer,DemoData.HunterAbilities).Contains("hunter_pack_ward"),"Hunter Pet Commands is a local command tray with learned abilities");
        Check(CombatView.ActorLayout(1,666,false)==(170d,208d,0d,18d,false)&&CombatView.ActorLayout(5,666,true).Compact,"combat native Android actor row placement and compact packing");
        Check(CombatView.EffectBounds(false,true,160,124,false)==new Rect(0,1,20,123)
            &&CombatView.EffectBounds(false,false,190,208,false)==new Rect(0,86,30,122)
            &&CombatView.EffectBounds(true,true,190,124,false)==new Rect(160,2,28,122),
            "compact statuses align to the nameplate, full and enemy rows have independent anchors");
        Check(CombatView.EffectBounds(false,true,160,144,true).Bottom==94,
            "companion is clear of the compact effect stack");
        Check(CombatApi.CooldownRemaining(hunterPlayer,"hunter_take_the_gap",DateTimeOffset.UtcNow)>0&&catalog.EffectGraphic("opening_exposed")!=null,"server cooldown and original Android combat status icon");
        var time=DateTimeOffset.Parse("2026-12-16T12:00:00Z");var clockTest=new CombatClock();var serverTime=new JsonObject{["serverTimeUtc"]=time.ToString("O")};clockTest.Observe(serverTime);
        Check(Math.Abs((clockTest.Now-time).TotalSeconds)<1,"combat clock follows authoritative server timestamp instead of Windows clock");
        clockTest.Observe(new JsonObject{["serverTimeUtc"]=time.AddSeconds(-30).ToString("O")});Check(clockTest.Now>=time,"late older clock observation cannot rewind the combat timer");
        var timingFight=DemoData.CombatHunterSession;var timingPlayer=CombatApi.Player(timingFight,"hunter-local")!;var cds=new JsonObject{["combat_global"]=time.AddSeconds(1).ToString("O"),["hunter_take_the_gap"]=time.AddSeconds(8).ToString("O")};timingPlayer["cooldowns"]=cds;
        var gcd=CombatTiming.Cooldown(timingPlayer,Ability("hunter_read_the_sign"),hunterDefs,null,time);var own=CombatTiming.Cooldown(timingPlayer,Ability("hunter_take_the_gap"),hunterDefs,null,time);
        Check(gcd.IsGlobal&&gcd.Remaining==1&&gcd.Total==1.5&&own.Ability==8&&own.Total==12&&!own.IsGlobal,"Android GCD sweep uses its 1.5 second total; ability sweep uses its own longer total");
        Check(CombatTiming.Cooldown(timingPlayer,Ability("hunter_pet_commands"),hunterDefs,null,time).Remaining==0,"pet menu is exempt from global cooldown");
        timingFight.Rows("statusEffects").First()["expiresAt"]=time.AddSeconds(6).ToString("O");
        timingFight.Rows("actions").First()["resolvesAt"]=time.AddSeconds(3).ToString("O");
        Check(!CombatTiming.Cue(timingFight,timingPlayer,Ability("hunter_take_the_gap"),hunterDefs,"bird",time).Recommended,"Opening recommendation accounts for the ability's cooldown and impact deadline");
        cds.Remove("hunter_take_the_gap");var gapCue=CombatTiming.Cue(timingFight,timingPlayer,Ability("hunter_take_the_gap"),hunterDefs,"bird",time);
        Check(gapCue.Recommended&&gapCue.Mark=="USE"&&gapCue.Window==6,"Hunter Opening recommendation and USE badge reflect a valid impact window");
        var trickCue=CombatTiming.Cue(timingFight,timingPlayer,Ability("hunter_trick_shot"),hunterDefs,"bird",time);Check(trickCue.Recommended&&trickCue.Mark=="CAST"&&trickCue.Window==3,"interrupt cue projects the correct cast deadline");
        timingPlayer["readyAt"]=time.AddSeconds(4).ToString("O");Check(CombatTiming.Cue(timingFight,timingPlayer,Ability("hunter_trick_shot"),hunterDefs,"bird",time).Blocked,"interrupt is not recommended if server recovery means it would land too late");
        cds.Remove("combat_global");Check(CombatTiming.CanSubmit(timingFight,timingPlayer,Ability("hunter_loose_arrow"),hunterDefs,null,"bird",time),"ordinary action may queue during recovery after GCD expires like Android");
        timingPlayer["queuedAction"]=new JsonObject{["abilityId"]="hunter_loose_arrow"};Check(!CombatTiming.CanSubmit(timingFight,timingPlayer,Ability("hunter_loose_arrow"),hunterDefs,null,"bird",time),"occupied server action queue blocks submission");timingPlayer["queuedAction"]=new JsonObject();
        ((JsonArray)timingFight["statusEffects"]!).Add(new JsonObject{["targetParticipantId"]="local",["effectDefinitionId"]="enemy_stun",["expiresAt"]=time.AddSeconds(2).ToString("O")});Check(!CombatTiming.CanAct(timingFight,timingPlayer,time)&&CombatTiming.CanAct(timingFight,timingPlayer,time.AddSeconds(2)),"stun gate uses authoritative effect expiry");
        Check(Enumerable.Range(0,7).All(i=>CombatView.HotkeySlot(Key.D1+i)==i&&CombatView.HotkeySlot(Key.NumPad1+i)==i),"combat 1–7 map left-to-right on both keyboards");
        Check(new[]{Key.D8,Key.NumPad8,Key.D0,Key.Escape,Key.Enter,Key.Space}.All(key=>CombatView.HotkeySlot(key)==-1),"retreat has no combat keyboard shortcut");
        var pressedSlots=new List<int>();
        using(var view=new CombatView(catalog,"hunter-local",hunterDefs,_=>{},pressedSlots.Add,()=>{},()=>SpineAvatar.PreviewAppearance,_=>{})){
            var hotkeyFight=DemoData.CombatHunterSession;
            var hotkeyPlayer=CombatApi.Player(hotkeyFight,"hunter-local")!;
            hotkeyPlayer.At("loadout")!["consumableInventoryItemId"]="test-potion";
            hotkeyPlayer.At("cooldowns")!["hunter_take_the_gap"]=DateTimeOffset.UtcNow.AddMinutes(1).ToString("O");
            view.Update(hotkeyFight,"bird","","",true,false);
            Check(view.TryUseHotkey(0)&&view.TryUseHotkey(2)&&view.TryUseHotkey(3)&&view.TryUseHotkey(4)&&view.TryUseHotkey(5)&&view.TryUseHotkey(6)&&pressedSlots.SequenceEqual(new[]{0,2,3,4,5,6}),"hotkeys dispatch the existing combat ability, utility, fallback and consumable slots");
            Check(!view.TryUseHotkey(1)&&!view.TryUseHotkey(7),"cooling-down ability and retreat cannot be hotkey-activated");
            view.ConfirmRetreat(()=>throw new InvalidOperationException("Unexpected retreat"));
            Check(!view.TryUseHotkey(0),"combat hotkeys are blocked by retreat confirmation");view.ConfirmRetreat(()=>{});
            view.Update(hotkeyFight,"bird","","",true,true);
            Check(!view.TryUseHotkey(0),"combat hotkeys are blocked while submitting a command");
            hotkeyPlayer.At("loadout")!["consumableInventoryItemId"]="";view.Update(hotkeyFight,"bird","","",true,false);
            Check(view.TryUseHotkey(6),"Bag opens even without any assigned consumable");
            hotkeyFight["status"]="victory";view.Update(hotkeyFight,"bird","","",true,false);
            Check(!view.TryUseHotkey(0),"combat hotkeys are blocked after combat ends");
        }
        var creature=new WorldActor("Bear",origin.Offset(1,1),"creature","bear",Creature:new(true,12,"session",true));
        Check(CreatureSprites.CreatureLabel(creature with {Level=14}).EndsWith("Lv 14"),"world creature nameplate displays the server level");
        var creatureMeta=CreatureActorInfo.Parse(JsonNode.Parse("""{"disposition":"hostile","lifeState":"defeated","healthPercent":36,"mapAnimationState":"death"}""")!);
        Check(creatureMeta.Disposition=="hostile"&&creatureMeta.HealthRatio==.36&&!creatureMeta.CanFight(creature,origin),"defeated creature health and disposition are mapped and combat gated");
        var ghostNow=DateTimeOffset.UtcNow;
        var guide=new JsonObject{["callAvailableAt"]=ghostNow.AddMinutes(4).ToString("O")};
        Check(Veilkeeper.Remaining(ghostNow,ghostNow.AddMilliseconds(1))=="0:01"&&Veilkeeper.Remaining(ghostNow,ghostNow.AddMinutes(4))=="4:00","Android free call clock rounds up to seconds");
        Check(!Veilkeeper.CanCall(guide,ghostNow.AddSeconds(239))&&Veilkeeper.CanCall(guide,ghostNow.AddSeconds(240)),"free call honors exact server availability");
        Check(Veilkeeper.Path("a/b","return-to-life")=="/api/game/veilkeepers/a%2Fb/return-to-life","encode server Veilkeeper IDs");
        Check(Veilkeeper.Ghost(new JsonObject{["lifeState"]="ghost"})&&Veilkeeper.Ghost(new JsonObject{["worldState"]="ghost"}),"ghost detection accepts either server state");
        CombatParityTests.Run(Check,catalog);
        CombatLootTests.Run(Check,catalog);
        MainWindow.CheckSocialContracts(Check);MainWindow.CheckExpansionContracts(Check);MainWindow.CheckInstanceContracts(Check);
        Check(DiscordNative.VerifyExports(),"Discord Windows x64 SDK provides every required native entry point");
        Check(DiscordNative.CheckActivity(DiscordPresence.Lines["WORLD"][0]),"Windows SDK local activity round trip without a Discord session");
        await PresentationTests.RunAsync(Check,catalog);
        Check(ActorRadialMenu.Actions(creature,origin).Any(a=>a.Id=="assist"&&a.Enabled)&&!ActorRadialMenu.Actions(creature,origin.Offset(100,100)).Any(a=>a.Id=="assist"&&a.Enabled),"assist availability and range are gated");
        Check(catalog.Node("WorldHud.editor.json","hud_sky")?.Str("binding")=="hud.sky","Sky icon editor binding");
        var radarNode=catalog.Node("WorldHud.editor.json","hud_radar")!;
        Check(UiCatalog.Frame(radarNode,1440,900,"Landscape")?.Width==146 && UiCatalog.Frame(radarNode,412,892,"Phone")?.Width==176,"Android responsive HUD rules are applied, not base-only geometry");
        var desktopRadar=MainWindow.DesktopHudFrame(catalog,"hud_radar",1440,900)!.Value;
        var desktopTracker=MainWindow.DesktopHudFrame(catalog,"hud_tracker",1440,900)!.Value;
        Check(desktopRadar.Width==146&&desktopRadar.Height==146&&desktopTracker.Top>=desktopRadar.Bottom&&desktopTracker.Right==desktopRadar.Right,"desktop radar is square at the editor width and the tracker follows below");
        Check(UiCatalog.Frame(radarNode,1440,900,"Landscape")?.Height==95&&Math.Abs(RadarView.PlotRadius(144,144)*2-140)<.01,"radar fills the enlarged frame without rewriting Android layout or wasting padding");
        foreach(var (w,h) in new[]{(1024d,640d),(412d,892d),(350d,650d),(900d,1200d)}){
            var rd=MainWindow.DesktopHudFrame(catalog,"hud_radar",w,h)!.Value;var tr=MainWindow.DesktopHudFrame(catalog,"hud_tracker",w,h)!.Value;
            Check(rd.Width==rd.Height&&tr.Top>=rd.Bottom&&tr.Bottom<=h,"responsive square radar and tracker fit "+w+" x "+h);
        }
        var bag=catalog.Node("Inventory.editor.json","bagFrame")!;
        Check(UiCatalog.Frame(bag,440,840,"Phone") is {Width:416,Height:784},"popup frame is resolved directly from the phone editor layout");
        var frame = catalog.Node("WorldHud.editor.json", "hud_player");
        Check(frame != null && UiCatalog.Bounds(frame, 1600, 900).Width > 0, "editor HUD player geometry");
        Check(catalog.Node("Inventory.editor.json", "bagFrame") != null && catalog.Node("Quests.editor.json", "questFrame") != null, "shared panel definitions");
        var (handler, calls) = (new FakeHandler(), new List<string>());
        var recoveryIds=new HashSet<Guid>();
        handler.Handle = async req =>
        {
            calls.Add(req.Method + " " + req.RequestUri!.AbsolutePath);
            var request = req.Content == null ? null : JsonNode.Parse(await req.Content.ReadAsStringAsync());
            if (req.RequestUri.AbsolutePath == "/api/auth/login")
            {
                Check(request.Str("deviceName") == "IRLMMO Windows" && request.At("deviceId") != null, "desktop login payload");
                return Json("""{"requiresMfa":true,"challengeToken":"challenge"}""");
            }
            if (req.RequestUri.AbsolutePath == "/api/auth/login/mfa")
            {
                Check(request.Str("challengeToken") == "challenge" && request.At("mobileStaffLaunchKey") == null, "MFA does not claim mobile staff launch");
                return Json("""{"accessToken":"test-token","refreshToken":"test-refresh","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""");
            }
            if(req.RequestUri.AbsolutePath=="/api/game/world/cells/ghost-test/npcs")return Json("{}");
            if(req.RequestUri.AbsolutePath=="/api/game/world/cells/ghost-test/creatures")return Json("""{"worldState":{"lifeState":"ghost","worldState":"ghost"}}""");
            if(req.RequestUri.AbsolutePath is "/api/game/chat/messages" or "/api/game/chat/tell/messages" or "/api/game/party/chat"){
                Check(req.Method==HttpMethod.Post&&req.Headers.Authorization?.Parameter=="test-token"&&Guid.TryParse(request.Str("clientMessageId"),out _)&&request.Str("text")=="hello","authenticated "+req.RequestUri.AbsolutePath);
                Check(req.RequestUri.AbsolutePath switch{"/api/game/chat/tell/messages"=>request.Str("targetCharacterId")=="friend"&&request.At("channel")==null,"/api/game/chat/messages"=>request.Str("channel")=="local",_=>request is JsonObject body&&body.Count==2},"chat recipient isolation");
                return Json("{}");
            }
            if(req.RequestUri.AbsolutePath.StartsWith("/api/game/veilkeepers/")||req.RequestUri.AbsolutePath.StartsWith("/api/game/revival/")){
                bool lantern=req.RequestUri.AbsolutePath.EndsWith("/lantern");
                Check(req.Method==HttpMethod.Post&&req.Headers.Authorization?.Parameter=="test-token"&&request is JsonObject obj&&obj.Count==(req.RequestUri.AbsolutePath.EndsWith("classmate")?2:1)&&(!req.RequestUri.AbsolutePath.EndsWith("classmate")||request.Str("method")=="class_ability")&&
                    (lantern?request.Str("action")=="turn_in":Guid.TryParse(request.Str("clientActionId"),out var guid)&&recoveryIds.Add(guid)),
                    "authenticated recovery body for "+req.RequestUri.AbsolutePath);
                return Json("{}");
            }
            if (req.RequestUri.AbsolutePath == "/api/game/characters")
            {
                Check(req.Headers.Authorization?.Parameter == "test-token", "authenticated roster request");
                return Json("""{"characters":[{"characterId":"test","name":"Test"}]}""");
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
        };
        using var api = new GameApi("https://test.invalid", handler, "test-device");
        Check((await api.LoginAsync("test@example.invalid", "test-password")).Bool("requiresMfa"), "MFA challenge parsed");
        await api.CompleteMfaAsync("challenge", "123456");
        Check((await api.GetAsync("/api/game/characters")).Rows("characters").Count() == 1, "character roster parsed");
        try { api.Resolve("//example.invalid/path"); throw new Exception("Cross-origin request accepted"); } catch (ArgumentException) { tests.Add("PASS: cross-origin API path blocked"); }
        var result = await UpdateCheck.CheckAsync(api, new("https://test.invalid", "/desktop/manifest.json", false), new Progress<string>(), default);
        Check(result.AllowLogin, "missing development manifest permits testing");
        result = await UpdateCheck.CheckAsync(api, new("https://test.invalid", "/desktop/manifest.json", true), new Progress<string>(), default);
        Check(!result.AllowLogin, "required release manifest fails closed");
        await using(var ghostWorld=new WorldConnection(api,"test")){
            await ghostWorld.ActorsAsync("ghost-test",default);
            Check(ghostWorld.MovementBlock==null&&Veilkeeper.Ghost(ghostWorld.WorldStatus),"ghosts can walk to a Veilkeeper after defeat");
        }
        foreach(var (recoveryAction,path) in new[]{("call","veilkeepers/call"),("self","revival/self"),("return","veilkeepers/keeper/return-to-life"),
            ("accept","revival/offers/keeper/accept"),("decline","revival/offers/keeper/decline"),("cancel","revival/offers/keeper/cancel")}){
            await RecoveryApi.ActAsync(api,recoveryAction,"keeper",default);
            Check(calls.Last()=="POST /api/game/"+path,"recovery route "+recoveryAction);
        }
        await RecoveryApi.ActAsync(api,"class_offer","classmate",default);
        Check(calls.Last()=="POST /api/game/revival/offer/classmate","class revival uses selected ghost");
        await RecoveryApi.ActAsync(api,"lantern_offer","visitor",default);
        Check(calls.Last()=="POST /api/game/revival/offer/visitor","shard revival uses selected ghost");
        foreach(var (key,path) in new[]{("local","chat/messages"),("party","party/chat"),("tell","chat/tell/messages")}){
            await ChatPost.Parse("hello",key,new("Friend",Character:"friend"),null).Send(api,default);
            Check(calls.Last()=="POST /api/game/"+path,"chat endpoint for "+key);
        }
        await RecoveryApi.LanternAsync(api,"guide","turn_in",default);
        Check(calls.Last()=="POST /api/game/veilkeepers/guide/lantern","Lantern turn-in uses the selected Veilkeeper");
        await LoginUiAsync(Check);
        await RememberedSignInAsync(Check);
        await QuestApiAsync(Check);
        CheckCameraAndLayout(Check, catalog);
        await MapAndAvatarAsync(Check,catalog);
        await MixedCreatureRenderingAsync(Check,catalog);
        await MapDeathPlaybackAsync(Check,catalog);
        await MapResponsivenessAsync(Check,catalog);
        await NearbyAndVillageAsync(Check,catalog);
        await ActorInteractionsAsync(Check,catalog);
        await VillageNpcInteractionsAsync(Check,catalog);
        await DenseVillageActorsAsync(Check,catalog);
        var inv=DemoData.For("Inventory");var tonic=inv.Rows("entries").First();var ore=inv.Rows("entries").ElementAt(1);
        JsonNode Body(GameplayRequest request)=>System.Text.Json.JsonSerializer.SerializeToNode(request.Body)!;
        var move=GameplayActions.Move(inv,ore,9);var moveBody=Body(move);
        Check(move.Path=="/api/game/world/inventory/move"&&moveBody.Int("expectedSourceSlot")==1&&moveBody.Int("destinationSlot")==9&&moveBody.Int("expectedLayoutRevision")==1&&Guid.TryParse(moveBody.Str("clientActionId"),out _),"inventory move uses original server slot, layout version and unique action identity");
        Check(GameplayActions.CanDiscard(tonic)&&Body(GameplayActions.Discard(inv,tonic)).Str("confirmationLevel")=="standard","ordinary discard carries exact versioned standard confirmation");
        var rare=ore.DeepClone();rare["rarity"]="rare";Check(GameplayActions.StrongDiscard(rare)&&Body(GameplayActions.Discard(inv,rare)).Str("confirmationLevel")=="strong","rare discard uses strong server confirmation");rare["reservedQuantity"]=1;Check(!GameplayActions.CanDiscard(rare),"reserved items cannot be discarded");
        Check(GameplayActions.Consumable(tonic)&&GameplayActions.Use(tonic,false).Path.EndsWith("/consumables/use")&&Body(GameplayActions.Use(tonic,false)).Int("expectedInventoryItemRowVersion")==1,"consumables use Android versioned request");
        var expansionItem=ore.DeepClone();expansionItem["itemType"]="inventory_expansion";Check(Body(GameplayActions.InstallBag(inv,expansionItem,2)).Int("expansionSlot")==2&&GameplayActions.InstallBag(inv,expansionItem,2).ResultEnvelope=="expansion","bag installation preserves expansion slot and response envelope");
        var catalogue=JsonNode.Parse("""{"goldRowVersion":11,"inventory":{"rowVersion":22,"contentRevision":33}}""")!;var offer=JsonNode.Parse("""{"offerKey":"test","offerVersionToken":"token","maximumPurchaseQuantity":5}""")!;var purchase=GameplayActions.Trade("/api/game/npcs/demo/merchant",catalogue,offer,2,false);Check(purchase.Path.EndsWith("/merchant/purchase")&&Body(purchase).Int("expectedInventoryRowVersion")==22&&Body(purchase).Int("expectedGoldRowVersion")==11&&Body(purchase).Int("quantity")==2,"NPC purchase uses merchant catalogue row version rather than content revision");
        var sale=JsonNode.Parse("""{"inventoryItemId":"ore","eligibleQuantity":4,"sellVersionToken":"sale-token","itemRowVersion":6}""")!;Check(Body(GameplayActions.Trade("/api/game/npcs/demo/merchant",catalogue,sale,3,true)).Int("sellQuantity")==3&&Body(GameplayActions.Trade("/api/game/npcs/demo/merchant",catalogue,sale,3,true)).Int("expectedItemRowVersion")==6,"NPC sale includes expected item, Gold, inventory and offer versions");
        Check(GameplayActions.Train("npc id",JsonNode.Parse("""{"recipeDefinitionId":"iron bar"}""")!).Path=="/api/game/npcs/npc%20id/recipes/iron%20bar/train","recipe training uses exact encoded Android route");
        var talent=DemoData.For("Talents");var node=talent.Rows("trees").First().Rows("nodes").First();Check(Body(GameplayActions.Talent(talent,"allocate",node)).Str("talentNodeId")==node.Str("id")&&Body(GameplayActions.Talent(talent,"reset",null)).At("talentNodeId")==null,"talent spend and reset preserve revision and omit unnecessary target");
        var skills=DemoData.For("Abilities");var strike=skills.Rows("abilities").First();var utility=skills.Rows("abilities").Last();Check(GameplayActions.AcceptAbility(skills,strike,1)&&!GameplayActions.AcceptAbility(skills,strike,3)&&!GameplayActions.AcceptAbility(skills,utility,4)&&GameplayActions.AcceptAbility(skills,utility,3),"ability slot eligibility matches Android and disallows sparse utility placement");
        var swap=GameplayActions.AssignAbility(skills,strike,1);Check(swap.Method==HttpMethod.Put&&Body(swap).Int("knownVersion")==1&&GameplayActions.Strings(Body(swap),"combatAbilityIds").SequenceEqual(new[]{"training_guard","training_strike","training_third"}),"combat drag preserves complete loadout and swaps existing abilities");
        Check(GameplayActions.Strings(Body(GameplayActions.AssignAbility(skills,utility,3)),"utilityAbilityIds").SequenceEqual(new[]{"training_utility"}),"utility drag preserves compact authoritative list");
        var classChange=GameplayActions.SwitchClass(DemoData.Character.Rows("classes").Last());Check(classChange.Path=="/api/game/classes/switch"&&Body(classChange).Str("targetClassId")=="mage","class switch uses original class id and versioned operation identity");
        bool rejected=false;try{GameplayActions.CheckResult(JsonNode.Parse("""{"sale":{"success":false,"message":"Stale offer"}}""")!,"sale");}catch(InvalidOperationException){rejected=true;}Check(rejected,"server rejection does not appear as a successful transaction");
        var middleDrag=DragGhost.PositionFor(new Point(200,100),new Size(1440,900));
        Check(middleDrag==new Point(214,114),"drag icon follows the pointer without covering the Windows drop cursor");
        var edgeDrag=DragGhost.PositionFor(new Point(1435,895),new Size(1440,900));
        Check(edgeDrag.X+DragGhost.IconSize<=1435&&edgeDrag.Y+DragGhost.IconSize<=895,"drag icon flips to stay visible at bottom-right edge");
        Check(DragGhost.PositionFor(new Point(1,1),new Size(30,30))==new Point(0,0),"drag icon stays clamped in very small viewports");
        var hunterGear=JsonNode.Parse("""{"inventoryItemId":"bow-1","allowedClassNames":["Hunter"],"allowedClassIds":["hunter"],"minimumClassLevel":25,"rarity":"rare","itemType":"weapon","weaponHandedness":"two_hand","canEquipForCurrentClass":false,"equipmentRestrictionMessage":"Requires Hunter level 25."}""")!;
        Check(EquipmentRequirements.Summary(hunterGear)=="Hunter • Level 25"&&EquipmentRequirements.Metadata(hunterGear)=="Rare Weapon • Two-handed","gear comparison shows original required class and level plus weapon metadata, not rarity in place of class");
        Check(EquipmentRequirements.Restricted(hunterGear)&&EquipmentRequirements.Status(hunterGear)=="Requires Hunter level 25.","server-reported equipment restriction is preserved");
        var restrictedClassIds=JsonNode.Parse("""{"allowedClassIds":["dark_knight","class.warrior"],"minimumClassLevel":10}""")!;
        Check(EquipmentRequirements.Summary(restrictedClassIds)=="Dark Knight, Warrior • Level 10","class IDs are humanized when the server omits display names");
        var exactItem=JsonNode.Parse("""{"inventoryItemId":"bow-1"}""")!;var mismatchedItem=JsonNode.Parse("""{"inventoryItemId":"unrelated-item"}""")!;
        Check(EquipmentRequirements.Summary(exactItem,hunterGear)=="Hunter • Level 25"&&EquipmentRequirements.Classes(mismatchedItem,hunterGear)=="Class not specified","requirements fall back only to the matching inventory item, never unrelated data");
        Check(EquipmentRequirements.Classes(JsonNode.Parse("""{"allowedClassNames":[],"allowedClassIds":[]}""")!)=="All classes","explicitly unrestricted equipment shows all classes");
        // Exercise the actual imported Text nodes, not desktop-specific copies.
        const string inventoryDoc="Inventory.editor.json";
        var discardIds=new[]{"discard","gearCompareButton0","petCompareButton0","ringCompare0Button0","ringCompare1Button0","discardPromptButton1","permanentPromptButton1"};
        var discardUi=new SharedUi(catalog,inventoryDoc,"Phone");int discardClicks=0;
        foreach(var id in discardIds)discardUi.Actions[id]=()=>discardClicks++;
        bool HasDiscardImage(Button b)=>b.Content is Grid grid&&grid.Children.OfType<Image>().Any(i=>Equals(i.Tag,"discard.icon")&&i.Source is System.Windows.Media.Imaging.CroppedBitmap crop&&crop.PixelWidth==576&&crop.PixelHeight==576);
        var discardButtons=discardIds.Select(id=>(Button)discardUi.Render(id,150,44)).ToArray();
        Check(discardButtons.All(HasDiscardImage),"all seven editor discard actions render the original cropped Android trash graphic");
        discardButtons[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,discardButtons[0]));
        Check(discardClicks==1,"trash graphic preserves original discard action");
        discardUi.Controls["discard"]=new Button{Content="Discard",IsEnabled=false};var blockedDiscard=(Button)discardUi.Render("discard",150,44);
        Check(!blockedDiscard.IsEnabled&&HasDiscardImage(blockedDiscard),"disabled discard retains trash artwork without enabling discard");
        discardUi.Actions["discardPromptButton0"]=()=>{};
        Check(!HasDiscardImage((Button)discardUi.Render("discardPromptButton0",150,44)),"cancel button does not gain discard artwork");
        var hunter=DemoData.HunterAbilities;var hunterCards=AbilityPresentation.Cards(hunter,0);var sign=hunterCards.First();
        Check(hunterCards.Select(a=>a.Str("id")).Take(3).SequenceEqual(new[]{"hunter_read_the_sign","hunter_snareline","hunter_take_the_gap"}),"ability cards match Android category, unlock level and name ordering");
        Check(AbilityPresentation.Badge(hunter,sign)=="Combat 1"&&AbilityPresentation.Badge(hunter,hunterCards[1])=="Combat 3"&&AbilityPresentation.Badge(hunter,hunterCards[4])=="Locked","ability badges use authoritative loadout positions instead of raw slot keys");
        Check(AbilityPresentation.Cards(hunter,1).Length==7&&AbilityPresentation.Cards(hunter,2).Single().Str("id")=="hunter_scattershot","learned and locked filters use server flags");
        Check(AbilityPresentation.Info(sign)=="Combat • Free"&&AbilityPresentation.Info(hunterCards[1])=="Combat • 15 Focus"&&AbilityPresentation.Cooldown(sign)=="11s","ability cards show Android resource cost and cooldown");
        Check(Enumerable.Range(0,8).All(i=>AbilityPresentation.SlotIcon(catalog,hunter,i)!=null)&&hunterCards.All(a=>AbilityPresentation.Icon(catalog,a)!=null),"Hunter ability cards and all eight bar icons resolve actual Android art");
        Check(ReferenceEquals(catalog.AbilityGraphic("", "hunter_read_the_sign"),catalog.AbilityGraphic("ability_hunter_read_the_sign"))&&ReferenceEquals(catalog.AbilityGraphic("invalid_server_alias","hunter_snareline"),catalog.AbilityGraphic("ability_hunter_snareline")),"missing or stale icon keys resolve through Android ability ID mappings");
        Check(catalog.AbilityGraphic("@drawable/ability_art_hunter_pin_the_trail")!=null&&catalog.AbilityButtonLabel(sign)=="Sign"&&catalog.AbilityButtonLabel(AbilityPresentation.AtSlot(hunter,5))=="Loose","raw drawable keys and Android abbreviated action bar labels");
        Check(AbilityPresentation.Description(sign).Contains("Bonus with active companion")&&AbilityPresentation.Unlock(sign)=="Starting ability","ability details retain server conditional effect and acquisition source");
        var window = new MainWindow(null, testCredentials: new MemoryCredentialStore());
        Check(window.Icon is System.Windows.Media.Imaging.BitmapFrame { Decoder: { } icons } &&
            new[] {16,20,24,32,40,48,64,96,128,256}.All(n=>icons.Frames.Any(f=>f.PixelWidth==n && f.PixelHeight==n)),
            "Windows compass icon covers taskbar, title bar and Explorer sizes");
        MainWindow.CheckStrokes(catalog,Check);
        UiAudit.Start();
        await window.RenderSmokeAsync(AppContext.BaseDirectory);
        UiAudit.Finish(Check);
        Check(new[]{"character-menu","social-menu","ghost","keeper","lantern","revival","grace"}.All(n=>File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-"+n+".png"))),"HUD toggles and ghost recovery screens rendered");
        Check(new[]{"smoke-item-drag.png","smoke-item-drag-edge.png"}.All(n=>File.Exists(Path.Combine(AppContext.BaseDirectory,n))),"actual mini item drag visual renders, follows pointer, does not steal input and cleans up");
        Check(File.Exists(Path.Combine(AppContext.BaseDirectory, "smoke-inventory.png")), "actual WPF login, map, inventory and compact layouts rendered");
        Check(new[]{"character","talents","abilities","settings"}.All(name=>File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-"+name+".png"))),"shared character, skills and settings screens rendered");
        Check(File.Exists(Path.Combine(AppContext.BaseDirectory, "smoke-quest-detail.png")), "quest list, preview tracking and details rendered");
        Check(File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-radial.png"))&&File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-npc.png")),"native world radial and shared NPC dialogue rendered");
        Check(new[]{"vendor","trade","trainer","item-detail","discard","talent-detail","ability-detail","class-list","equipped-item","gear-compare","professions"}.All(n=>File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-"+n+".png"))),"original gameplay transaction and item/skill detail editor screens rendered");
        Check(new[]{"yard","interior","expanded-yard","expanded-interior","owner","visitor","storage","wardrobe","weapons_rack","jewelry_stand","mail","edit","staged","access","plans","mail-detail","storage-stale","recipes","merchant","switch"}.All(n=>File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-home-"+n+".png"))),"Owner, guest, mailbox, services and housing editor render from local fixtures");
            Check(new[]{"player-radial","channel-menu","trade","discord","voice","speakers","tavern","tavern-location","tavern-voice","tavern-board","tavern-merc","merrick","bank-quantity","bank-inspect","hall-front_yard","hall-interior","hall-commons","hall-gallery","hall-sun","hall-moon","hall-treasury","bank-items","bank-gold","bank-donors","bank-access","bank-log"}.All(n=>File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-"+n+".png"))),"player radial, channel picker, trade, Discord and full-screen Tavern, Guild Hall and bank screens render with fixtures");
        Check(new[]{"chat","chat-filter","chat-full","party-travel","social-notice","safety","find-player","player-actions","report","guild-join","guild-create","guild-overview","guild-roster","guild-perks","guild-management","guild-member","guild-message"}.All(n=>File.Exists(Path.Combine(AppContext.BaseDirectory,"smoke-"+n+".png"))),"social, chat and guild screens render with fixtures");
        Check(new[]{"smoke-social-party.png","smoke-social-invites.png","smoke-social-friends.png","smoke-combat.png","smoke-combat-retreat.png","smoke-combat-result.png"}.All(n=>File.Exists(Path.Combine(AppContext.BaseDirectory,n))),"shared social and combat screens, retreat prompt and terminal result render");
        File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "self-test.txt"), tests.Append($"All {tests.Count} tests passed."));
    }

    private static async Task RememberedSignInAsync(Action<bool, string> check)
    {
        static IEnumerable<DependencyObject> Nodes(DependencyObject element)
        {
            yield return element;
            foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
                foreach (var descendant in Nodes(child)) yield return descendant;
        }
        static T Named<T>(MainWindow window, string name) where T : FrameworkElement => Nodes(window).OfType<T>().Single(x => x.Name == name);
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        static bool Home(MainWindow window) => Nodes(window).OfType<TextBlock>().Any(t => t.Text == "Welcome back, Remembered test");
        static async Task WaitUntil(Func<bool> done)
        { for (int i = 0; i < 100 && !done(); i++) await Task.Delay(10); if (!done()) throw new Exception("Timed out waiting for sign-in UI."); }

        var vault = new MemoryCredentialStore();
        const string email = "remember@example.invalid", password = "mock-password!";
        const string session = """{"accessToken":"token","refreshToken":"refresh","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""";
        int loginCount = 0, mfaCount = 0, rosterCount = 0, logoutCount = 0;
        bool requireMfa = true, expiredMfa = false, rejectLogin = false, offline = false, selectedHero=false;
        FakeHandler Handler() => new() { Handle = async req =>
        {
            switch (req.RequestUri!.AbsolutePath)
            {
                case "/desktop/manifest.json": return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
                case "/api/auth/login":
                    loginCount++;
                    var login = JsonNode.Parse(await req.Content!.ReadAsStringAsync());
                    check(login.Str("email") == email && login.Str("password") == password, "remembered login uses existing server credentials and endpoint");
                    if (offline) throw new HttpRequestException(HttpRequestError.NameResolutionError, "Network unavailable");
                    if (rejectLogin) return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}") };
                    if (expiredMfa) return Json("""{"requiresMfa":true,"challengeToken":"old","expiresAt":"2000-01-01T00:00:00Z"}""");
                    return Json(requireMfa ? """{"requiresMfa":true,"challengeToken":"server-challenge"}""" : session);
                case "/api/auth/login/mfa":
                    mfaCount++;
                    var mfa = JsonNode.Parse(await req.Content!.ReadAsStringAsync());
                    check(mfa.Str("challengeToken") == "server-challenge" && mfa.At("mobileStaffLaunchKey") == null, "MFA submitted only with fresh server challenge");
                    if (mfa.Str("code") != "123456") return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("""{"message":"Invalid code"}""") };
                    return Json(session);
                case "/api/auth/me": return Json(selectedHero
                    ? """{"emailConfirmed":true,"displayName":"Remembered test","selectedCharacterId":"test"}"""
                    : """{"emailConfirmed":true,"displayName":"Remembered test"}""");
                case "/api/game/characters": rosterCount++;return Json(selectedHero
                    ? """{"characters":[{"characterId":"test","name":"Test adventurer","isSelected":true}]}"""
                    : """{"characters":[{"characterId":"test","name":"Test adventurer"}]}""");
                case "/api/game/characters/test/select":
                    check(req.Method==HttpMethod.Post,"character selection uses the authenticated select operation");
                    selectedHero=true;return Json("{}");
                case "/api/auth/logout": logoutCount++; return Json("{}");
                default: throw new Exception("Unexpected mock request: " + req.RequestUri.AbsolutePath);
            }
        }};

        using (var api = new GameApi("https://test.invalid", Handler(), "test-device"))
        {
            var window = new MainWindow(api, testCredentials: vault); window.ShowLogin();
            var remember = Named<CheckBox>(window, "RememberSignIn");
            check(remember.IsChecked == false && vault.Value == null, "remembered credentials require opt-in");
            remember.IsChecked = true;
            Named<TextBox>(window, "LoginEmail").Text = email;
            Nodes(window).OfType<PasswordBox>().Single().Password = password;
            Click(Named<Button>(window, "LoginSubmit"));
            await WaitUntil(() => Nodes(window).OfType<PasswordBox>().Any(b => b.Name == "MfaCode"));
            check(vault.Value == null && rosterCount == 0, "MFA challenge does not persist credentials before verification");
            Named<PasswordBox>(window, "MfaCode").Password = "000000";
            Click(Named<Button>(window, "MfaVerify"));
            await WaitUntil(() => Named<Button>(window, "MfaVerify").IsEnabled);
            check(vault.Value == null && rosterCount == 0 && Named<TextBlock>(window, "MfaStatus").Text.Contains("Invalid code"), "failed MFA does not save credentials or load roster");
            Named<PasswordBox>(window, "MfaCode").Password = "123456";
            Click(Named<Button>(window, "MfaVerify"));
            await WaitUntil(() => Home(window));
            Click(Nodes(window).OfType<Button>().Single(b=>Equals(b.Tag,"account.do.select")));
            check(Nodes(window).OfType<TextBlock>().Any(t=>t.Text=="Choose adventurer"),"home opens the real adventurer picker");
            Click(Nodes(window).OfType<Button>().Single(b=>Equals(b.Tag,"ui.close")));
            check(Home(window),"closing the picker returns home without logging out");
            Click(Nodes(window).OfType<Button>().Single(b=>Equals(b.Tag,"account.do.select")));
            Click(Nodes(window).OfType<Button>().Single(b=>Equals(b.Tag,"ui.select")));
            await WaitUntil(()=>Home(window));
            check(selectedHero&&rosterCount==2&&Nodes(window).OfType<Button>().Single(b=>Equals(b.Tag,"account.do.enter")).IsEnabled,
                "selection refreshes the account and roster before unlocking Enter on Game Home");
            check(vault.Value?.Email == email && vault.Value?.Password == password && vault.SaveCount == 1, "successful password and MFA sign-in stores only expected credentials");
            api.ClearSession();
        }
        using (var api = new GameApi("https://test.invalid", Handler(), "test-device"))
        {
            var window = new MainWindow(api, testCredentials: vault);
            var priorLogins = loginCount; var priorMfa = mfaCount; var priorRoster = rosterCount;
            await window.StartAsync(false);
            check(loginCount == priorLogins + 1 && mfaCount == priorMfa && rosterCount == priorRoster && Named<PasswordBox>(window, "MfaCode").Password.Length == 0, "startup reconnect performs one login and prompts afresh for MFA");
            Click(Nodes(window).OfType<Button>().Single(b => Equals(b.Content, "Back to sign in")));
            check(loginCount == priorLogins + 1 && Named<TextBox>(window, "LoginEmail").Text == email && Nodes(window).OfType<PasswordBox>().Single().Password.Length == 0, "MFA back returns to manual login without displaying saved password or looping");
            api.ClearSession();
        }
        expiredMfa = true;
        using (var api = new GameApi("https://test.invalid", Handler(), "test-device"))
        {
            var window = new MainWindow(api, testCredentials: vault);
            var priorLogins = loginCount; var priorMfa = mfaCount;
            await window.ShowLoginAsync(reconnect: true);
            Named<PasswordBox>(window, "MfaCode").Password = "123456";
            Click(Named<Button>(window, "MfaVerify"));
            check(mfaCount == priorMfa && loginCount == priorLogins + 1 && vault.Value != null &&
                Named<TextBox>(window, "LoginEmail").Text == email && Named<TextBlock>(window, "LoginStatus").Text.Contains("expired"),
                "expired MFA returns to manual sign-in without posting a code, deleting the saved password or reconnecting");
        }
        expiredMfa = false;
        requireMfa = false;
        using (var api = new GameApi("https://test.invalid", Handler(), "test-device"))
        {
            var window = new MainWindow(api, testCredentials: vault);
            await window.StartAsync(false);
            check(Home(window)&&rosterCount==3, "reconnect loads the roster and returns home without MFA");
            var previous = loginCount;
            Click(Nodes(window).OfType<Button>().Single(b => Equals(b.Content, "Log out")));
            await WaitUntil(() => Nodes(window).OfType<TextBox>().Any(t => t.Name == "LoginEmail"));
            check(vault.Value == null && logoutCount == 1 && loginCount == previous, "explicit sign-out revokes session and forgets credentials without reconnecting");
        }
        vault.Save(new(email, password)); offline = true;
        using (var api = new GameApi("https://test.invalid", Handler(), "test-device"))
        {
            var window = new MainWindow(api, testCredentials: vault);
            var prior = loginCount;
            await window.ShowLoginAsync(reconnect: true);
            check(loginCount == prior + 1 && vault.Value != null && Named<TextBlock>(window, "LoginStatus").Text.Contains("could not resolve"), "transient reconnect failure preserves credentials and does not loop");
            check(Nodes(window).OfType<PasswordBox>().Single().Password.Length == 0, "saved password is never populated into the UI");
            Named<CheckBox>(window, "RememberSignIn").IsChecked = false;
            check(vault.Value == null, "unchecking remember immediately forgets saved credentials");
        }
        vault.Save(new(email, password)); offline = false; rejectLogin = true;
        using (var api = new GameApi("https://test.invalid", Handler(), "test-device"))
        {
            var window = new MainWindow(api, testCredentials: vault);
            var prior = loginCount;
            await window.ShowLoginAsync(reconnect: true);
            check(loginCount == prior + 1 && vault.Value == null && Named<TextBlock>(window, "LoginStatus").Text.Contains("not accepted"), "rejected saved credentials are forgotten without repeated login attempts");
        }
    }

    private sealed class MemoryCredentialStore : ICredentialStore
    {
        public RememberedCredentials? Value { get; private set; }
        public int SaveCount { get; private set; }
        public RememberedCredentials? Read() => Value;
        public void Save(RememberedCredentials credentials) { Value = credentials; SaveCount++; }
        public void Forget() => Value = null;
    }

    private static async Task QuestApiAsync(Action<bool, string> check)
    {
        var sample = new QuestSnapshot(DemoData.For("Quests"));
        check(sample.Page(false).Any(q => q.Str("status") == "completed") && sample.Page(true).All(q => q.Str("status") == "claimed"), "completed but unclaimed quests stay active like Android");
        check(sample.PreviewTrack("gathering", true).Tracked.Select(QuestSnapshot.Key).SequenceEqual(new[] { "training", "gathering" }), "preview tracking preserves server-style order");
        check(QuestSnapshot.Rewards(sample.All[1]).Contains("25 gold") && QuestSnapshot.People(sample.All[0]).Contains("Training instructor"), "quest details retain NPCs and reward information");
        var maxed = new QuestSnapshot(JsonNode.Parse("""{"maximumTrackedObjectives":1,"objectives":[{"objectiveDefinitionKey":"a","isTracked":true,"status":"active"},{"objectiveDefinitionKey":"b","status":"active"}]}""")!);
        check(maxed.CanToggle(maxed.All[0]) && !maxed.CanToggle(maxed.All[1]), "server tracking limit permits untracking but not another tracked quest");
        check(!QuestSnapshot.Claimable(JsonNode.Parse("""{"objectiveDefinitionKey":"npc","status":"completed","canClaim":true,"canTurnIn":true}""")!), "NPC turn-in cannot be claimed through journal");
        var calls = new List<string>();
        bool approveClaim = false;
        var handler = new FakeHandler { Handle = async req =>
        {
            var p = req.RequestUri!.AbsolutePath; calls.Add(req.Method + " " + p);
            switch (p)
            {
                case "/api/auth/login": return Json("""{"accessToken":"token","refreshToken":"refresh","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""");
                case "/api/game/objectives": return Json(DemoData.For("Quests").ToJsonString());
                case "/api/game/objectives/gathering/track":
                    var payload = JsonNode.Parse(await req.Content!.ReadAsStringAsync());
                    check(req.Method == HttpMethod.Post && payload.Bool("tracked") && req.Headers.Authorization?.Parameter == "token", "tracking sends Android's authenticated tracked flag");
                    // Mock authoritative response, deliberately not a local result from the UI.
                    var server = DemoData.For("Quests"); ((JsonObject)server.Rows("objectives").ElementAt(1))["isTracked"] = true;
                    return Json(server.ToJsonString());
                case "/api/game/objectives/ready/claim": return Json(approveClaim ? """{"success":true,"message":"Server awarded the reward"}""" : """{"success":false,"message":"Not ready"}""");
                default: throw new Exception("Unexpected mock request: " + p);
            }
        }};
        using var api = new GameApi("https://test.invalid", handler, "test-device");
        await api.LoginAsync("test@example.invalid", "test");
        var quests = new QuestApi(api, "preview");
        check((await quests.ReadAsync(default)).Tracked.Count == 1, "quest read consumes authenticated server snapshot");
        check((await quests.TrackAsync("gathering", true, default)).Tracked.Count == 2, "quest tracker changes only from the server response");
        try { await quests.ClaimAsync("ready", default); throw new Exception("Rejected claim treated as success"); }
        catch (InvalidOperationException ex) when (ex.Message == "Not ready") { check(true, "server claim rejection is retained"); }
        check(calls.Count(c => c.EndsWith("/claim")) == 1, "claim rejection never automatically retries");
        approveClaim = true;
        check(await quests.ClaimAsync("ready", default) == "Server awarded the reward", "successful claim reports server result, not a local reward");
        try { await new QuestApi(api, "other-character").ReadAsync(default); throw new Exception("Wrong character accepted"); }
        catch (InvalidDataException) { check(true, "wrong-character quest snapshot rejected"); }
    }

    private static void CheckOutdoorResume(Action<bool,string> check,GeoPoint origin)
    {
        var folder=Path.Combine(Path.GetTempPath(),"irlmmo-outdoor-"+Guid.NewGuid().ToString("N"));
        OutdoorPositionStore Store(string character="hero",string account="one",string url="https://game.invalid/") =>
            new(new Uri(url),account,character,folder);
        try{
            var saved=new OutdoorPosition("home",origin,origin.Offset(499,0));
            var store=Store();
            check(store.Read(origin)==null,"first login establishes a new outdoor anchor");
            store.Save(saved);
            var loaded=Store().Read(origin);
            check(loaded==saved,"outdoor position survives restarting the desktop client");
            var restored=loaded!.CreateMovement();
            check(restored.Position==saved.Position&&restored.Origin==origin&&!restored.Advance(1,0,.1,20),
                "resuming at 499 m preserves the original 500 m boundary");
            check(Store("other").Read(origin)==null&&Store(account:"two").Read(origin)==null&&
                Store(url:"https://other.invalid/").Read(origin)==null,"outdoor save is isolated by adventurer, account and server");
            check(Store().Read(origin.Offset(10,0))==null&&Store().Read(null)==null,"relocated and removed homes invalidate the old anchor");
            store.Save(saved with{Position=origin.Offset(501,0)});
            store.Save(saved with{Position=new(double.NaN,0)});
            check(Store().Read(origin)==saved,"invalid and out-of-range positions cannot replace a valid save");
            foreach(var kind in new[]{"last_gps","victoria"}){
                var noHome=saved with{Anchor=kind};
                store.Save(noHome);
                check(Store().Read(null)==noHome&&Store().Read(origin)==null,$"{kind} resumes until Home is placed");
            }
            File.WriteAllBytes(Directory.GetFiles(folder).Single(),[1,2,3]);
            check(Store().Read(null)==null,"an unreadable outdoor save falls back to server anchoring");
        }finally{
            if(Directory.Exists(folder)){
                foreach(var file in Directory.GetFiles(folder))File.Delete(file);
                Directory.Delete(folder);
            }
        }
    }
    private static async Task MapResponsivenessAsync(Action<bool,string> check,UiCatalog catalog)
    {
        var origin=new GeoPoint(48.4284,-123.3656);
        var move=new Movement(origin,500);
        double speed=Movement.SpeedForZoom(18);
        for(int i=0;i<60;i++)move.Advance(0,1,1.0/60,speed);
        check(Math.Abs(move.Position.Distance(origin)-2.4/.180)<.01,"desktop keyboard movement matches Android's 2.4 m / 180 ms joystick cadence");
        check(Math.Abs(Movement.SpeedForZoom(19)*2-speed)<.00001&&Math.Abs(Movement.SpeedForZoom(20)*4-speed)<.00001,"movement halves in geographic distance per Android zoom level");
        foreach(var (width,height) in new[]{(320,640),(360,720),(436,834)}){
            var band=UiCatalog.Band(width,height);
            Rect Box(string id,double w,double h)=>UiCatalog.Frame(catalog.Node("Character.editor.json",id)!,w,h,band)!.Value;
            var frame=Box("sheetFrame",width,height);
            var body=Box("sheetViewport",frame.Width,frame.Height);
            var gear=Box("sheetGear",body.Width,body.Height);
            var stage=Box("sheetStage",gear.Width,gear.Height);
            var tiles=Enumerable.Range(0,14).Select(i=>Box("equipment"+i,stage.Width,stage.Height)).ToArray();
            var hero=Box("sheetAvatar",stage.Width,stage.Height);var studio=Box("sheetBadge",stage.Width,stage.Height);
            check(Box("sheetIdentity",body.Width,body.Height).Bottom+gear.Bottom+8<=body.Height &&
                tiles.Select((slot,i)=>!slot.IntersectsWith(hero)&&!slot.IntersectsWith(studio)&&
                    !tiles.Take(i).Any(slot.IntersectsWith)).All(x=>x),$"Character layout fits {width}x{height} with clear avatar, gear and studio targets");
        }
        var plates=new NameplateDirectory("preview",null,default);
        check(plates.Get("").Caption("Reeman")=="Reeman [LK]" && plates.Get("").Title=="Silver Hunter","plate name, tag and earned title");
        plates.Local(false);
        check(!plates.Visible("") && plates.Visible("preview-visitor") && plates.Visible(null),"local name visibility never hides guests or NPCs");
        plates.Options("showTitle",false).GetAwaiter().GetResult();
        check(plates.Get("").Title==""&&plates.Get("").Tag=="LK","title and guild tag visibility are independent");
        plates.Options("showTag",false).GetAwaiter().GetResult();
        check(plates.Get("").Caption("Reeman")=="Reeman"&&plates.Get("preview-visitor").Tag=="AI","public toggles only apply to the wearer");
        using(var map=new WorldMap(catalog,true))
        {
            map.SetInputFacing(1);check(map.FacingRight,"right direction is available immediately without waiting for a Spine frame");
            map.SetInputFacing(-1);check(!map.FacingRight,"left reversal updates on the same input tick");
            foreach(int hz in new[]{30,60,120,144}){
                foreach(int zoom in new[]{18,19,20}){
                    map.ChangeZoom(zoom-map.Zoom);
                    map.Position=origin;
                    var cursor=new Movement(origin,500);
                    double dt=1d/hz,rate=Movement.SpeedForZoom(zoom);
                    bool smooth=true;
                    for(int i=0;i<hz;i++){
                        var prior=map.DisplayPosition;
                        cursor.Advance(1,1,dt,rate);
                        map.FollowWalk(cursor.Position,dt);
                        var visual=map.DisplayPosition;
                        double step=prior.Distance(visual);
                        smooth&=step>0&&step<=rate*dt*1.001&&map.Position==cursor.Position&&
                            visual!=cursor.Position&&map.CameraPixel==WorldMap.Pixel(visual,zoom)&&
                            (i<hz/2||Math.Abs(step-rate*dt)<.001);
                    }
                    check(smooth&&Math.Abs(map.Position.Distance(origin)-rate)<.001,
                        $"Diagonal walk at {hz} Hz zoom {zoom} keeps steady visual speed and exact input distance");
                    for(int i=0;i<hz/4;i++)map.FollowWalk(cursor.Position,dt);
                    check(map.DisplayPosition==map.Position,$"Key release settles at the target at {hz} Hz zoom {zoom}");
                }
            }
            map.Position=origin;
            map.PanBy(new Vector(25,15));
            var detached=map.CameraPixel;
            map.FollowWalk(origin.Offset(0,.1),.016);
            map.FollowWalk(origin.Offset(0,-.1),.016);
            check(map.CameraPixel==detached&&map.DisplayPosition.Longitude<origin.Longitude,"Walk reversal respects detached camera");
            map.CenterCamera();
            map.FollowWalk(origin.Offset(0,120),.016);
            check(map.DisplayPosition==map.Position,"Long relocation has no animated trail");
            map.Position=new GeoPoint(0,179.9999999);
            map.FollowWalk(map.Position.Offset(0,.15),.016);
            check(map.DisplayPosition.Distance(map.Position)<.15&&Math.Abs(map.DisplayPosition.Longitude)>179.99,"Avatar follows across the date line");
            map.Position=origin;
            check(map.DisplayPosition==origin,"Authoritative position reset discards visual lag");
        }
        int callbacks=0;using var terrain=new FantasyMap(catalog,()=>callbacks++);
        var camera=WorldMap.Pixel(origin,18);var focus=new Point(640,400);
        var cold=new System.Windows.Media.DrawingGroup();
        using(var dc=cold.Open())terrain.Draw(dc,camera,focus,1280,800,18,true);
        check(terrain.RasterBusy&&terrain.ChunkRenders==0,"cold vector-map raster work is dispatched off the UI thread");
        await terrain.WarmPreviewAsync(camera,focus,1280,800,18);
        var renders=terrain.ChunkRenders;
        var fractional=new System.Windows.Media.DrawingGroup();
        using(var dc=fractional.Open())terrain.Draw(dc,camera+new Vector(.375,.625),focus,1280,800,18,true);
        var tile=fractional.Children.OfType<System.Windows.Media.ImageDrawing>().First();
        double gridX=tile.Rect.X+camera.X+.375-focus.X,gridY=tile.Rect.Y+camera.Y+.625-focus.Y;
        check(Math.Abs(gridX-Math.Round(gridX))<.00001&&Math.Abs(gridY-Math.Round(gridY))<.00001,
            "Terrain retains subpixel camera offsets just like actor projections");
        check(renders>=6&&terrain.CachedChunks==renders&&callbacks>=6,"asynchronous renderer publishes real reusable terrain chunks");
        var sw=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<120;i++)
        {
            var frame=new System.Windows.Media.DrawingGroup();
            using(var dc=frame.Open())terrain.Draw(dc,camera+new Vector(i%20-10,i%16-8),focus,1280,800,18,true);
        }
        sw.Stop();
        check(terrain.ChunkRenders==renders&&!terrain.RasterBusy,"120 camera movements reuse cached terrain without rebuilding any road geometry");
        check(sw.Elapsed.TotalMilliseconds<1500,$"120 warm map drawing passes took {sw.Elapsed.TotalMilliseconds:0.0} ms");
        terrain.SetSnowCover(true);
        check(terrain.CachedChunks==0,"winter discards warm terrain rasters");
        await terrain.WarmPreviewAsync(camera,focus,1280,800,18);
        int winterCount=terrain.CachedChunks;
        terrain.SetSnowCover(true);
        check(winterCount>0&&terrain.CachedChunks==winterCount,"unchanged coverage reuses winter rasters");
        terrain.SetSnowCover(false);
        check(terrain.CachedChunks==0,"leaving Frostlight discards winter rasters");
    }

    private static async Task MapAndAvatarAsync(Action<bool,string> check,UiCatalog catalog)
    {
        // Minimal genuine protobuf MVT with a transportation/minor line at
        // extent 4096. Exercises tags, coordinate commands and zigzag deltas.
        static byte[] Var(ulong n){var result=new List<byte>();while(n>=128){result.Add((byte)((n&127)|128));n>>=7;}result.Add((byte)n);return result.ToArray();}
        static byte[] Bytes(int f,byte[] data)=>Var((ulong)(f*8+2)).Concat(Var((ulong)data.Length)).Concat(data).ToArray();
        static byte[] Num(int f,ulong n)=>Var((ulong)(f*8)).Concat(Var(n)).ToArray();
        static byte[] Join(params byte[][] chunks)=>chunks.SelectMany(x=>x).ToArray();
        static byte[] Utf(string value)=>Encoding.UTF8.GetBytes(value);
        var feature=Join(Bytes(2,[0,0]),Num(3,2),Bytes(4,[9,20,40,10,40,19]));
        var layer=Join(Bytes(1,Utf("transportation")),Bytes(2,feature),Bytes(3,Utf("class")),Bytes(4,Bytes(1,Utf("minor"))),Num(5,4096),Num(15,2));
        var tile=Mvt.Decode(Bytes(3,layer));
        check(tile.Count==1&&tile[0].Class=="minor"&&tile[0].Extent==4096&&tile[0].Parts[0].SequenceEqual(new[]{new Point(10,20),new Point(30,10)}),"OpenMapTiles vector decoder reads road tags and signed geometry");
        try{Mvt.Decode([26,99,0]);throw new Exception("Invalid tile accepted");}catch(InvalidDataException){check(true,"invalid or truncated vector tile rejected");}
        check(WorldMap.Pixel(new GeoPoint(0,0),18)==new Point(67108864,67108864),"Android MapLibre 512-pixel Web Mercator scale");
        check(new[]{"fantasy_meadow_pattern","fantasy_lush_meadow_pattern","fantasy_water_pattern","fantasy_road_cobble_warm","fantasy_road_dirt_path","fantasy_forest_floor_pattern"}.All(k=>catalog.Art(k)!=null),"original Android vector-map material textures decoded");
        var legacy=JsonNode.Parse("""{"character":{"baseAppearance":{"topStyle":1,"hairStyle":3}},"equipment":[{"displayOrder":2,"item":{"avatarOverrides":{"topStyle":7,"gearRightStyle":1000,"gearLeftStyle":1000,"helmetStyle":2000}}}]}""");
        var effective=SpineAvatar.SheetAppearance(legacy);
        check(effective.Int("gearRightStyle")==1000&&effective.Int("gearLeftStyle")==1000,"both custom hand attachments survive fallback");
        check(effective.Int("topStyle")==7&&effective.Int("hairStyle")==3&&effective.At("helmetStyle")==null,"legacy sheet resolves equipment overrides with Android style bounds");
        ((JsonObject)legacy!.At("character")!)["effectiveAppearance"]=JsonNode.Parse("""{"topStyle":5}""");
        check(SpineAvatar.SheetAppearance(legacy).Int("topStyle")==5,"server effective appearance takes precedence over local fallback");
        var appearance=SpineAvatar.PreviewAppearance;
        var first=await SpineAvatar.FrameAsync("avatar-test",appearance,"Idle",false,160,144);
        check(first!=null,"original Spine skeleton and atlas render: "+SpineAvatar.Error);
        static byte[] Pixels(System.Windows.Media.Imaging.BitmapSource source){var raw=new byte[source.PixelWidth*source.PixelHeight*4];source.CopyPixels(raw,source.PixelWidth*4,0);return raw;}
        var raw=Pixels(first!);
        var dyed=appearance.DeepClone();
        dyed["equipmentVisuals"]=JsonNode.Parse("""{"topStyle":{"version":1,"style":3,"color":"#20FF44","accent":"#2044FF","strength":100,"pulse":0,"periodMs":2000}}""");
        var coloured=await SpineAvatar.FrameAsync("gear-profile",dyed,"Idle",false,160,144);
        check(coloured!=null && Pixels(coloured).Where((v,i)=>i%4==2 && v+25<raw[i]).Count()>20,"equipment profile tints chest pixels");
        dyed["equipmentVisuals"]!["topStyle"]!["style"]=2;
        var stale=await SpineAvatar.FrameAsync("gear-stale",dyed,"Idle",false,160,144);
        check(stale!=null && Pixels(stale).SequenceEqual(raw),"stale style retains base artwork");
        var aura=JsonNode.Parse("""{"kind":"fire","color":"#FF6622","x":0,"y":0,"size":150,"speed":100,"opacity":100,"density":13,"behind":false}""")!;
        var flame=appearance.DeepClone();
        flame["equipmentVisuals"]=JsonNode.Parse("""{"topStyle":{"version":2,"style":3,"color":"#FFFFFF","accent":"#FFFFFF","strength":0,"pulse":0,"periodMs":2000}}""");
        flame["equipmentVisuals"]!["topStyle"]!["effect"]=aura.DeepClone();
        var burning=await SpineAvatar.FrameAsync("gear-fire",flame,"Idle",false,160,144);
        check(burning!=null && !Pixels(burning).SequenceEqual(raw),"fire visible without equipment tint");
        var actorFx=appearance.DeepClone();actorFx["actorEffect"]=aura.DeepClone();
        var actorFrame=await SpineAvatar.FrameAsync("npc-fire",actorFx,"Idle",false,160,144);
        check(actorFrame!=null && !Pixels(actorFrame).SequenceEqual(raw),"NPC effect independent of equipment");
        foreach(var kind in IRLMMO.Visuals.ActorEffect.Kinds.Where(k=>k!="trail")){
            aura["kind"]=kind;
            var fx=IRLMMO.Visuals.ActorEffect.Read(aura);
            var art=new System.Windows.Media.DrawingGroup();
            using(var ctx=art.Open())new IRLMMO.Visuals.ActorPainter(fx!).Draw(ctx,new Rect(0,0,128,128),1479);
            check(!art.Bounds.IsEmpty,"creature overlay "+kind);
        }
        aura["kind"]="orbit";
        aura["rotation"]=90;
        var turned=IRLMMO.Visuals.ActorEffect.Read(aura);
        var rotatedArt=new System.Windows.Media.DrawingGroup();
        using(var ctx=rotatedArt.Open())new IRLMMO.Visuals.ActorPainter(turned!).Draw(ctx,new Rect(0,0,128,128),1479);
        check(rotatedArt.Bounds.Height>rotatedArt.Bounds.Width*1.5,"quarter turn rotates the creature orbit");
        aura["rotation"]=181;
        check(IRLMMO.Visuals.ActorEffect.Read(aura)==null,"invalid angle rejected");
        aura["rotation"]=-30;
        aura["kind"]="fire";
        aura["fireLength"]=55;
        check(IRLMMO.Visuals.ActorEffect.Read(aura) is {Rotation:-30,FireLength:55},"weapon angle and length accepted");
        flame["equipmentVisuals"]!["topStyle"]!["effect"]=aura.DeepClone();
        var angled=await SpineAvatar.FrameAsync("gear-angled",flame,"Idle",false,160,144);
        check(angled!=null && !Pixels(angled).SequenceEqual(raw),"angled profile renders on the skeleton");
        aura["density"]=999;
        check(IRLMMO.Visuals.ActorEffect.Read(aura)==null,"excessive particle count rejected");
        var gearSheet=JsonNode.Parse("""{"equipment":[{"displayOrder":1,"item":{"avatarOverrides":{"topStyle":3,"equipmentVisuals":{"topStyle":{"style":3}}}}},{"displayOrder":2,"item":{"avatarOverrides":{"topStyle":3}}}]}""");
        check(SpineAvatar.SheetAppearance(gearSheet).At("equipmentVisuals").At("topStyle")==null,"later plain style clears earlier dye");
        check(raw.Where((b,i)=>i%4==3&&b>16).Count()>150,"Spine rendered visible textured humanoid, not a blank frame");
        await Task.Delay(160);
        var second=await SpineAvatar.FrameAsync("avatar-test",appearance,"Walk",false,160,144);
        await Task.Delay(100);
        var third=await SpineAvatar.FrameAsync("avatar-test",appearance,"Walk",true,160,144);
        check(second!=null&&third!=null&&!Pixels(second).SequenceEqual(raw)&&!Pixels(third).SequenceEqual(Pixels(second)),"original walk animation and facing change render distinct frames");
        var different=await SpineAvatar.FrameAsync("avatar-test-other",JsonNode.Parse("""{"helmetStyle":4,"topStyle":8,"skinColor":"#91563D","hairStyle":6}""")!,"Idle",false,160,144);
        check(different!=null&&!Pixels(different).SequenceEqual(raw),"effective equipment and appearance change actual skeleton skin");
        using var sprite=new CreatureSprites();check(await sprite.PrimeAsync("enemy.bear.grizzly"),"creature artwork loads asynchronously off the UI dispatcher");var drawing=new System.Windows.Media.DrawingGroup();using(var dc=drawing.Open())check(sprite.Draw(dc,new WorldActor("Bear",new GeoPoint(0,0),"creature",VisualAssetKey:"enemy.bear.grizzly"),new Point(50,50)),"Android creature catalogue and original animated sprite sheet load");
    }

    static void CheckFollowerTurns(Action<bool,string> check){
        foreach(int fps in new[]{30,60,120}){
            var flock=new FollowerGroup();
            var group=Enumerable.Range(0,6).Select(i=>new RearMotion("actor-"+i)).ToArray();
            bool rear=true,clear=true,smooth=true;
            for(int k=0;k<8;k++){
                var dir=new Vector(Math.Cos(k*Math.PI/4),Math.Sin(k*Math.PI/4));
                var travel=dir*(65d/fps);
                for(int frame=0;frame<fps*4;frame++){
                    long now=1000+(k*fps*4+frame)*1000L/fps;
                    for(int i=0;i<6;i++){
                        var prev=group[i].Offset;
                        var offset=group[i].Step(now,travel,true,true,i-2,group:flock);
                        if(frame>0||k!=0)smooth&=(travel+offset-prev).Length<195d/fps+.32;
                        if(frame<fps*3)continue;
                        rear&=Vector.Multiply(offset,dir)<-36&&offset.Length<157;
                        for(int j=0;j<i;j++)clear&=(group[j].Offset-offset).Length>40;
                    }
                }
            }
            check(rear&&clear&&smooth,$"At {fps} Hz all six actors settle behind the player, stay compact and separate, with bounded turns");
        }
        var tracks=Enumerable.Range(0,4).Select(i=>new FollowerTrack("ai"+i,"owner",0)).ToArray();
        var owner=new Point();var last=new Point[4];bool centered=true,bounded=true;
        for(int i=0;i<480;i++){
            var travel=i switch{<120=>new Vector(1,0),<240=>new Vector(0,-1),<360=>new Vector(-1,0),_=>default};
            owner+=travel;var space=new FollowerSpace();
            for(int j=0;j<4;j++){
                var foot=tracks[j].FollowParty(owner,i<360,true,j,"AI Bard 1",space,1000+20*i,(_,_)=>true);
                bool top=tracks[j].Placement.Overhead;
                var plate=FollowerSpace.Badge(foot,106,top);
                centered&=Math.Abs(plate.X+plate.Width/2-foot.X)<.001&&
                    (top?Math.Abs(plate.Bottom-foot.Y+46):Math.Abs(plate.Top-foot.Y-5))<.001;
                // Turning cannot increase the speed limit.
                if(i>0)bounded&=(foot-last[j]).Length<=travel.Length+130*.02+.0001;
                last[j]=foot;
            }
        }
        check(centered,"Centered badges stay attached while followers turn");
        check(bounded,"All assistants keep a bounded walking speed through turns");
    }

    private static void CheckFollowerSpacing(GeoPoint origin,Action<bool,string> check){
        CheckFollowerTurns(check);
        var independent=Enumerable.Range(0,6).Select(i=>new RearMotion("unit-"+i)).ToArray();
        var pack=new FollowerGroup();
        var spawn=new Vector[6];
        bool planted=true,madeRoom=true;
        for(int frame=0;frame<=65;frame++)for(int i=0;i<6;i++){
            int passed=Math.Max(0,frame-40);
            var foot=independent[i].Step(1000+frame*20,passed>0?new Vector(-1,0):default,
                passed>0,frame==0,i-2,group:pack);
            if(frame==0)spawn[i]=foot;
            var world=foot-new Vector(passed,0);
            if(passed==0)planted&=(world-spawn[i]).Length<.01;
            else madeRoom&=(world-spawn[i]).Length<32;
        }
        check(planted,"Changing facing while stopped leaves all feet planted");
        check(madeRoom,"Walking into the formation does not orbit any follower around the player");
        var wander=Enumerable.Range(0,6).Select(_=>Rect.Empty).ToArray();
        for(int frame=1;frame<=600;frame++)for(int i=0;i<6;i++){
            var foot=independent[i].Step(2300+frame*20,new Vector(1.4,0),true,true,i-2,group:pack);
            if(frame>150)wander[i].Union(new Point()+foot);
        }
        check(wander.All(r=>Math.Sqrt(r.Width*r.Width+r.Height*r.Height)>8),
            "Every member varies its distance or path on a long straight walk");
        var still=new FollowerGroup();var nudged=new FollowerGroup();
        var controls=Enumerable.Range(0,6).Select(i=>new RearMotion("control-"+i)).ToArray();
        var test=Enumerable.Range(0,6).Select(i=>new RearMotion("control-"+i)).ToArray();
        bool same=true;double oldX=0;
        for(int frame=0;frame<=1000;frame++){
            double x=frame==0?0:frame%2==0?8:-8;
            long now=1000+frame*20;
            for(int j=0;j<6;j++){
                var stationaryFoot=controls[j].Step(now,default,false,true,j-2,group:still);
                var noisyFoot=test[j].Step(now,new Vector(x-oldX,0),true,true,j-2,group:nudged);
                same&=(stationaryFoot-noisyFoot-new Vector(x,0)).Length<1e-6&&controls[j].Walking(now)==test[j].Walking(now)
                    &&controls[j].Right==test[j].Right&&controls[j].Flourish==test[j].Flourish;
            }
            oldX=x;
        }
        check(same,"Small back-and-forth movements preserve independent paths and idle animations");
        var slow=new RearMotion("slow");bool waited=true;
        for(int i=0;i<=200;i++){
            var position=slow.Step(1000+i*20,new Vector(i==0?0:.25,0),true,true,-2);
            if(i<40)waited&=Math.Abs(position.X+i*.25+42)<1e-6;
        }
        check(waited&&slow.Offset.X+50> -20,"Slow walking accumulates to the movement threshold");
        var labelSpace=new FollowerSpace();
        var middle=new FollowerPlacement();
        var below=new FollowerPlacement();
        var adjacent=new FollowerPlacement();
        labelSpace.Queue(middle,new Point(0,0),90);
        labelSpace.Queue(below,new Point(0,46),90);
        labelSpace.Queue(adjacent,new Point(72,46),90);
        labelSpace.Reserve(new Point(0,-46),46,44);
        labelSpace.FitBadges(1000);
        check(!middle.Visible&&below.Visible&&!below.Overhead&&adjacent.Overhead&&!adjacent.Visible,
            "Badge clearance checks later avatars, avoids earlier labels and delays reappearance");
        var cleared=new FollowerSpace();
        cleared.Queue(middle,new Point(0,0),90);
        cleared.FitBadges(1350);
        check(middle.Visible,"Assistant badges recover once the space is clear");
        foreach(int speed in new[]{45,90,150}){
            var flock=new FollowerGroup();
            var group=Enumerable.Range(0,6).Select(i=>new RearMotion("turn-"+i)).ToArray();
            double gap=double.MaxValue;
            for(int i=0;i<300;i++){
                var travel=new Vector(speed*(i<80?.02:-.02),0);
                for(int j=0;j<6;j++){
                    var foot=group[j].Step(1000+i*20,travel,true,true,j-2,group:flock);
                    gap=Math.Min(gap,foot.Length);
                    for(int n=0;n<j;n++)gap=Math.Min(gap,(foot-group[n].Offset).Length);
                }
            }
            check(gap>32,$"Six followers stay separate throughout reversal at {speed} px/s");
        }
        var idle=Enumerable.Range(0,6).Select(i=>new RearMotion("rest-"+i)).ToArray();
        var steps=new int[6];int mixed=0;bool quiet=true;
        for(int i=0;i<=3000;i++){
            long now=1000+i*20;int walkers=0;
            for(int j=0;j<6;j++){
                var m=idle[j];bool prior=m.Walking(now-20);
                var offset=m.Step(now,default,false,i%2==0,j-2);
                if(m.Walking(now))walkers++;
                if(prior!=m.Walking(now))steps[j]++;
                quiet&=offset.X< -36;
            }
            if(walkers is >0 and <6)mixed++;
        }
        check(quiet&&mixed>100&&steps.All(n=>n is >=6 and <=60),"Independent walks and genuine pauses ignore alternating facing at rest");
        foreach(int zoom in new[]{18,19,20}){
            var leader=new WorldActor("Owner",origin,"player","owner",FacingRight:true,Moving:true);
            var pets=new CompanionFollowers();
            var companion=new PetVisual("pug","Pug","pet.pug",false);
            var bear=new PetVisual("bear","Bear","pet.bear",true);
            Vector Gap(WorldActor a,WorldActor b)=>WorldMap.Pixel(a.Point,zoom)-WorldMap.Pixel(b.Point,zoom);
            bool trailing=true,distinct=true,smooth=true;
            var prior=new WorldActor[2];
            for(int i=0;i<1000;i++){
                double step=Movement.SpeedForZoom(zoom)*.016;
                var direction=i<320?new Vector(1,0):i<650?new Vector(0,-1):new Vector(0,1);
                leader=leader with{Point=leader.Point.Offset(-direction.Y*step,direction.X*step)};
                var actors=pets.Sample([(leader,companion),(leader,bear)],zoom,1000+i*16);
                for(int j=0;j<2;j++){
                    if(i>0)smooth&=Gap(actors[j],prior[j]).Length<=Gap(leader,leader with{Point=leader.Point.Offset(direction.Y*step,-direction.X*step)}).Length+3.01;
                    prior[j]=actors[j];
                    if(i is 319 or 649 or 999){
                        var gap=Gap(leader,actors[j]);
                        trailing&=Vector.Multiply(gap,direction)>36&&gap.Length<76;
                        distinct&=Gap(actors[0],actors[1]).Length>40;
                    }
                }
            }
            check(trailing,$"Zoom {zoom} pets follow east, north and a full reversal behind the leader");
            check(smooth&&distinct,$"Zoom {zoom} pets turn without snapping and settle apart");
            leader=leader with{Point=origin.Offset(1000,1000),Moving=false};
            var resumed=pets.Sample([(leader,bear),(leader,companion)],zoom,18000);
            check(resumed.All(p=>Gap(leader,p).Length<58&&!p.Moving),$"Zoom {zoom} pet tracks reset on a real relocation");
        }
        bool Corridor(Point a,Point b)=>Math.Abs(b.X)<=5;
        var occupied=new FollowerSpace();
        var a=new RearMotion("a");var b=new RearMotion("b");
        for(int i=0;i<300;i++){
            occupied=new FollowerSpace();
            var p=a.Step(1000+i*20,new Vector(0,-1),true,true,-2,default,occupied,Corridor);
            occupied.Reserve(new Point()+p);
            b.Step(1000+i*20,new Vector(0,-1),true,true,-1,default,occupied,Corridor);
        }
        check(Math.Abs(a.Offset.X)<=5&&Math.Abs(b.Offset.X)<=5&&a.Offset.Y>30&&b.Offset.Y>a.Offset.Y+28,
            "Both pets compress behind the leader in a single-file passage");
    }

    private static async Task NearbyAndVillageAsync(Action<bool,string> check,UiCatalog catalog)
    {
        var origin=new GeoPoint(48.4284,-123.3656);
        var players=new NearbyPlayers("local");
        JsonObject Player(string id,long sequence,GeoPoint p,string av="appearance-1",string ev="equip-1")=>new()
        {
            ["characterId"]=id,["sequence"]=sequence,["latitude"]=p.Latitude,["longitude"]=p.Longitude,
            ["displayName"]="Adventurer",["guildTag"]="abc",["level"]=15,["appearanceVersion"]=av,["equipmentVisualVersion"]=ev,
            ["activeCompanion"]=new JsonObject{["characterCompanionId"]="cat",["displayName"]="Black Cat",["visualAssetKey"]="pet.black_cat"},
            ["activeClassPet"]=new JsonObject{["classPetId"]="class",["displayName"]="Pet",["visualAssetKey"]="wolf"}
        };
        void Appear(JsonObject p,long t)=>players.Accept("PlayerAppeared",new JsonObject{["player"]=p},origin,t);
        void Roster(string recipient,long t,params JsonObject[] list)=>players.Accept("NearbyStateUpdated",new JsonObject{["characterId"]=recipient,["updateKind"]="roster",["players"]=new JsonArray(list)},origin,t);
        void Delta(string sender,string kind,long t,params JsonObject[] list)=>players.Accept("NearbyStateUpdated",new JsonObject{["characterId"]=sender,["updateKind"]=kind,["players"]=new JsonArray(list)},origin,t);
        void Disappear(long sequence,long t)=>players.Accept("PlayerDisappeared",new JsonObject{["characterId"]="remote",["sequence"]=sequence},origin,t);
        Roster("someone-else",1000,Player("remote",1,origin));check(players.Count==0,"nearby roster addressed to another character ignored");
        Roster("local",1000,Player("local",1,origin),Player("remote",1,origin));
        check(players.Count==1&&players.Pets(origin,1000).Count()==2&&players.Actors(origin,1000).Single().GuildTag=="ABC","nearby roster excludes local character, reads guild and active companions");
        var request=players.BeginVisualRequests(1000,3).Single();
        check(request.Path=="/api/game/nearby-players/remote/visual?appearanceVersion=appearance-1&equipmentVisualVersion=equip-1","nearby visual version query matches Android");
        JsonObject Visual(string id,string av,string ev)=>new(){["characterId"]=id,["appearanceVersion"]=av,["equipmentVisualVersion"]=ev,["effectiveAppearance"]=new JsonObject{["hairStyle"]=5}};
        check(!players.CompleteVisual(request,Visual("wrong","appearance-1","equip-1"),1000)&&players.BeginVisualRequests(10999,3).Count==0,"unmatched appearance ignored and retried with cooldown");
        request=players.BeginVisualRequests(11000,3).Single();
        check(players.CompleteVisual(request,Visual("remote","appearance-1","equip-1"),11000)&&players.Actors(origin,11000).Single().Appearance.Int("hairStyle")==5,"versioned effective appearance accepted");
        var destination=origin.Offset(0,20);
        Delta("remote","movement",12000,Player("remote",2,destination,"appearance-2"));
        check(players.Actors(origin,12500).Single() is {FacingRight:true,Moving:true} mid&&mid.Point.Distance(origin)>5&&mid.Point.Distance(destination)>5,"movement broadcast identified by the moving character interpolates and faces travel direction");
        check(players.Actors(origin,13001).Single().Point.Distance(destination)<.01&&!players.Actors(origin,13001).Single().Moving,"remote motion stops at authoritative target");
        check(players.Actors(origin,13001).Single().Appearance==null,"appearance version change invalidates cached visual");
        Delta("remote","movement",13002,Player("remote",1,origin));Disappear(1,13003);
        check(players.Count==1&&players.Actors(origin,13004).Single().Point.Distance(destination)<.01,"out-of-order updates and disappearances ignored");
        Disappear(3,13005);Appear(Player("remote",2,destination),13006);
        check(players.Count==0,"disappeared player cannot be resurrected by stale delta");
        Roster("local",13007,Player("remote",4,origin),Player("too-far",1,origin.Offset(0,800)));
        check(players.Count==1,"nearby range enforced");
        Roster("local",13008);check(players.Count==0,"authoritative roster removes omitted players");
        Appear(Player("remote",5,origin),13009);check(players.Actors(origin,73010).Count==0,"stale nearby presence expires");
        // Exercise the actual map presentation with a stationary local observer,
        // multiple one-second movement broadcasts and no roster refresh.
        var observer=new NearbyPlayers("local");
        using(var map=new WorldMap(catalog,true){Nearby=observer,Position=origin})
        {
            void Broadcast(string source,string kind,long when,params JsonObject[] list)=>observer.Accept("NearbyStateUpdated",new JsonObject{["characterId"]=source,["updateKind"]=kind,["players"]=new JsonArray(list)},origin,when);
            Broadcast("local","roster",10000,Player("remote",10,origin.Offset(0,10)),Player("other",1,origin.Offset(30,0)));
            map.RefreshActorPositions(10000);
            var original=map.RadarActors.Single(a=>a.Id=="remote").Point;
            var next=origin.Offset(0,20);
            Broadcast("remote","movement",11000,Player("remote",11,next));
            map.RefreshActorPositions(11400);
            check(map.Position==origin&&map.RadarActors.Single(a=>a.Id=="remote").Point.Distance(original)>2&&map.RadarActors.Count==2,"stationary observer sees movement on the map and delta preserves other actors");
            var turn=origin.Offset(0,5);
            Broadcast("remote","",12000,Player("remote",12,turn));
            map.RefreshActorPositions(12400);
            check(!map.RadarActors.Single(a=>a.Id=="remote").FacingRight&&map.RadarActors.Single(a=>a.Id=="remote").Moving,"blank updateKind is a movement delta and direction changes without a roster");
            map.RefreshActorPositions(13000);
            check(map.RadarActors.Single(a=>a.Id=="remote").Point.Distance(turn)<.01,"map and radar settle on latest server position");
            var state=Player("remote",12,turn);state["worldState"]="in_combat";
            Broadcast("remote","life_state",13001,state);
            map.RefreshActorPositions(13001);
            check(map.RadarActors.Single(a=>a.Id=="remote").InCombat,"equal-sequence life-state broadcast is applied without moving the character");
            Broadcast("remote","roster",13002);
            map.RefreshActorPositions(13002);
            check(map.RadarActors.Count==2,"another character's roster cannot erase visible actors");
            observer.Accept("PlayerDisappeared",new JsonObject{["characterId"]="remote",["sequence"]=13},origin,13003);
            observer.Accept("PlayerDisappeared",new JsonObject{["characterId"]="other",["sequence"]=2},origin,13003);
            map.RefreshActorPositions(13003);
            check(map.RadarActors.Count==0,"stationary map clears the last remote actor on disappearance");
        }
        var followers=new CompanionFollowers();
        var owner=new WorldActor("Owner",origin,"player","owner",FacingRight:true);
        var pet=new PetVisual("cat","Cat","pet.black_cat",false);
        var follower=followers.Sample([(owner,pet)],18,1000).Single();
        var px=WorldMap.Pixel(owner.Point,18)-WorldMap.Pixel(follower.Point,18);
        check(follower.Kind=="companion"&&follower.VisualAssetKey==pet.AssetKey&&Math.Abs(px.X-42)<.001&&Math.Abs(px.Y-25)<.001,"companion starts in the Android rear position with the original asset key");
        CheckFollowerSpacing(origin,check);
        check(followers.Sample([(owner with{InCombat=true},pet)],18,1100).Count==0,"overworld follower suppressed during combat");
        var v=JsonNode.Parse("""{"status":"planned","revealState":"hidden","roadBearingDegrees":90,"roadSide":"right","roadCorridorJson":"[[0,0],[1000,0],[1000,100]]","movementPolygonJson":"[[0,0],[1000,0],[1000,1000]]","plots":[{"plotKey":"house","plotKind":"home","localXCm":500,"localYCm":1000,"widthCm":800,"depthCm":600},{"plotKey":"smith","serviceRole":"blacksmith_repair_placeholder","plotKind":"service_building","localXCm":1000,"localYCm":1000,"widthCm":800,"depthCm":600}]}""")!.AsObject();
        v["roadOriginLatitude"]=origin.Latitude;v["roadOriginLongitude"]=origin.Longitude;
        check(VillageOverlay.Parse(v)==null,"unrevealed village not rendered");
        v["revealState"]="revealed";var village=VillageOverlay.Parse(v)!;
        var housePlot=village.Plots.Single(p=>p.Kind=="home");
        var smithPlot=village.Plots.Single(p=>p.Kind=="service_building");
        var residence=housePlot with {Kind="residential_building",Key="plot-7"};
        check(VillageOverlay.Scenery("fixture",residence,true)==(null,false)
            &&VillageOverlay.Scenery("fixture",residence with {Key="plot-1"},true)==("fantasy_frostlight_prop_0",false)
            &&VillageOverlay.Scenery("fixture",housePlot,false).Key=="fantasy_village_prop_1"
            &&VillageOverlay.Scenery("fixture",housePlot,true).Key=="fantasy_frostlight_prop_0"
            &&VillageOverlay.Scenery("fixture",smithPlot,true).Key==null
            &&VillageOverlay.Scenery("fixture",housePlot with {Role="story_guide"},false).Key==null,"repeatable village scenery leaves service NPCs and Bramble clear");
        foreach(var name in "alchemy auction_house basic_equipment blacksmith furniture general_goods home_starter leatherworking profession_hall residence_01 residence_02 residence_03 residence_04 residence_05 residence_06 residence_07 tailor".Split(' '))
            check(catalog.Art("village_building_"+name+"_v1")!=null&&catalog.Art("fantasy_frostlight_"+name+"_v1")!=null,"village art pair "+name);
        for(int propIndex=0;propIndex<6;propIndex++)
            check(catalog.Art("fantasy_village_prop_"+propIndex)!=null&&catalog.Art("fantasy_frostlight_prop_"+propIndex)!=null,"village scenery pair "+propIndex);
        check(village.Plots.Length==2&&village.Road.Length==3&&village.Boundary.Length==3&&village.Plots[0].Center.Latitude<origin.Latitude&&village.Plots[0].Center.Longitude>origin.Longitude,"village road-local centimetres transformed to geographic scene");
        check(village.Plots.All(p=>p.Art!=null&&catalog.Art(p.Art)!=null),"village uses imported Android artwork");
        var house=village.Plots.Single(plot=>plot.Kind=="home");
        check(house.Label==null&&village.Plots.Single(plot=>plot.Kind=="service_building").Label!=null,
            "only the Home plot loses its plain building label");
        foreach(int zoom in new[]{18,19,20}){
            Point ProjectHouse(GeoPoint point)=>WorldMap.Pixel(point,zoom);
            var houseCenter=ProjectHouse(house.Center);
            var badge=village.HomeBadgeBounds(ProjectHouse)!.Value;
            var bottom=houseCenter.Y+Math.Max(35,(ProjectHouse(house.DepthCorner)-houseCenter).Length);
            check(Math.Abs(badge.Top-bottom-4)<.001&&Math.Abs(badge.X+badge.Width/2-houseCenter.X)<.001,
                $"Home icon is centered below the bottom of the house at zoom {zoom}");
        }
        var groundOnly=v.DeepClone();groundOnly["plots"]=new JsonArray();
        var groundDrawing=new System.Windows.Media.DrawingGroup();
        using(var dc=groundDrawing.Open())VillageOverlay.Parse(groundOnly)!.Draw(dc,catalog,g=>WorldMap.Pixel(g,18),1440,900);
        check(groundDrawing.Children.Count==0,"village movement and road polygons leave the underlying terrain unpainted");
        var homes=HomeMarker.ParseList(JsonNode.Parse("""{"visits":{"homes":[{"homeId":"h","instanceId":"i","ownerCharacterId":"c","ownerDisplayName":"Owner","anchorLatitude":48.42,"anchorLongitude":-123.36,"entryAvailable":true,"currentOccupants":5,"maximumOccupants":5},{"homeId":"missing","anchorLatitude":48.42,"anchorLongitude":-123.36}]}}"""));
        check(homes.Count==1&&homes[0].Available&&homes[0].Full,"visitable home marker accepts identified server-listed homes");
        using var sprites=new CreatureSprites();
        check(await sprites.PrimeAsync("pet.black_cat")&&await sprites.PrimeAsync("pet.baby_dragon"),"original companion sprite-sheet idle frames decode");
        var testCatalog=IRLMMO.Visuals.MaterialSwap.Expand(JsonNode.Parse("""
            {"entries":[{"visualAssetKey":"pet.bat","displayName":"Original"}],"variants":[
            {"visualAssetKey":"pet.custom.winter","variantOf":"pet.bat","displayName":"Winter","sizePercent":125,"materials":[{"from":"#908070","to":"#50A0FF","tolerance":26}]},
            {"visualAssetKey":"pet.custom.orphan","variantOf":"pet.missing"}]}
            """)!.AsObject());
        var variants=testCatalog.Rows("entries").ToArray();
        check(variants.Length==2 && variants[0].Str("displayName")=="Original" && variants[1].Int("sizePercent")==125,"isolated creature variant with approved base key");
        byte[] recolour=[112,127,144,127,1,1,1,255];
        IRLMMO.Visuals.MaterialSwap.Apply(recolour,IRLMMO.Visuals.MaterialSwap.Parse(variants[1].At("materials")));
        check(recolour.SequenceEqual(new byte[]{255,159,80,127,1,1,1,255}),"colour bands preserve alpha, outlines and shading");
        var spineKeys=sprites.SpineKeys;
        check(spineKeys.Count>=15&&spineKeys.Contains("pet.pug")&&spineKeys.Contains("pet.titan"),"original Spine companion catalogue retained");
        bool Drawn(WorldActor actor)
        {
            var visual=new System.Windows.Media.DrawingVisual();
            using(var dc=visual.RenderOpen())if(!sprites.Draw(dc,actor,new Point(64,75)))return false;
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(128,128,96,96,System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(visual);var pixels=new byte[128*128*4];bitmap.CopyPixels(pixels,128*4,0);
            return pixels.Where((x,i)=>i%4==3&&x>16).Count()>10;
        }
        foreach(var key in spineKeys)
        {
            var actor=new WorldActor(key,origin,"companion","remote-pet",FacingRight:true,VisualAssetKey:key);
            check(await sprites.PrimeAsync(key)&&Drawn(actor),"original Spine pet idle renders visible pixels: "+key);
            check(await sprites.PrimeAsync(key,"walk")&&Drawn(actor with{Moving=true,FacingRight=false}),"original Spine pet walk renders visible pixels: "+key);
        }
        check(await sprites.PrimeAsync("pet.titan.mini_bramble")&&Drawn(new WorldActor("Mini Bramble",origin,"companion",VisualAssetKey:"pet.titan.mini_bramble")),"Android mini Bramble visual alias resolves to original pet.titan rig");
        var petRoster=new NearbyPlayers("local");
        petRoster.Accept("PlayerAppeared",new JsonObject{["player"]=new JsonObject{["characterId"]="remote",["sequence"]=1,["latitude"]=origin.Latitude,["longitude"]=origin.Longitude,["activeCompanion"]=new JsonObject{["characterCompanionId"]="pug",["displayName"]="Pug",["visualAssetKey"]="pet.pug"}}},origin,1000);
        var remotePet=new CompanionFollowers().Sample(petRoster.Pets(origin,1000),18,1000).Single();
        check(remotePet.VisualAssetKey=="pet.pug"&&await sprites.PrimeAsync(remotePet.VisualAssetKey)&&Drawn(remotePet),"remote player presence through follower rendering displays the original Spine pet, not only a tag");
    }
    private static async Task ActorInteractionsAsync(Action<bool,string> check,UiCatalog catalog)
    {
        var radial=new ActorRadialMenu(catalog);var c=new Point(400,400);var radius=radial.Radius(c,800,800);
        check(radius==140&&radial.Hit(c,c,radius,3)==-1&&radial.Hit(new Point(400,300),c,radius,3)==0,"Android annular radial centre and first wedge hit geometry");
        check(radial.Hit(new Point(300,400),c,radius,2)==0&&radial.Hit(new Point(500,400),c,radius,2)==1,"Android two-action radial left/right geometry");
        check(radial.Icon("talk")!=null&&radial.Icon("inspect")!=null&&radial.Icon("close")!=null,"original editor radial action icons decode");
        var origin=new GeoPoint(48.4284,-123.3656);
        var npc=new WorldActor("Instructor",origin.Offset(0,10),"npc","n1",Npc:new("Instructor","Guide",12,true,true,"quest"));
        using var map=new WorldMap(catalog,true){Position=origin,Actors=[npc]};
        map.RefreshActorPositions(1000);
        check(map.SelectActor(npc)&&!map.SelectActor(npc with{Point=origin.Offset(0,30)}),"NPC selection obeys server-specified reach");
        check(ActorRadialMenu.Actions(npc,origin).First(a=>a.Id=="talk").Enabled&&!ActorRadialMenu.Actions(npc with{Point=origin.Offset(0,30)},origin).First(a=>a.Id=="talk").Enabled,"talk enabled only within interaction range");
        var justOutside=npc with{Point=origin.Offset(0,14)};
        map.Actors=[justOutside];map.Measure(new Size(1200,800));map.Arrange(new Rect(0,0,1200,800));map.RefreshActorPositions(1001);map.ClearSelection();
        var click=map.ActorScreenPoint(justOutside)+new Vector(36,-35);map.PressAt(click);
        check(map.HasSelection&&map.HitActor(click)?.Id==npc.Id,"desktop NPC pointer tolerance and slightly extended selection distance");
        var outsideActions=ActorRadialMenu.Actions(justOutside,origin);
        check(outsideActions[0].Label=="Move Closer"&&!outsideActions[0].Enabled&&!outsideActions[1].Enabled,"extended selection never increases server-authorized talk or inspection range");
        int invoked=0;map.ActorAction=(_,_)=>invoked++;var wedge=map.RadialScreenCenter(justOutside)+new Vector(0,-100);map.PressAt(wedge);map.ReleaseAt(wedge);
        check(invoked==0,"click on out-of-range talk wedge never dispatches NPC request");
        map.Position=origin.Offset(0,4);map.PressAt(map.RadialScreenCenter(justOutside)+new Vector(0,-100));map.ReleaseAt(map.RadialScreenCenter(justOutside)+new Vector(0,-100));
        check(invoked==1,"selected NPC talk immediately enables once the player approaches");
        var mentor=npc with{Name="Mara",Npc=npc.Npc! with{Role="Hunter Class Mentor"}};
        map.Position=origin;map.Actors=[mentor];map.RefreshActorPositions(1002);map.ClearSelection();
        var plate=map.NpcNameplate(mentor,map.ActorScreenPoint(mentor));
        check(plate.Role=="Hunter Class Mentor"&&plate.Secondary!=null&&plate.Bounds.Height==40&&plate.Secondary.Width>plate.Primary.Width,"NPC nameplate includes the server role on its own Android-sized second line");
        var roleClick=new Point(plate.Bounds.Right-5,plate.Bounds.Bottom-5);map.PressAt(roleClick);
        check(map.HasSelection&&map.HitActor(roleClick)?.Id==mentor.Id,"entire second-line role nameplate is clickable");
        check(map.NpcNameplate(mentor with{Npc=mentor.Npc! with{Role="MARA"}},new Point(500,500)).Secondary==null&&map.NpcNameplate(mentor with{Npc=mentor.Npc! with{Role=""}},new Point(500,500)).Secondary==null,"duplicate or blank role is not repeated like Android");
        check(ActorInteractionApi.DialogueText("Welcome [NAME], [class], level [level].","Geoff","Warrior",12)=="Welcome Geoff, Warrior, level 12.","Android dialogue variable substitution");
        var fake=new FakeHandler();var calls=new List<(string path,JsonNode? body)>();
        fake.Handle=async req=>{
            string path=req.RequestUri!.PathAndQuery;var body=req.Content==null?null:JsonNode.Parse(await req.Content.ReadAsStringAsync());calls.Add((path,body));
            if(req.RequestUri.AbsolutePath=="/api/auth/login")return Json("""{"accessToken":"fake","refreshToken":"fake-refresh","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""");
            if(path=="/api/game/npcs/n1/talk")return Json("""{"npcSpawnId":"n1","dialogueId":"dlg","speakerText":"Welcome","isLanding":true,"choices":[{"id":"yes","label":"Accept"}]}""");
            if(path=="/api/game/npcs/n1/inspection")return Json("""{"npcSpawnId":"n1","displayName":"Instructor"}""");
            if(path.StartsWith("/api/game/nearby-players/remote/inspection?"))return Json("""{"characterId":"remote","appearanceVersion":"a","equipmentVisualVersion":"e","displayName":"Remote"}""");
            return Json("""{"npcSpawnId":"wrong"}""");
        };
        using var api=new GameApi("https://test.invalid",fake,"test-device");await api.LoginAsync("test@example.invalid","fake-password");
        var adapter=new ActorInteractionApi(api);
        await adapter.TalkAsync("n1",null,null,true,null,default);
        check(calls.Last().body!.Bool("landingOnly")&&calls.Last().body!.At("choiceId")==null,"NPC landing sends Android landingOnly request");
        await adapter.TalkAsync("n1","dlg","yes",false,"quest1",default);
        check(calls.Last().body.Str("dialogueId")=="dlg"&&calls.Last().body.Str("choiceId")=="yes"&&calls.Last().body.Str("objectiveKey")=="quest1"&&calls.Last().body.At("landingOnly")==null,"explicit NPC quest choice uses server dialogue, choice and objective IDs");
        check((await adapter.InspectAsync(npc,default)).Str("npcSpawnId")=="n1","NPC read-only inspection uses selected spawn");
        var other=new WorldActor("Remote",origin,"player","remote",AppearanceVersion:"a",EquipmentVersion:"e");
        check((await adapter.InspectAsync(other,default)).Str("characterId")=="remote"&&calls.Last().path.Contains("appearanceVersion=a&equipmentVisualVersion=e"),"nearby player inspection uses visual versions and target identity");
        try{await adapter.TalkAsync("wrong-target",null,null,true,null,default);throw new Exception("wrong actor accepted");}catch(System.IO.InvalidDataException){check(true,"NPC cross-target response rejected");}
    }
    private static async Task VillageNpcInteractionsAsync(Action<bool,string> check,UiCatalog catalog)
    {
        var village=VillageOverlay.Parse(JsonNode.Parse("""{"villageId":"village-1","status":"planned","revealState":"revealed","roadOriginLatitude":48.4284,"roadOriginLongitude":-123.3656,"roadBearingDegrees":90,"roadSide":"right","plots":[]}"""))!;
        const string payload="""{"story":{"villageId":"village-1","ownerUserId":"owner-1","isOwner":true,"serverTimeUtc":"2026-12-16T00:00:00Z","npcs":[{"npcStateId":"bramble-1","villageId":"village-1","npcDefinitionId":"npc.story.bramble.v1","displayName":"Bramble","presenceState":"active","isInteractable":true,"localXCm":0,"localYCm":0,"interactionRadiusCm":800,"questIndicator":"quest","markerAssetKey":"pet.titan","routeStartedAt":"2026-12-16T00:00:00Z","routeDefinitionJson":{"schemaVersion":1,"movementSpeedCmPerSecond":100,"waypoints":[{"xCm":0,"yCm":0,"idleMilliseconds":1000},{"xCm":200,"yCm":0,"idleMilliseconds":1000}]}},{"npcStateId":"trainer-1","villageId":"village-1","npcDefinitionId":"field_miner","displayName":"Village mining trainer","presenceState":"active","localXCm":500,"localYCm":200,"isInteractable":true,"interactionRadiusCm":800,"effectiveAppearance":{"hairStyle":7}},{"npcStateId":"hidden","villageId":"village-1","npcDefinitionId":"hidden","presenceState":"inactive","localXCm":0,"localYCm":0} ]}}""";
        var now=DateTimeOffset.Parse("2026-12-16T00:00:00Z").ToUnixTimeMilliseconds();var roster=VillageNpcRoster.Parse(village,JsonNode.Parse(payload)!,now);var actors=roster.Actors(now);var b=actors.First(a=>a.Id=="bramble-1");
        check(actors.Count==2&&b.VillageNpc?.IsBramble==true&&b.VisualAssetKey=="pet.titan"&&b.Npc?.Quest=="quest","separate village story roster preserves active Bramble and mentor identities");
        var refreshed=VillageNpcRoster.Parse(village,JsonNode.Parse(payload)!,now+187,roster);
        check(refreshed.SampleOffset==roster.SampleOffset,"village refresh latency does not reset the walking clock");
        var samples=Enumerable.Range(0,61).Select(i=> (i<30?roster:refreshed).Actors(now+1200+i*8).First(a=>a.Id==b.Id).Point).ToArray();
        check(samples.Zip(samples.Skip(1),(p,q)=>p.Distance(q)).All(d=>Math.Abs(d-.008)<.0005),"continuous village movement across a roster refresh at 8 ms intervals");
        var walking=roster.Actors(now+2000).First(a=>a.Id==b.Id);check(walking.Moving&&walking.Point.Distance(village.At(100,0))<.05,"Bramble follows server-clock local-centimetre route");
        using var map=new WorldMap(catalog,true){Position=village.Origin,Village=village,VillageNpcs=VillageNpcRoster.Parse(village,JsonNode.Parse(payload)!,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())};
        map.Measure(new Size(1200,800));map.Arrange(new Rect(0,0,1200,800));map.RefreshActorPositions(1000);var actor=map.FindActor("npc","bramble-1")!;
        var guidePlate=map.NpcNameplate(actor with{Npc=actor.Npc! with{Role="Nature Guide"}},map.ActorScreenPoint(actor));check(guidePlate.Role=="Nature Guide"&&guidePlate.Secondary!=null&&guidePlate.Bounds.Height==40,"Bramble uses the original two-line Nature Guide nameplate");
        var point=map.ActorScreenPoint(actor);map.PressAt(new Point(point.X,point.Y-18));check(map.HasSelection,"animated Bramble body is selectable using real map click geometry");
        map.ClearSelection();var trainer=map.FindActor("npc","trainer-1")!;var foot=map.ActorScreenPoint(trainer);map.PressAt(new Point(foot.X,foot.Y-70));check(map.HasSelection,"village trainer nameplate is selectable using real map click geometry");
        var calls=new List<(string path,JsonNode? body)>();var fake=new FakeHandler{Handle=async req=>{
            var path=req.RequestUri!.AbsolutePath;var body=req.Content==null?null:JsonNode.Parse(await req.Content.ReadAsStringAsync());calls.Add((path,body));
            if(path=="/api/auth/login")return Json("""{"accessToken":"fake","refreshToken":"fake-refresh","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""");
            if(path.StartsWith("/api/game/village/story/dialogue/"))return Json("""{"dialogue":{"villageId":"village-1","ownerUserId":"owner-1","npcDefinitionId":"npc.story.bramble.v1","dialogueKey":"story","dialogueVersion":2,"nodeKey":"greeting","choices":[{"choiceKey":"yes","label":"Continue"}],"progress":{"stateVersion":5}}}""");
            throw new Exception("Unexpected mock route "+path);
        }};using var api=new GameApi("https://test.invalid",fake,"test-device");await api.LoginAsync("mock@example.invalid","password");var adapter=new ActorInteractionApi(api);
        var node=await adapter.VillageDialogueAsync(b.VillageNpc!,null,null,default);check(calls.Last().path.EndsWith("/open")&&calls.Last().body.Str("ownerUserId")=="owner-1","Bramble village story open uses owner and definition identity");
        await adapter.VillageDialogueAsync(b.VillageNpc!,node,"yes",default);check(calls.Last().path.EndsWith("/choose")&&calls.Last().body.Int("expectedStoryStateVersion")==5&&calls.Last().body.Str("nodeKey")=="greeting"&&calls.Last().body.Str("choiceKey")=="yes","Bramble story choice uses authoritative dialogue and state versions");
    }
    private static async Task MapDeathPlaybackAsync(Action<bool,string> check,UiCatalog catalog)
    {
        var origin=new GeoPoint(48.4284,-123.3656);
        var info=CreatureActorInfo.Parse(JsonNode.Parse("""{"stateVersion":81,"lifeState":"alive","isSelectable":true}""")!);
        var slime=new WorldActor("Slime",origin,"creature","spawn-a",VisualAssetKey:"enemy.slime.green",Creature:info);
        var second=slime with { Id="spawn-b",Point=origin.Offset(80,0) };
        using var map=new WorldMap(catalog,true){Position=origin,Actors=[slime,second]};
        using var sprites=new CreatureSprites();
        check(info.StateVersion==81&&sprites.DeathDuration(slime.VisualAssetKey)==1500&&await sprites.PrimeAsync(slime.VisualAssetKey,"dead"),"green slime death uses the imported 1500 ms sheet");
        map.Measure(new Size(1440,900));map.Arrange(new Rect(0,0,1440,900));
        long start=Environment.TickCount64;
        map.RefreshActorPositions(start);
        check(map.SelectActor(slime),"living enemy can be selected before map death");
        map.DefeatCreature("SPAWN-A",start);
        var death=map.DeathFor(slime.Id)!;
        check(death!=null&&!map.HasSelection&&!map.SelectActor(slime)&&map.FindActor("creature",slime.Id)==null&&
            map.HitActor(map.RadialScreenCenter(slime))==null&&map.RadarActors.Single().Id==second.Id,"victory clears target, hit area and radar without hiding another spawn of the same species");
        var frame=new System.Windows.Media.DrawingGroup();
        using(var dc=frame.Open())sprites.Draw(dc,slime,new Point(100,100),death);
        check(!frame.Bounds.IsEmpty,"map death renders the actual imported sprite");
        var actor=slime with {Id="SPAWN-A",Creature=info with{LifeState="defeated",StateVersion=82}};
        map.Actors=[actor,second];
        check(ReferenceEquals(death,map.DeathFor(slime.Id)),"defeated server refresh preserves the running animation");
        var clock=new MapDeath(slime,start,1500);
        check(clock.Frame(start+50,19)==0&&clock.Frame(start+800,19)==9&&clock.Frame(start+1549,19)==18&&
            clock.Frame(start+1550,19)==-1&&clock.Frame(start+4550,19)==-1,"death starts when decoded, plays through the last frame once and never wraps");
        map.RefreshActorPositions(Environment.TickCount64+2000);
        check(map.DeathFor(slime.Id)==null,"map removes the death sprite after one authored duration");
        map.Actors=[];map.Actors=[actor];map.Actors=[slime];
        check(map.DeathFor(slime.Id)==null&&map.Actors.Count==0,"cell gaps, old alive versions and repeated defeated markers cannot replay a kill");
        map.Actors=[actor with{Creature=info with{LifeState="respawning",StateVersion=83}}];
        check(map.Actors.Count==0&&map.DeathFor(slime.Id)==null,"respawning marker stays hidden");
        var returned=slime with{Creature=info with{StateVersion=84}};
        map.Actors=[returned];map.RefreshActorPositions(Environment.TickCount64);
        check(map.RadarActors.Single()==returned&&map.SelectActor(returned),"new authoritative life is visible and selectable again");
        map.Actors=[actor with{Creature=info with{LifeState="defeated",StateVersion=85}}];
        check(!map.HasSelection&&map.DeathFor(slime.Id) is {} next&&!ReferenceEquals(next,death),"new death on a later life plays once even when observed outside combat");
    }
    private static async Task MixedCreatureRenderingAsync(Action<bool,string> check,UiCatalog catalog)
    {
        var origin=new GeoPoint(48.4284,-123.3656);
        var keys=new[]{"enemy.slime.green","enemy.bird.toucan","enemy.bird.snow","enemy.goby.mad","enemy.wolf.gray","enemy.bear.grizzly"};
        var enemies=keys.Select((key,i)=>new WorldActor(key,origin.Offset((i-2)*8,12),"creature","enemy-"+i,Appearance:new JsonObject(),VisualAssetKey:key,Creature:new(true,24,"",false))).ToArray();
        var npc=new WorldActor("Resident",origin.Offset(-4,4),"npc","npc",SpineAvatar.PreviewAppearance,Npc:new("Resident","",12,true,true,"none"));
        var visitor=new WorldActor("Visitor",origin.Offset(4,4),"player","player",SpineAvatar.PreviewAppearance);
        using var map=new WorldMap(catalog,true){Position=origin,Appearance=SpineAvatar.PreviewAppearance,Actors=enemies.Append(npc).Append(visitor).ToArray()};
        map.Measure(new Size(1440,900));map.Arrange(new Rect(0,0,1440,900));await map.PrimeAsync();
        // The same scheduler that previously queued every selectable enemy
        // for the humanoid Spine worker must still animate both characters.
        for(int i=0;i<8;i++)await map.RefreshAmbientAvatarAsync(Environment.TickCount64+20000+i*2000);
        check(map.ActorFrame(npc)!=null&&map.ActorFrame(visitor)!=null,"mixed enemy roster retains NPC and player humanoid animation");
        check(enemies.All(a=>map.ActorFrame(a)==null),"selectable enemies never enter the humanoid avatar cache, even with an appearance object");
        foreach(var enemy in enemies){
            var drawing=new System.Windows.Media.DrawingGroup();
            bool drawn=false;
            // The render lane loads decoded sheets asynchronously. A first
            // paint can happen while a different sprite load is in flight.
            for(int attempt=0;attempt<100&&!drawn;attempt++){
                drawing=new System.Windows.Media.DrawingGroup();
                using(var dc=drawing.Open())drawn=map.DrawActorVisual(dc,enemy,new Point(70,100));
                if(!drawn)await Task.Delay(25);
            }
            IEnumerable<System.Windows.Media.ImageDrawing> Images(System.Windows.Media.Drawing d)=>d is System.Windows.Media.ImageDrawing i?[i]:d is System.Windows.Media.DrawingGroup g?g.Children.SelectMany(Images):[];
            var image=Images(drawing).SingleOrDefault()?.ImageSource as System.Windows.Media.Imaging.BitmapSource;
            // Sprite sheet crop retains its original 160px square frame;
            // the humanoid worker instead returns 160x144.
            check(drawn&&image?.PixelWidth==160&&image.PixelHeight==160,"actual map draws original creature sprite: "+enemy.VisualAssetKey+$" drawn={drawn}, children={string.Join(",",drawing.Children.Select(x=>x.GetType().Name))}, frame={image?.PixelWidth}x{image?.PixelHeight}");
        }
        check(map.SelectActor(enemies[2])&&ActorRadialMenu.Actions(enemies[2],origin).Any(a=>a.Id=="engage"&&a.Enabled),"restored creature sprites retain combat radial selection");
    }
    private static async Task DenseVillageActorsAsync(Action<bool,string> check,UiCatalog catalog)
    {
        // Android's dense-village regression: the class mentors follow the
        // merchants/trainers in the server roster, so they must not be excluded
        // by a continuous-animation budget. All coordinates here are synthetic.
        var village=VillageOverlay.Parse(JsonNode.Parse("""{"villageId":"crowded-village","status":"planned","revealState":"revealed","roadOriginLatitude":48.4284,"roadOriginLongitude":-123.3656,"roadBearingDegrees":90,"roadSide":"right","plots":[]}"""))!;
        var mentors=new[]{("hunter_mentor_mara_thornpath","Mara Thornpath"),("mage_mentor_maelis_threadseer","Maelis Threadseer"),("warrior_mentor_orrin_linewarden","Orrin Linewarden"),("priest_mentor_elowen_waylight","Elowen Waylight"),("paladin_mentor_garran_brightward","Garran Brightward"),("bard_mentor_seren_chordwell","Seren Chordwell"),("necromancer_mentor_veyra_ashveil","Veyra Ashveil"),("chloromancer_mentor_liora_greenwake","Liora Greenwake")};
        var residents=Enumerable.Range(0,14).Select(i=>($"resident-{i}",$"Resident {i+1}")).Concat(mentors).ToArray();
        var entries=new JsonArray();long now=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        for(int i=0;i<residents.Length;i++){
            var(id,name)=residents[i];var appearance=SpineAvatar.PreviewAppearance;appearance["hairStyle"]=i%12;appearance["topStyle"]=i%15;
            int x=(i%6-3)*1800,y=(i/6-1)*1800;
            string role=i<14?"Village Resident":System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Split('_')[0])+" Mentor";
            entries.Add(new JsonObject{["npcStateId"]="state-"+id,["npcDefinitionId"]=id,["displayName"]=name,["role"]=role,["villageId"]=village.Id,["presenceState"]="active",["localXCm"]=x,["localYCm"]=y,["isInteractable"]=true,["interactionRadiusCm"]=1200,["effectiveAppearance"]=appearance});
        }
        // A compact row still belongs to the validated enclosing village.
        ((JsonObject)entries[^1]!).Remove("villageId");
        var foreign=(JsonObject)entries[0]!.DeepClone();foreign["npcStateId"]="wrong-village";foreign["villageId"]="different";entries.Add(foreign);
        var roster=VillageNpcRoster.Parse(village,new JsonObject{["story"]=new JsonObject{["villageId"]=village.Id,["ownerUserId"]="preview-owner",["isOwner"]=true,["npcs"]=entries}},now);
        var actors=roster.Actors(now);check(actors.Count==22&&mentors.All(m=>actors.Any(a=>a.VillageNpc?.DefinitionId==m.Item1)),"crowded village roster retains every Android class mentor after fourteen ordinary residents");
        using var map=new WorldMap(catalog,true){Position=village.Origin,Village=village,VillageNpcs=roster};
        map.Measure(new Size(1440,900));map.Arrange(new Rect(0,0,1440,900));map.RefreshActorPositions(Environment.TickCount64);
        // Exercise the production scheduler at one call per map tick.
        var firstTick=Environment.TickCount64;
        for(int i=0;i<2;i++)if(!await map.RefreshAmbientAvatarAsync(firstTick+i*33))throw new Exception("Dense village avatar render failed: "+SpineAvatar.Error);
        var firstPoses=actors.Select(map.ActorFrame).ToArray();
        check(firstPoses.All(frame=>frame!=null),"all 22 villagers receive a first pose in two map ticks");
        await Task.Delay(100);
        var later=firstTick+132;
        for(int i=0;i<2;i++)await map.RefreshAmbientAvatarAsync(later+i*33);
        check(actors.Select((actor,index)=>!ReferenceEquals(firstPoses[index],map.ActorFrame(actor))).All(updated=>updated),
            "all 22 villagers refresh their poses across two due animation ticks");
        byte[] PosePixels(System.Windows.Media.Imaging.BitmapSource frame){
            var pixels=new byte[frame.PixelWidth*frame.PixelHeight*4];
            frame.CopyPixels(pixels,frame.PixelWidth*4,0);
            return pixels;
        }
        check(actors.Select((actor,index)=>!PosePixels(firstPoses[index]!).SequenceEqual(PosePixels(map.ActorFrame(actor)!))).All(changed=>changed),
            "the Spine renderer advances each villager's animation between poses");
        bool VisibleFrame(WorldActor a){var frame=map.ActorFrame(a);if(frame==null)return false;var pixels=new byte[frame.PixelWidth*frame.PixelHeight*4];frame.CopyPixels(pixels,frame.PixelWidth*4,0);return pixels.Where((b,i)=>i%4==3&&b>16).Count()>150;}
        check(actors.All(VisibleFrame),"every crowded-village resident receives a visible Spine avatar frame");
        check(mentors.All(m=>VisibleFrame(actors.Single(a=>a.VillageNpc?.DefinitionId==m.Item1))),"all eight class mentors render actual animated humanoid artwork beyond the previous twelve-actor limit");
        check(actors.Where(a=>mentors.Any(m=>m.Item1==a.VillageNpc?.DefinitionId)).All(a=>map.NpcNameplate(a,map.ActorScreenPoint(a)).Role.EndsWith(" Mentor")),"all eight class mentors display their server-provided role in the nameplate");
        await map.PrimeTerrainAsync(1440,900);
        var snapshot=new System.Windows.Media.Imaging.RenderTargetBitmap(1440,900,96,96,System.Windows.Media.PixelFormats.Pbgra32);snapshot.Render(map);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(snapshot));using var stream=File.Create(Path.Combine(AppContext.BaseDirectory,"smoke-dense-village.png"));png.Save(stream);
    }
    private static void CheckCameraAndLayout(Action<bool, string> check, UiCatalog catalog)
    {
        using var map = new WorldMap(catalog, true);
        var player = map.Position; var center = new Point(500, 400);
        check(map.Project(player, center) == center, "camera initially follows player");
        map.PanBy(new Vector(100, -60));
        var projected = map.Project(player, center);
        check(!map.IsFollowingPlayer && map.Position == player && (projected - (center + new Vector(100, -60))).Length < .001, "map pan is camera-only, never moves player");
        var anchor = map.CameraPixel;
        map.ChangeZoom(1);
        check((map.CameraPixel - new Point(anchor.X * 2, anchor.Y * 2)).Length < .001, "zoom preserves detached camera location");
        map.Position = player.Offset(10, 10);
        check(!map.IsFollowingPlayer && map.Project(map.Position, center) != center, "movement does not snap detached camera");
        map.CenterCamera();
        check(map.IsFollowingPlayer && map.Project(map.Position, center) == center, "recenter restores follow without changing player location");
        var path = Path.Combine(AppContext.BaseDirectory, "self-test-layout.json");
        var prefs = new LayoutPreferences(path);
        prefs.Save(new Dictionary<string, Point> { ["Inventory"] = new(123, 245), ["unknown"] = new(12, 34) });
        var loaded = prefs.Load();
        check(loaded.Count == 1 && loaded["Inventory"] == new Point(123, 245), "panel layout persists without unrelated game state");
        File.WriteAllText(path, "invalid settings");
        check(prefs.Load().Count == 0, "corrupt layout file safely resets");
        File.Delete(path);
    }

    private static async Task LoginUiAsync(Action<bool, string> check)
    {
        static IEnumerable<DependencyObject> Descendants(DependencyObject element)
        {
            yield return element;
            foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
                foreach (var descendant in Descendants(child)) yield return descendant;
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        var pending = new TaskCompletionSource<HttpResponseMessage>();
        var requests = 0;
        var handler = new FakeHandler { Handle = async req =>
        {
            switch (req.RequestUri!.AbsolutePath)
            {
                case "/api/auth/login":
                    requests++;
                    var payload = JsonNode.Parse(await req.Content!.ReadAsStringAsync());
                    check(payload.Str("password") == "test-password-edited", "button submits the edited password exactly");
                    return requests == 1 ? await pending.Task : Json("""{"accessToken":"test-token","refreshToken":"test-refresh","accessTokenExpiresAt":"2099-01-01T00:00:00Z"}""");
                case "/api/auth/me": return Json("""{"emailConfirmed":true,"displayName":"Test"}""");
                case "/api/game/characters": return Json("""{"characters":[{"characterId":"test","name":"Test adventurer","status":"active"}]}""");
                default: throw new Exception("Unexpected mock request: " + req.RequestUri.AbsolutePath);
            }
        }};
        using var api = new GameApi("https://test.invalid", handler, "test-device");
        var window = new MainWindow(api);
        window.ShowLogin();
        var nodes = Descendants(window).ToArray();
        var field = nodes.OfType<PasswordField>().Single();
        var masked = Descendants(field).OfType<PasswordBox>().Single();
        var visible = Descendants(field).OfType<TextBox>().Single();
        var eye = Descendants(field).OfType<Button>().Single();
        var email = nodes.OfType<TextBox>().Single(x => x.Name == "LoginEmail");
        var status = nodes.OfType<TextBlock>().Single(x => x.Name == "LoginStatus");
        var submit = nodes.OfType<Button>().Single(x => x.Name == "LoginSubmit");
        check(!field.IsRevealed && visible.Visibility == Visibility.Collapsed, "password hidden by default");
        Click(submit);
        check(requests == 0 && status.Text.Contains("Enter your email"), "empty login explains required fields");
        email.Text = "test@example.invalid"; masked.Password = "test-password";
        Click(eye);
        check(field.IsRevealed && field.Password == "test-password" && masked.Password.Length == 0, "eye reveals password without duplicating it into the hidden control");
        visible.Text += "-edited"; Click(eye);
        check(!field.IsRevealed && field.Password == "test-password-edited" && visible.Text.Length == 0, "eye re-masks edited password and clears plaintext input");
        Click(submit);
        check(!submit.IsEnabled && status.Text.Contains("Connecting"), "sign-in click immediately displays connection progress");
        pending.SetException(new HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known."));
        for (int i = 0; i < 100 && !submit.IsEnabled; i++) await Task.Delay(10);
        check(submit.IsEnabled && status.Text.Contains("Windows could not resolve test.invalid") && field.Password == "test-password-edited", "DNS failure is visible and retry preserves credentials");
        Click(submit);
        for (int i = 0; i < 100 && !submit.IsEnabled; i++) await Task.Delay(10);
        check(requests == 2 && Descendants(window).OfType<TextBlock>().Any(x => x.Text == "Welcome back, Test"), "retry reaches game home after loading the roster with a successful mock session");
        check(field.Password.Length == 0, "successful sign-in clears password controls");
        api.ClearSession();
    }
    internal static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    internal sealed class FakeHandler : HttpMessageHandler
    {
        public Func<HttpRequestMessage, Task<HttpResponseMessage>> Handle { get; set; } = _ => throw new InvalidOperationException();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Handle(request);
    }
}







