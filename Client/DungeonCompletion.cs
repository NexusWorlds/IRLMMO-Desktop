using System.IO;
using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

// DungeonAdmissionRecoverySnapshot and DungeonCompletionPresentationPolicy.
// The recovery response owns the amounts. There is no client-side payout.
internal sealed record DungeonSettlement(string Admission,string Name,long Xp,long Bonus,long Gold,int Used,int Maximum)
{
    internal static DungeonSettlement? Read(JsonNode state){
        if(state.At("completedAtUtc")==null)return null;
        long xp=state.Long("completionClassExperienceAwarded"),gold=state.Long("completionGoldAwarded");
        int used=state.Int("dungeonFatigueSuccessfulCompletions",-1),max=state.Int("dungeonFatigueMaximumSuccessfulCompletions",-1);
        if(!DateTimeOffset.TryParse(state.Str("completedAtUtc"),out _)||xp<0||gold<0||used<0||max<0)
            throw new InvalidDataException("Dungeon results are incomplete. Refresh Dungeon Status to retry.");
        if(state.Bool("completionEligible",true)||state.Bool("canParticipate",true))return null;
        return new(state.Str("dungeonAdmissionId"),state.At("dungeon").Str("displayName"),xp,
            state.Long("completionBonusExperienceAwarded",0),gold,used,max);
    }
    internal string Experience=>$"+{Xp:N0}"+(Bonus>0&&Bonus<=Xp?$" (+{Bonus:N0} bonus XP)":"");
}

public sealed partial class MainWindow
{
    sealed partial class ProceduralSession
    {
        DungeonSettlement? completion;
        readonly HashSet<string> ended=new(StringComparer.OrdinalIgnoreCase);
        bool showingCompletion;
        void Complete(DungeonSettlement result){
            completion=result;
            Clear(result.Admission,keepHint:true);
            PresentCompletion();
        }
        void PresentCompletion(){
            if(completion is not {} result||showingCompletion||!Outdoor||host.CombatOwnsInput||
                host.tradePrompt!=null||host.lanternDialog!=null)return;

            const string doc="Windows.editor.json";
            var frame=host.catalog.Node(doc,"ui258")!;
            SharedUi Scope()=>new(host.catalog,doc,"Phone",frame.Str("when"));
            var ui=Scope();
            ui.Values["ui.heading"]="DUNGEON COMPLETE";
            ui.Values["ui.status"]="Congratulations!";
            ui.Values["ui.section"]=result.Name;
            ui.Values["ui.primary"]="RETURN TO WORLD";
            void Return(){if(completion==result)ReturnToWorld();}
            ui.Actions["ui.primary"]=Return;
            ui.Actions["ui.close"]=Return;

            var list=frame.Rows("children").Single(n=>n.Str("binding")=="ui.list");
            var box=ui.Box(frame,PhoneW,PhoneH)!.Value;
            var area=ui.Box(list,box.Width,box.Height)!.Value;
            foreach(var row in list.Rows("children")){
                var value=row.Str("binding") switch{
                    "ui.xp"=>result.Experience,
                    "ui.gold"=>$"+{result.Gold:N0}",
                    "ui.fatigue"=>$"{result.Used} / {result.Maximum}",
                    _=>null
                };
                if(value==null){
                    if(row.Str("binding")=="ui.section")ui.RowScopes[row]=ui;
                    continue;
                }
                var scope=Scope();
                ui.RowScopes[row]=scope;
                scope.Values["ui.amount"]=value;
                // SheetContent grows each individual card for wrapping bonus text.
                if(ui.Box(row,area.Width,area.Height) is not {} card)continue;
                double extra=0;
                foreach(var part in row.Rows("children")){
                    if(scope.Box(part,card.Width,card.Height) is not {} cell||part.Str("kind")!="Text")continue;
                    var label=SharedUi.Text(part,scope.Values.GetValueOrDefault(part.Str("binding"),part.Str("text")));
                    label.Measure(new Size(cell.Width,double.PositiveInfinity));
                    double height=Math.Ceiling(label.DesiredSize.Height);
                    if(height<=cell.Height)continue;
                    scope.Heights[part.Str("id")]=height;
                    extra=Math.Max(extra,height-cell.Height);
                }
                if(extra>0)ui.Heights[row.Str("id")]=card.Height+extra;
            }
            host.CloseHudMenu();host.held.Clear();Map.ClearSelection();
            host.ShowPrompt(ui,frame);
            showingCompletion=true;
            // A displaced overlay or character switch is not an acknowledgement.
            host.promptDismissed=()=>showingCompletion=false;
        }
        internal bool ReturnToWorld(){
            if(!Live||!showingCompletion||completion is not {} result)return false;
            completion=null;
            host.CloseTradePrompt();
            try{hint.Forget(result.Admission);}catch(Exception e){host.ShowInteractionNotice(e.Message);}
            nextDiscovery=0;
            if(!host.preview)Pending=RefreshResult();
            return true;
        }
        async Task RefreshResult(){
            try{
                await Task.Delay(50,token);
                if(!Live)return;
                host.lastActors=host.lastHeartbeat=DateTime.MinValue;
                host.nextVitalsRead=0;
                await Task.WhenAll(host.RefreshAfterRewardAsync(host.worldGeneration,token),
                    host.RefreshGoldAsync(true),host.RefreshQuestsAsync(true));
            }catch(OperationCanceledException){}
        }
    }
}
