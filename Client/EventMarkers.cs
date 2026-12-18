using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;
public sealed partial class MainWindow
{
    EventMarkers? fieldEvents;
    IEnumerable<Rect> MarkerObstacles(){
        if(hud==null)yield break;
        foreach(UIElement item in hud.Children){
            if(item.Visibility!=Visibility.Visible||item.Opacity==0||item.RenderSize.Width<=0||
                item.RenderSize.Height<=0||item.RenderSize.Width>=hud.ActualWidth*.95)continue;
            var offset=VisualTreeHelper.GetOffset(item);
            yield return new Rect(new Point(offset.X,offset.Y),item.RenderSize);
        }
    }

    sealed partial class EventMarkers(MainWindow host,GameApi api,WorldMap map,string owner,CancellationToken token)
    {
        bool Current=>host.fieldEvents==this&&!token.IsCancellationRequested&&host.MyCharacterId==owner&&map==host.map;
        bool Outdoor=>Current&&!host.InRoom&&!host.changingFloor&&!host.VillageMode&&host.run==null&&!host.AtBoss;
        long nextPoll,boundAt,nextSecond;
        bool loading;
        int revision;
        JsonNode? active;
        TextBlock? timer;
        ScrollViewer? scroll;
        string track="";
        internal void Tick(long now){
            if(!Outdoor){
                Waking=false;
                if(map.FieldEvents.Length!=0||loading||notice!=null||showingReward){
                    ClearPhase();if(showingReward)host.CloseTradePrompt();
                    revision++;map.FieldEvents=[];map.InvalidateVisual();nextPoll=0;
                    if(active!=null)host.CloseTradePrompt();
                }
                return;
            }
            AnimatePhase(now);
            if(host.CombatOwnsInput)return;
            if(now>=offerAfter)OfferReward(now);
            if(now>=nextSecond){
                nextSecond=now+1000;
                if(active!=null&&timer!=null)timer.Text=TimeLeft(active,now-boundAt);
                if(!host.preview)Music();
            }
            if(!loading&&now>=nextPoll&&host.presenceHealthy)_=Poll();
        }
        void Music(){
            string choice="music_reborn";double closest=double.MaxValue;
            foreach(var e in map.FieldEvents){
                string music=e.Str("eventDefinitionId").Trim().ToLowerInvariant() switch{
                    "world_event.minor.slime_bloom.v1"=>"music_crystal_caves","world_event.minor.bone_rising.v1"=>"music_mausoleum",_=>""};
                double radius=e.Num("fogRadiusMeters",45),distance=map.Position.Distance(WorldMap.EventAnchor(e));
                if(music==""||radius<=0||distance>=closest||distance>radius+(music==track?4:0)||
                    e.Str("status").ToLowerInvariant() is not ("active" or "resolution_grace"))continue;
                closest=distance;choice=music;
            }
            track=host.InProcedural?"music_necropolis":choice;
            host.audio.Music(track);
        }
        internal async Task Poll(){
            if(loading||!Outdoor)return;
            loading=true;nextPoll=Environment.TickCount64+5000;int rev=revision;
            try{
                var data=await api.GetAsync("/api/game/world-events/nearby",token);
                if(!Outdoor||rev!=revision||data.At("events") is not JsonArray||
                    !data.Str("characterId",owner).Equals(owner,StringComparison.OrdinalIgnoreCase))return;
                map.FieldEvents=data.Rows("events").Where(e=>e.Str("id")!=""&&WorldMap.EventAnchor(e).Valid)
                    .DistinctBy(e=>e.Str("id"),StringComparer.OrdinalIgnoreCase).ToArray();
                boundAt=Environment.TickCount64;
                ObserveEvents(data,boundAt);
                map.InvalidateVisual();
                if(active==null)return;
                var current=map.FieldEvents.FirstOrDefault(e=>e.Str("id").Equals(active.Str("id"),StringComparison.OrdinalIgnoreCase));
                if(current==null)host.CloseTradePrompt();
                else Select(current);
            }catch(OperationCanceledException){}catch(ApiException){}catch(System.Net.Http.HttpRequestException){}
            catch(System.Text.Json.JsonException){}
            finally{loading=false;}
        }
        internal static string TimeLeft(JsonNode row,long elapsed){
            if(Grace(row))return "DEADLINE REACHED";
            long left=0;
            if(DateTimeOffset.TryParse(row.Str("phaseEndsAt"),out var ends)){
                if(!DateTimeOffset.TryParse(row.Str("serverTimeUtc"),out var server)){server=DateTimeOffset.UtcNow;elapsed=0;}
                left=Math.Max(0,(long)(ends-server).TotalSeconds-Math.Max(0,elapsed)/1000);
            }
            return (left>=3600?(left/3600)+":":"")+$"{left/60%60:00}:{left%60:00}";
        }
        static bool Grace(JsonNode e)=>e.Str("status").Equals("resolution_grace",StringComparison.OrdinalIgnoreCase);

        internal static IEnumerable<string> State(JsonNode row){
            int phase=row.Int("currentPhase",1),done=Math.Max(0,row.Int("completedGroups")),total=row.Int("requiredGroups");
            bool bone=WorldMap.IsBone(row);
            var enemies=row.Rows("creatures").ToArray();
            static bool Engaged(JsonNode e)=>e.Str("status").Equals("engaged",StringComparison.OrdinalIgnoreCase);
            static bool Alive(JsonNode e)=>!e.Str("status").Equals("defeated",StringComparison.OrdinalIgnoreCase);
            if(phase==1){
                int fighting=enemies.Count(Engaged);
                yield return bone?$"Restless Dead  -  {done} groups currently down · {fighting} engaged · {enemies.Count(e=>Alive(e)&&!Engaged(e))} standing":
                    $"Bloom Slimes  -  {done} defeated · {fighting} engaged · {Math.Max(0,total-done-fighting)} waiting";
            }else if(phase==2){
                int count=bone?Math.Max(total,3):3;
                for(int i=1;i<=count;i++){
                    var group=enemies.Where(e=>e.Int("groupNumber",1)==i).ToList();
                    int standing=group.Count(Alive),size=i==1?2:3;
                    string label=i<=5?((char)('A'+i-1)).ToString():i.ToString();
                    if(bone){
                        var prop=row.Rows("props").FirstOrDefault(p=>p.Int("groupNumber",1)==i);
                        bool broken=prop.Str("state").Equals("spent",StringComparison.OrdinalIgnoreCase)||prop==null&&standing==0;
                        yield return "Grave "+label+"  -  "+(broken?"Broken":group.Any(Engaged)?$"Guardians engaged · {standing} standing":
                            standing>0?$"Guarded · {standing} skeletons standing":"Necromantic energy gathering");
                    }else yield return "Group "+label+"  -  "+(standing==0?"Cleared":group.Any(Engaged)?
                        $"In combat · {standing} of {size} remaining":$"{standing} of {size} Engorged Slimes waiting");
                }
            }else{
                var first=enemies.FirstOrDefault();
                string name=first.Str("displayName");
                if(string.IsNullOrWhiteSpace(name))name=bone?"Bone Warden":"Bloomheart";
                yield return name+"  -  "+(first==null?"Preparing":!Alive(first)?"Defeated":Engaged(first)?
                    bone?"In combat · watch the graves":"In combat":"Awaiting challengers");
            }
        }

        internal void Select(JsonNode row){
            if(!Outdoor||host.CombatOwnsInput||!map.FieldEvents.Contains(row)||host.tradePrompt!=null&&active==null)return;
            const string doc="WorldPrompts.editor.json";
            var frame=host.catalog.Node(doc,"ui1080")!.DeepClone();
            SharedUi Create()=>new(host.catalog,doc,"Phone",frame.Str("when")){InlineStacks=true};
            var ui=Create();var values=ui.Values;
            var body=frame.Rows("children").Single(n=>n.Str("binding")=="ui.custom");
            var nodes=body.At("children")!.AsArray();
            JsonNode Part(string role)=>body.Rows("children").Single(n=>n.Str("binding")=="ui."+role);
            ui.Hidden.Add("ui.message");
            values["ui.title"]=WorldMap.EventName(row);
            int phase=row.Int("currentPhase",1),required=Math.Max(1,row.Int("requiredGroups")),done=Math.Clamp(row.Int("completedGroups"),0,required);
            var (fallback,objective,tip)=(WorldMap.IsBone(row),phase) switch{
                (true,1)=>("The Restless Dead","Restless groups put down","The dead refuse to stay buried."),
                (true,2)=>("Break the Graves","Graves broken","Dark graves are feeding the uprising. Break every cursed grave."),
                (true,_)=>("The Bone Warden","Bone Warden","BOSS · An ancient warden commands the restless dead."),
                (false,1)=>("Bloom Outbreak","Encounters cleared","Solo-friendly · Parties can split between separate Bloom Slimes."),
                (false,2)=>("Engorged Bloom","Groups cleared","Group recommended · Each Engorged Slime pack is a separate fight."),
                _=>("Bloomheart","Boss progress","BOSS · 3-5 players recommended · Tanking, healing and support matter.")
            };
            string name=row.Str("phaseName");
            values["ui.phase"]=$"Phase {phase} · "+(string.IsNullOrWhiteSpace(name)?fallback:name);
            values["ui.caption"]=Grace(row)?"AN ACTIVE FIGHT MAY FINISH DURING THE GRACE PERIOD":"TIME REMAINING";
            values["ui.progress"]=$"{objective}  {done} / {required}";
            values["ui.recommendation"]=tip;
            if(!string.IsNullOrWhiteSpace(row.Str("anchorName")))values["ui.location"]="Near "+row.Str("anchorName");
            else ui.Hidden.Add("ui.location");
            var fill=Part("track").Rows("children").Single(n=>n.Str("binding")=="ui.fill");
            fill["wp"]=100d*done/required;
            if(done==0)ui.Hidden.Add("ui.fill");
            var template=Part("state");int i=nodes.IndexOf(template);nodes.RemoveAt(i);
            foreach(string state in State(row)){
                var item=template.DeepClone();var scope=Create();scope.Values["ui.state"]=state;
                ui.RowScopes[item]=scope;nodes.Insert(i++,item);
            }
            var clock=SharedUi.Text(Part("timer"),TimeLeft(row,Environment.TickCount64-boundAt));
            clock.FontFamily=new FontFamily("Consolas");
            ui.Controls["ui.timer"]=clock;
            ui.Actions["ui.positive"]=host.CloseTradePrompt;
            var offset=scroll?.VerticalOffset??0;
            host.CloseTradePrompt();
            active=row;timer=clock;
            FitPrompt(ui,frame);
            host.ShowPrompt(ui,frame);
            host.promptDismissed=()=>{active=null;timer=null;scroll=null;};
            scroll=ui.PageScroll;scroll?.ScrollToVerticalOffset(offset);
        }
    }
}
