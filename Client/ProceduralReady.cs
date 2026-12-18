using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    static void FitPrompt(SharedUi ui,JsonNode frame){
            // Measure each repeated seat independently. Only the outer prompt scrolls.
            double Size(JsonNode panel,SharedUi scope,double width,double reference){
                double height=8;
                foreach(var child in panel.Rows("children")){
                    string role=child.Str("binding");
                    if(scope.Hidden.Contains(role)||scope.Box(child,width,reference) is not {} b)continue;
                    var nested=scope.RowScopes.GetValueOrDefault(child)??scope;
                    double h=b.Height;
                    if(child.Str("flow")=="stack")h=Math.Max(h,Size(child,nested,b.Width,h));
                    else if(child.Str("kind")=="Text"&&!scope.Actions.ContainsKey(role)){
                        var label=SharedUi.Text(child,nested.Values.GetValueOrDefault(role,child.Str("text")));
                        label.Measure(new System.Windows.Size(b.Width,double.PositiveInfinity));
                        h=Math.Max(h,Math.Ceiling(label.DesiredSize.Height));
                    }
                    child["h"]=h;height+=b.Y+h;
                }
                return height;
            }
            var box=ui.Box(frame,PhoneW,PhoneH)!.Value;
            frame["h"]=Math.Min(PhoneH,Size(frame,ui,box.Width,box.Height));
    }

    sealed partial class ProceduralSession
    {
        const string Book="AdventurePrompts.editor.json";
        static string ReadinessStatus(string code)=>code.ToLowerInvariant() switch{
            "ready"=>"Ready","ready_acknowledgement_required"=>"Waiting for OK",
            "gps_stabilizing"=>"GPS stabilizing","gps_too_weak"=>"GPS too weak",
            "gps_stale"=>"GPS stale","gps_unreliable"=>"GPS unreliable",
            "presence_unavailable"=>"Presence unavailable","not_at_entrance"=>"Not at entrance",
            "dungeon_fatigue_exhausted"=>"Dungeon Fatigue exhausted","fatigue_state_invalid"=>"Dungeon Fatigue unavailable",
            ""=>"Unavailable",_=>char.ToUpperInvariant(code[0])+code[1..].Replace('_',' ')
        };
        static string Fatigue(JsonNode? m)=>$"Dungeon Fatigue {m.Int("successfulCompletions")} / {m.Int("maximumSuccessfulCompletions")}";
        static void Seat(JsonNode m,SharedUi scope,JsonNode row){
            var values=scope.Values;
            values["ui.memberName"]=string.Join(" · ",new[]{m.Str("displayName"),m.Bool("isActivator")?"You":"",m.Str("partyRole")}.Where(x=>x!=""));
            values["ui.readiness"]=ReadinessStatus(m.Str("readinessCode"));
            values["ui.detail"]=m.Str("message");
            var evidence=new List<string>{Fatigue(m)};
            if(m.At("distanceMeters")!=null)evidence.Add(FormattableString.Invariant($"Distance {m.Num("distanceMeters"):F1} m"));
            if(m.At("accuracyMeters")!=null)evidence.Add(FormattableString.Invariant($"GPS ±{m.Num("accuracyMeters"):F1} m"));
            values["ui.evidence"]=string.Join(" · ",evidence);
            var status=row.Rows("children").Single(n=>n.Str("binding")=="ui.readiness");
            string state=Exhausted(m)?"Disabled":m.Bool("isReadyForAdmission")?"Selected":"";
            if(status.At("states").At(state) is {} style)status["ink"]=style.Str("ink",status.Str("ink"));
        }
        void Render(){
            if(!Outdoor||site=="")return;
            var frame=host.catalog.Node(Book,"ui1250")!.DeepClone();
            var scene=frame.Str("when");
            SharedUi Create()=>new(host.catalog,Book,"Phone",scene){InlineStacks=true};
            var ui=Create();
            ui.Hidden.Add("ui.message"); // Android supplies a custom body instead of the sample message.
            var body=frame.Rows("children").Single(n=>n.Str("binding")=="ui.custom");
            var children=body.At("children")!.AsArray();
            var template=body.Rows("children").Single(n=>n.Str("binding")=="ui.seat");
            int index=children.IndexOf(template);children.RemoveAt(index);
            var members=ready.Rows("members").ToList();
            foreach(var member in members){
                var row=template.DeepClone();var scope=Create();Seat(member,scope,row);
                ui.RowScopes[row]=scope;children.Insert(index++,row);
            }
            var dungeon=ready.At("dungeon")??marker;
            var v=ui.Values;
            v["ui.dungeonName"]=dungeon.Str("displayName");
            v["ui.theme"]="Theme: "+dungeon.Str("themeId","loading.");
            var total=ready.Int("partyMemberCount",ready.Int("humanMemberCount")+ready.Int("excludedPartyAssistantCount"));
            var count=ready.Int("readyPartyMemberCount",ready.Int("readyHumanCount"));
            bool all=count==total&&total>=ready.Int("minimumPartyMembers",ready.Int("minimumHumanPlayers"));
            var leader=members.FirstOrDefault(m=>m.Str("partyRole")=="leader").Str("displayName","the Party leader");
            v["ui.summary"]=ready==null?(error==""?"Checking Server readiness.":"Server readiness unavailable"):
                Exhausted(Me)?Fatigue(Me)+" — Exhausted":$"Ready {count}/{total} Party members";
            v["ui.serverMessage"]=ready.Str("message",error==""?"Party entrance/GPS/Fatigue state is Server-authoritative.":error);
            v["ui.progress"]=error!=""?(ready==null?"":error):refreshing&&ready!=null?"Refreshing Server readiness.":
                ready==null?"":Exhausted(Me)?"Daily dungeon capacity reached. Start is unavailable until the Server resets Dungeon Fatigue.":
                starting?"Starting shared-world dungeon admission for the Party.":
                Retry&&Leader?"The previous start response was interrupted. Retry uses the same action ID.":
                CanStart?"Everyone is Ready. Tap OK / Start.":all&&!Leader?$"Everyone is Ready. Waiting for {leader} to start.":
                "Waiting for the Party members shown above to become Ready.";
            if(!Leader||!ready.Bool("supportsLevelScaling"))ui.Hidden.Add("ui.levels");
            else{
                void Choose(bool scaled){
                    if(starting||Retry||!Leader||!ready.Bool("supportsLevelScaling"))return;
                    scaleToLeader=scaled;Render();
                }
                var selected=scaleToLeader?"ui.scaleToLeader":"ui.dungeonLevel";
                var option=body.Rows("children").Single(n=>n.Str("binding")=="ui.levels")
                    .Rows("children").Single(n=>n.Str("binding")==selected);
                // Editor layer states override colors and borders, retaining the base typography.
                if(option.At("states").At("Selected") is {} style){
                    style["font"]=option.Num("font",13);style["bold"]=option.Bool("bold");
                }
                ui.Selected.Add(selected);
                ui.Actions["ui.dungeonLevel"]=()=>Choose(false);
                ui.Actions["ui.scaleToLeader"]=()=>Choose(true);
                if(starting||Retry)ui.Disabled.UnionWith(["ui.dungeonLevel","ui.scaleToLeader"]);
            }
            if(!Leader)ui.Hidden.Add("ui.start");
            if(Retry)v["ui.start"]="Retry Start";
            if(!CanStart)ui.Disabled.Add("ui.start");
            if(refreshing||starting)ui.Disabled.Add("ui.refresh");
            ui.Actions["ui.start"]=()=>Pending=Start();
            ui.Actions["ui.refresh"]=()=>Pending=Refresh(true);
            ui.Actions["ui.negative"]=Close;

            FitPrompt(ui,frame);
            var offset=scroll?.VerticalOffset??0;
            if(host.tradePrompt!=null){host.promptDismissed=null;host.CloseTradePrompt();}
            host.ShowPrompt(ui,frame);
            host.promptDismissed=()=>{scroll=null;Dismiss();};
            scroll=ui.PageScroll;
            scroll?.ScrollToVerticalOffset(offset);
        }
        ScrollViewer? scroll;
    }
}
