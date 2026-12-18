using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    Training? training;
    static readonly string[] modes=["guided","class","practice"];
    internal static IEnumerable<Button> PracticeButtons(DependencyObject? node)=>TutorialParts(node).OfType<Button>();
    bool CanTrain(WorldActor actor)=>!CombatOwnsInput&&indoor==null&&run==null&&map is {Spectral:false}&&
        map.VillageNpcs?.Dummy==actor&&actor.DummyRadius>0&&map.Position.Distance(actor.Point)<=actor.DummyRadius&&
        (villageWalk==null||!villageWalk.Paused&&villageWalk.ServerPosition.Distance(actor.Point)<=actor.DummyRadius);
    void TrainingModes(WorldActor actor){
        map?.ClearSelection();held.Clear();
        void Start(int index){
            if(!CanTrain(actor)){ShowInteractionNotice("Move closer to the training dummy.");return;}
            if(preview&&! (api?.IsOfflineFixture==true)){ShowInteractionNotice("Training requires a signed-in character.");return;}
            EndLesson();ClearSocialNotice();chat?.Suspend();
            training=new Training(this,actor,modes[index]);_=training.Start();
        }
        TrainingDialog("ui1233","Training Dummy \u2022 "+sheet.At("currentClass").Str("className","Practice"),
            "Train as your active class with borrowed supplies. Change class first to practise another. Accept First Lessons from your mentor to earn EXP and 50 gold once per class.",
            ["Guided Training \u2022 Start with the basics","Class Training \u2022 Skip the basics","Free Practice \u2022 No hints or rewards","Leave"],
            i=>{if(i<3)Start(i);});
    }
    void TrainingDialog(string id,string title,string message,string[] options,Action<int>? choose=null,
        params (string Role,string Label,Action Run)[] buttons){
        CloseTradePrompt();
        var frame=catalog.Node(CoachDoc,id)!.DeepClone();
        var scene=frame.Str("when");var ui=new SharedUi(catalog,CoachDoc,"Phone",scene);
        ui.Values["ui.title"]=title;ui.Values["ui.message"]=message;
        var width=ui.Box(frame,PhoneW,PhoneH)!.Value.Width;
        var cells=frame.Rows("children").ToArray();
        var content=new List<JsonNode>();
        double shift=0;
        foreach(var cell in cells){
            var binding=cell.Str("binding");cell["y"]=cell.Num("y")+shift;
            if(binding=="ui.option"){
                var stride=cell.Num("h")+8;
                for(int i=0;i<options.Length;i++){
                    int index=i;var copy=cell.DeepClone();copy["y"]=cell.Num("y")+i*stride;
                    var row=new SharedUi(catalog,CoachDoc,"Phone",scene);
                    row.Values[binding]=options[i];row.Actions[binding]=()=>{CloseTradePrompt();choose?.Invoke(index);};
                    ui.RowScopes[copy]=row;content.Add(copy);
                }
                shift+=stride*(options.Length-1);continue;
            }
            if(binding is "ui.message" or "ui.title"){
                var text=SharedUi.Text(cell,ui.Values[binding]);
                text.Measure(new Size(ui.Box(cell,width,frame.Num("h"))!.Value.Width,double.PositiveInfinity));
                double extra=Math.Max(0,Math.Ceiling(text.DesiredSize.Height)+8-cell.Num("h"));
                cell["h"]=cell.Num("h")+extra;shift+=extra;
            }
            content.Add(cell);
        }
        frame["h"]=frame.Num("h")+shift;
        ui.Collections[frame.Str("id")]=()=>content;
        foreach(var (key,label,run) in buttons){
            ui.Values["ui."+key]=label;ui.Actions["ui."+key]=()=>{CloseTradePrompt();run();};
        }
        ShowPrompt(ui,frame);Panel.SetZIndex(tradePrompt!,2100);
    }

    sealed class Training(MainWindow h,WorldActor actor,string initialMode):IDisposable
    {
        const string Route="/api/game/objectives/training/";
        readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(75)};
        readonly CancellationTokenSource stop=CancellationTokenSource.CreateLinkedTokenSource(h.worldLifetime!.Token);
        readonly List<LevelUpNotice.Award> awards=[];
        readonly int[] cooldown=new int[7],max=new int[7];
        string mode=initialMode,feedback="";
        JsonNode definitions=new JsonObject(),session=new JsonObject();
        JsonNode? learned,mentor;
        TrainingRound? round;
        CombatView? View=>h.combatView;
        long last;
        int ticket,elapsed,duration,recovery,recoveryMax,queued=-1,selected=-1,sequence;
        bool pending,guiding,disposed,ownsPrompt;
        Action? response,resume;
        internal void KeyPress(Key key){
            if(h.tradePrompt!=null){if(key==Key.Escape&&resume!=null)Continue();return;}
            if(View?.PromptOpen==true){if(key==Key.Escape)View.ClosePracticeInfo();return;}
            if(key==Key.Escape){Options();return;}
            if(h.coach!=null||pending)return;
            int slot=CombatView.HotkeySlot(key);if(slot>=0)Use(slot);
        }
        void Continue(){h.CloseTradePrompt();var action=resume;resume=null;action?.Invoke();}
        void RemoveStage(){
            timer.Stop();timer.Tick-=Pulse;
            h.HideCoach();if(ownsPrompt)h.CloseTradePrompt();ownsPrompt=false;
            h.combatView?.Dispose();h.combatView=null;
            if(h.combatOverlay!=null)h.root.Children.Remove(h.combatOverlay);
            h.combatOverlay=null;
        }
        public void Dispose(){
            if(disposed)return;
            disposed=true;ticket++;stop.Cancel();stop.Dispose();RemoveStage();h.audio.Music(h.closing?"":"music_reborn");
        }
        void Leave(){
            if(disposed)return;
            Dispose();h.training=null;h.held.Clear();h.Focus();
            if(awards.Count>0)h.levelUp?.Enqueue(awards,()=>h.audio.WorldEffect("level_up"));
            if(!h.preview&&h.worldLifetime!=null){
                _=h.RefreshQuestsAsync(true);_=h.RefreshGoldAsync(true);
                _=h.RefreshAfterRewardAsync(h.worldGeneration,h.worldLifetime.Token);
            }
        }
        internal async Task Start(){
            if(disposed)return;
            if(!h.preview&&(h.map?.VillageNpcs?.Dummy is not {} live||live.Id!=actor.Id||h.map.Position.Distance(live.Point)>live.DummyRadius)){Leave();return;}
            RemoveStage();round=null;pending=true;guiding=false;resume=response=null;
            Array.Clear(cooldown);Array.Clear(max);queued=selected=-1;elapsed=recovery=recoveryMax=sequence=0;
            int request=++ticket;var token=stop.Token;h.audio.Music("music_battle_regular");
            ownsPrompt=true;
            h.TrainingDialog("ui1233","Training","Preparing the training yard...",["Leave"],_=>Leave());
            Panel.SetZIndex(h.tradePrompt!,2100);
            async Task<JsonNode?> Read(string path){
                try{return await h.api!.GetAsync(path,token);}catch(Exception){return null;}
            }
            try{
                var catalogue=Read("/api/game/combat/definitions");
                var data=await h.api!.PostAsync(Route+"start",new{mode},token);
                if(disposed||ticket!=request)return;
                round=new(data);mode=data.Str("mode",mode);
                definitions=await catalogue??new JsonObject();
                if(disposed||ticket!=request)return;
                if(round.Class=="bard"){
                    var book=await Read("/api/game/abilities/active");
                    learned=book.At("snapshot")??book;
                }
                if(disposed||ticket!=request)return;
                var list=definitions.At("abilities") as JsonArray;
                if(list==null){list=new JsonArray();definitions["abilities"]=list;}
                foreach(var m in round.Moves){
                    void Ensure(string key,string name){
                        if(key==""||list.OfType<JsonNode>().Any(n=>n.Str("id")==key))return;
                        list.Add(new JsonObject{["id"]=key,["displayName"]=name,["description"]=m.Str("hint"),["iconKey"]=key});
                    }
                    Ensure(m.Str("id"),m.Str("name"));Ensure(TrainingRound.Focus(m.Str("id")),"Focus Target");
                }
                mentor=h.map?.VillageNpcs?.Actors(Environment.TickCount64).FirstOrDefault(a=>
                    a.VillageNpc?.DefinitionId==data.Str("mentorId")||a.Id==data.Str("mentorId")||a.Name==data.Str("mentor"))?.Appearance;
                h.CloseTradePrompt();pending=false;
                h.combatView=new CombatView(h.catalog,h.MyCharacterId,definitions,
                    p=>{if(selected>=0&&p.Str("participantId")==TrainingRound.Player&&View?.PracticeTarget("player")!=null&&
                        TrainingRound.ChooseAlly(round.Moves[selected].Str("id"),Def(round.Moves[selected].Str("id"))))Confirm();},
                    Use,Options,()=>h.map!.Appearance,_=>Confirm(),()=>DateTimeOffset.UnixEpoch.AddMilliseconds(elapsed),()=>learned,audio:h.audio){
                    Practice=Slot,PracticeHelp=id=>round.Moves.FirstOrDefault(m=>m.Str("id")==id).Str("hint")+"\n\n"};
                h.MountCombat();feedback=round.Required<0?"Free Practice \u2022 No rewards. Hold a move for details.":data.Str("feedback");
                Project(-1);Draw();h.root.UpdateLayout();
                last=Environment.TickCount64;timer.Tick+=Pulse;timer.Start();
                if(round.Complete)Victory();else if(round.Required>=0)Coach("intro",Guide);
            }catch(Exception ex){if(!disposed&&ticket==request){pending=false;Failure(ex,()=>_=Start());}}
        }
        JsonNode? Def(string id)=>definitions.Rows("abilities").FirstOrDefault(a=>a.Str("id")==id);
        (bool,double,double,bool) Slot(int i){
            if(i==7)return(true,0,0,false);
            var left=Math.Max(cooldown[i],recovery);
            return(!pending&&!guiding&&round!.Available(i),left/1000d,Math.Max(max[i],recoveryMax)/1000d,i==queued);
        }
        void Project(int slot){
            elapsed=0;
            session=round!.Project(h.MyCharacterId,h.character.Str("name","You"),h.sheet.At("currentClass").Int("level",1),
                h.map!.Appearance,definitions,learned,slot,out duration);
        }
        void Draw()=>View?.Update(session,TrainingRound.Dummy,TrainingRound.Player,feedback,true,pending);
        void Guide(){
            if(round!.Required<0){Coach("free_finish",Draw);return;}
            void Prompt()=>Coach("required_action",Draw,pinned:View!.PracticeTarget("",round.Required));
            Coach("before_action",()=>{if(round.Heavy)Coach("heavy_warning",Prompt,pinned:View!.PracticeTarget("enemy_cast"));else Prompt();});
        }
        void Coach(string trigger,Action done,JsonNode? move=null,FrameworkElement? pinned=null,int lastSlot=-1){
            var s=round!;move??=s.Moves.ElementAtOrDefault(s.Required);
            var query=s.Data.DeepClone();query["classId"]=s.Class;
            var frames=h.Book.Combat(trigger,query,move.Str("id"),s.Matches);
            int page=0;
            void Next(){
                if(disposed||s!=round)return;
                if(page==frames.Length){h.HideCoach();done();return;}
                var f=frames[page++];var key=f.Str("target");bool act=f.Bool("action");
                FrameworkElement? Target()=>act?pinned:key switch{
                    "warning" or "interaction" or "required_slot" or "player_cast"=>pinned??View?.PracticeTarget(key),
                    "last_slot"=>View?.PracticeTarget("",lastSlot),_=>View?.PracticeTarget(key)};
                var title=s.Expand(LifetimeProgress.FieldText(f,"title",$"{s.Data.Str("mentor")} \u2022 {page}/{frames.Length}"),move);
                h.ShowCoach(f,title,s.Expand(f.Str("text"),move),LifetimeProgress.FieldText(f,"button","Next"),
                    act?null:Next,Options,Options,()=>h.LiveBounds(Target()),mentor??SpineAvatar.PreviewAppearance,true);
            }
            Next();
        }
        internal void Use(int i){
            if(i==7){Options();return;}
            if(pending||guiding||round==null||!round.Available(i)||View==null||View.PromptOpen||h.tradePrompt!=null)return;
            if(cooldown[i]>recovery){feedback=round.Moves[i].Str("name")+" is cooling down.";Draw();return;}
            View.ClosePracticeChoices();selected=i;var move=round.Moves[i];string id=move.Str("id");
            void Target(string trigger,string key){
                h.root.UpdateLayout();
                if(round.Required>=0)Coach(trigger,Draw,move,View.PracticeTarget(key));
            }
            if(i==6){
                View.ShowBag([new JsonObject{["inventoryItemId"]="training_tonic",["name"]="Practice healing potion",
                    ["quantity"]=1,["iconKey"]="inventory.consumable.minor_healing_tonic"}],_=>Confirm());
                Target("tonic_target","potion");
            }else if(TrainingRound.Focus(id) is {Length:>0} focus){
                View.TogglePetCommands([focus]);Target("companion_target","command");
            }else if(TrainingRound.ChooseAlly(id,Def(id))){
                View.SetAllyTargets([TrainingRound.Player]);Target("ally_target","player");
            }else Confirm();
        }
        void Confirm(){
            int slot=selected;if(slot<0||pending||guiding||!round!.Available(slot))return;
            selected=-1;View!.ClosePracticeChoices();h.HideCoach();
            if(recovery>0){
                if(round.Required<0){queued=slot;feedback="Queued \u2022 "+round.Moves[slot].Str("name");Draw();}
                return;
            }
            _=Send(slot);
        }
        async Task Send(int slot){
            var old=round!;var move=old.Moves[slot];string id=move.Str("id");
            pending=true;int request=++ticket;
            Project(slot);feedback=move.Str("name");Draw();h.root.UpdateLayout();
            if(slot==6)h.audio.Play("DRINK",true);
            else h.audio.Play(CombatSound.Pick("action_committed",id,Def(id).Str("actionFamily"),null,null,false),true);
            if(old.Required>=0){
                if(id=="warlock_demons_tithe")Coach("channeling",Draw,move);
                else if(old.Data.Int("step")==0&&View!.PracticeTarget("player_cast") is {Visibility:Visibility.Visible} cast)
                    Coach("first_cast",Draw,move,cast);
            }
            try{
                var data=await h.api!.PostAsync(Route+"action",new{token=old.Data.Str("token"),actionId=id},stop.Token);
                if(disposed||ticket!=request)return;
                var next=new TrainingRound(data,old,slot);
                response=()=>Resolve(old,next,slot);
            }catch(Exception ex){
                if(!disposed&&ticket==request)response=()=>{pending=false;Project(-1);Draw();Failure(ex,()=>_=Send(slot));};
            }
        }
        void Resolve(TrainingRound old,TrainingRound next,int slot){
            var move=old.Moves[slot];string id=move.Str("id");
            pending=false;round=next;feedback=next.Data.Str("feedback");Project(-1);
            void Result(string type,string source,string target,string ability,int amount){
                session["recentEvents"]!.AsArray().Add(new JsonObject{["eventType"]=type,["sequence"]=++sequence,
                    ["actorParticipantId"]=source,["targetParticipantId"]=target,["abilityId"]=ability,["payload"]=new JsonObject{["amount"]=amount}});
            }
            if(old.Target>next.Target){
                View!.TrainingHit(next.Complete);
                Result("damage_resolved",TrainingRound.Focus(id)==""?TrainingRound.Player:TrainingRound.Pet,TrainingRound.Dummy,id,old.Target-next.Target);
            }
            int healed=Math.Max(next.Health-old.Health,Math.Clamp(move.Int("healing"),0,Math.Max(0,100-old.Health)));
            if(healed>0)Result("healing_resolved",TrainingRound.Player,TrainingRound.Player,id,healed);
            int lost=old.Health+healed-next.Health;
            if(lost>0||feedback.EndsWith("Defended")){
                bool self=id=="warlock_lifepledge";
                Result("damage_resolved",self?TrainingRound.Player:TrainingRound.Dummy,TrainingRound.Player,self?id:old.Heavy?"enemy_heavy_tell":"enemy_basic_strike",lost);
            }
            if(next.Complete){Draw();Victory();return;}
            var ability=Def(TrainingRound.Focus(id) is {Length:>0} focus?focus:id);
            recoveryMax=recovery=Math.Clamp(ability.Int("recoveryMilliseconds",1350)/2,480,1000);
            cooldown[slot]=max[slot]=Math.Clamp(ability.Int("cooldownMilliseconds",3200)/3,recovery,3000);
            guiding=old.Required>=0;Draw();
            if(guiding&&old.Data.Int("step")==0)Coach("after_first_move",Draw,move,lastSlot:slot);
        }
        void Pulse(object? sender,EventArgs e){
            long now=Environment.TickCount64;int delta=(int)Math.Clamp(now-last,0,150);last=now;
            Advance(delta,!h.IsActive);
        }
        internal void Advance(int delta,bool pause){
            if(disposed||View==null)return;
            if(h.coach!=null)h.positionCoach?.Invoke();
            if(View.PromptOpen&&h.coach!=null)h.coach.Visibility=Visibility.Hidden;
            else if(h.coach!=null)h.coach.Visibility=Visibility.Visible;
            if(pause||h.coach!=null||h.tradePrompt!=null||View.PromptOpen||round?.Complete!=false)return;
            if(pending){
                elapsed=Math.Min(duration,elapsed+delta);
                if(session.Rows("actions").FirstOrDefault(a=>a.At("result")!=null) is {} channel&&
                    DateTimeOffset.TryParse(channel.Str("resolvesAt"),out var end))
                    channel["result"]!["completedTicks"]=Math.Min(3,elapsed*3/Math.Max(1,end.ToUnixTimeMilliseconds()));
                Draw();
                if(elapsed>=duration&&response!=null){var apply=response;response=null;apply();}
                return;
            }
            if(recovery==0&&!cooldown.Any(c=>c>0))return;
            for(int i=0;i<7;i++)cooldown[i]=Math.Max(0,cooldown[i]-delta);
            recovery=Math.Max(0,recovery-delta);
            if(recovery==0&&guiding){guiding=false;if(round.Required>=0)cooldown[round.Required]=0;Draw();Guide();}
            if(recovery==0&&queued>=0){var i=queued;queued=-1;if(round.Available(i)&&cooldown[i]==0)_=Send(i);}
            Draw();
        }
        internal void Options(){
            if(disposed||h.tradePrompt!=null)return;
            if(round?.Complete==true){Victory();return;}
            if(pending&&h.coach==null)return;
            resume=()=>{};ownsPrompt=true;
            h.TrainingDialog("ui1337","Training options","Leaving or restarting keeps your quest available. Your real equipment and supplies are safe.",
                ["Restart this lesson","Guided Training","Class Training","Free Practice","Return to village"],
                i=>{if(i==4){Leave();return;}if(i>0)mode=modes[i-1];_=Start();},("negative","Continue",Continue));
        }
        void Failure(Exception ex,Action retry){
            if(ex is ApiException{Code:"training_out_of_range" or "village_npc_out_of_interaction_range"}){Leave();return;}
            ownsPrompt=true;resume=null;
            h.TrainingDialog("ui1343","Training paused",ex is ApiException{Status:System.Net.HttpStatusCode.NotFound}?
                "This server doesn't have combat training yet.":ex.Message,[],null,
                ("positive","Retry",retry),("neutral","Restart",()=>_=Start()),("negative","Leave",Leave));
        }
        void Victory(){
            var data=round!.Data;var reward=data.At("reward");h.audio.Music("music_battle_victory");
            var result=reward==null?"Practice complete. No rewards or kill credit were granted.":
                (data.Bool("replay")?"Already credited. Your original reward was\n":"")+
                $"+{reward.Long("classExperienceAwarded",0)} {data.Str("name")} XP   \u2022   +{reward.Long("goldAwarded",0)} gold";
            if(reward!=null&&!data.Bool("replay"))awards.AddRange(LevelUpNotice.Awards(reward));
            if(reward.Long("bonusExperienceAwarded",0)>0)result+=$" ({reward.Long("bonusExperienceAwarded")} bonus XP included)";
            if(reward!=null&&reward.Int("newLevel")>reward.Int("previousLevel"))result+=$"\n{data.Str("name")} reached level {reward.Int("newLevel")}!";
            ownsPrompt=true;resume=null;
            h.TrainingDialog("ui1349",reward==null?"Training complete":"First Lessons complete",
                $"{data.Str("mentor")}\n{data.Str("principle")} Come back whenever you need a refresher.\n\n{result}",[],null,
                ("positive","Return to village",Leave),("neutral","Repeat",()=>_=Start()),("negative","Free Practice",()=>{mode="practice";_=Start();}));
        }
    }
}
