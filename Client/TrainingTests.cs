using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckTraining(Action<string,int,int> render){
        if(!preview||map==null)throw new InvalidOperationException();
        var saved=api;var village=map.Village;var roster=map.VillageNpcs;
        static void Verify(bool ok,string step){if(!ok)throw new InvalidOperationException("Training / "+step);}
        async Task Capture(string id){
            LayoutMerc();positionCoach?.Invoke();LayoutMerc();
            foreach(var a in TutorialParts(root).OfType<AnimatedAvatar>().ToArray())await a.PrimeAsync();
            render("smoke-training-"+id+".png",1440,900);
        }
        Button? Find(DependencyObject? scope,string tag)=>PracticeButtons(scope).FirstOrDefault(b=>Equals(b.Tag,"ui."+tag));
        void Click(DependencyObject? scope,string tag){
            LayoutMerc();var b=Find(scope,tag)??throw new InvalidOperationException("Training button missing "+tag);
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        void Read(){
            for(int i=0;i<50;i++){
                LayoutMerc();positionCoach?.Invoke();LayoutMerc();
                if(Find(coach,"next")==null)return;
                Click(coach,"next");
            }
            throw new InvalidOperationException("Training script did not end");
        }
        var requests=new List<string>();int actions=0;
        JsonObject Round(int step){
            var moves=new JsonArray();
            foreach(var id in new[]{"hunter_read_the_sign","hunter_take_the_gap","hunter_trick_shot","hunter_pet_commands","hunter_recall_companion","hunter_loose_arrow","training_tonic"})
                moves.Add(new JsonObject{["name"]=EquipmentRequirements.Humanize(id.Replace("hunter_","")),["id"]=id,["hint"]="Use the highlighted move."});
            return new(){["moves"]=moves,["token"]="test-"+step,["classId"]="hunter",["name"]="Hunter",["mode"]="guided",["mentor"]="Morgan",
                ["mentorId"]="mentor",["principle"]="Watch your companion.",["health"]=step==0?55:85,["mana"]=0,["target"]=step<2?90:0,
                ["targetMax"]=90,["requiredSlot"]=step==0?6:3,["heavy"]=step==1,["step"]=step,["questActive"]=true,["meter"]="Opening",["feedback"]="Ready",
                ["reward"]=step==2?new JsonObject{["classExperienceAwarded"]=250,["goldAwarded"]=50}:null};
        }
        var handler=new SelfTest.FakeHandler{Handle=async req=>{
            string path=req.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"demo"}""");
            if(path=="/api/game/combat/definitions")return SelfTest.Json("""{"abilities":[]}""");
            var body=JsonNode.Parse(await req.Content!.ReadAsStringAsync())!;
            requests.Add(path+" "+body.ToJsonString());
            if(path.EndsWith("/start"))return SelfTest.Json(Round(0).ToJsonString());
            if(++actions==1)throw new System.Net.Http.HttpRequestException("Training connection lost.");
            return SelfTest.Json(Round(actions-1).ToJsonString());
        }};
        using var mock=new GameApi("https://test.invalid",handler,"training");
        try{
            await mock.LoginAsync("fixture@example.invalid","fixture");api=mock;
            var data=JsonNode.Parse("""{"villageId":"yard","status":"planned","revealState":"revealed","roadBearingDegrees":90,"roadSide":"right","templateKey":"village.standard_roadside.v1","plots":[{"plotKey":"profession_hall","plotKind":"service_building","serviceRole":"profession_trainers_placeholder","localXCm":-800,"localYCm":450,"widthCm":800,"depthCm":1200}]}""")!;
            data["roadOriginLatitude"]=map.Position.Latitude;data["roadOriginLongitude"]=map.Position.Longitude;
            var story=JsonNode.Parse("""{"villageId":"yard","ownerUserId":"user","isOwner":false}""")!;
            map.Village=VillageOverlay.Parse(data)!;
            Verify(VillageNpcRoster.Parse(map.Village,story,0).Dummy==null,"visitor");
            story["isOwner"]=true;map.VillageNpcs=VillageNpcRoster.Parse(map.Village,story,0);
            var actor=map.VillageNpcs.Dummy!;map.RefreshActorPositions(Environment.TickCount64);
            Verify(actor.Point.Distance(map.Village.At(-800,-650))<.01&&CanTrain(actor)&&map.SelectActor(actor),"anchor");
            Verify(!ActorRadialMenu.Actions(actor,actor.Point.Offset(0,14))[0].Enabled,"outside range");
            await Capture("yard");TrainingModes(actor);await Capture("modes");
            Click(tradePrompt,"option");
            for(int i=0;i<100&&coach==null&&combatView==null;i++)await Task.Delay(10);
            Verify(coach!=null&&combatView!=null,"guided start "+string.Join(",",requests));
            await Capture("guide");Read();
            Verify(coach!=null&&combatView!.PracticeTarget("",0)?.IsEnabled==false,"required gate");
            training!.Use(0);Verify(actions==0,"no bypass");
            training.Options();await Capture("options");Click(tradePrompt,"negative");
            void Hit(FrameworkElement node){
                LayoutMerc();positionCoach?.Invoke();LayoutMerc();
                var pt=node.TranslatePoint(new Point(node.ActualWidth/2,node.ActualHeight/2),root);
                // RenderSmokeAsync has no PresentationSource. InputHitTest filters
                // disconnected visuals by IsVisible, even when arranged and painted.
                DependencyObject? hit=null;
                VisualTreeHelper.HitTest(root,
                    o=>o is UIElement e&&(!e.IsHitTestVisible||e.Visibility!=Visibility.Visible)?
                        HitTestFilterBehavior.ContinueSkipSelfAndChildren:HitTestFilterBehavior.Continue,
                    r=>{hit=r.VisualHit;return HitTestResultBehavior.Stop;},new PointHitTestParameters(pt));
                var path=new List<string>();
                for(var p=hit;p!=null;p=VisualTreeHelper.GetParent(p))path.Add(p.GetType().Name+"/"+(p as FrameworkElement)?.Tag);
                Verify(node.IsEnabled&&hit!=null&&(hit==node||node.IsAncestorOf(hit)),"action focus hit testing "+node.Tag+
                    " at "+pt+" enabled "+node.IsEnabled+" visual "+string.Join(" ",path));
            }
            Hit(combatView!.PracticeTarget("",6)!);
            training.Use(6);Read();await Capture("tonic");
            void Confirm(string key){
                Verify(combatView!.PracticeTarget(key) is Button b&&LiveBounds(b)!=null&&b.IsEnabled,key);
                Hit(combatView.PracticeTarget(key)!);
                ((Button)combatView.PracticeTarget(key)!).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Read();
            }
            Confirm("potion");training.Advance(3000,true);Verify(tradePrompt==null,"paused");
            training.Advance(3000,false);await Capture("retry");Click(tradePrompt,"positive");Read();
            training.Advance(3000,false);Read();training.Advance(1000,false);Read();
            training.Use(3);Read();await Capture("command");Confirm("command");training.Advance(3000,false);
            await Capture("victory");
            Verify(requests.Count==4&&requests[1]==requests[2]&&requests[1].Contains("training_tonic")&&requests.Last().Contains("hunter_pet_commands")&&
                requests.All(x=>x.StartsWith("/api/game/objectives/training/")),"isolated retry and companion command");
            Click(tradePrompt,"positive");Verify(!CombatOwnsInput&&coach==null,"leave");
            npcTarget=map.Actors.First(a=>a.Kind=="npc");OpenPanel("NPC");
            var receipt=JsonNode.Parse("""{"reward":{"classUnlock":{"classId":"hunter","className":"Hunter"}},"availableQuests":[{"status":"available","objectiveKey":"training_hunter","title":"First Lessons"}]}""")!;
            RenderNpcTalk(receipt);await Capture("mentor");
            receipt["isReplay"]=true;RenderNpcTalk(receipt);LayoutMerc();
            Verify(!PracticeButtons(panelHosts["NPC"]).Any(b=>b.Content?.ToString()=="First Lessons"),"no replay offer");
            ClosePanel("NPC");
        }finally{
            training?.Dispose();training=null;api=saved;map.Village=village;map.VillageNpcs=roster;map.ClearSelection();map.RefreshActorPositions(Environment.TickCount64);
        }
    }
}
