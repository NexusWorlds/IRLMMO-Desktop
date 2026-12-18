using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string HomeSeedApi="/api/game/quests/home-seed";
    const string RelocationHint="Preview outdoors. Confirm to use this seed.\n";
    static string CooldownLabel(long seconds)=>seconds>=3600?$"{seconds/3600}h {seconds/60%60}m {seconds%60}s":seconds>=60?$"{seconds/60}m {seconds%60}s":$"{seconds}s";
    async Task ShowRelocationWait(SharedUi ui,Button plant,CancellationToken ct){
        plant.IsEnabled=false;
        if(ui.Elements.GetValueOrDefault("effect") is not Grid surface||surface.Children[1] is not TextBlock label)return;
        void Update(string text){label.Text=RelocationHint+text;label.ToolTip=label.Text;}
        try{
            var delay=preview?TimeSpan.Zero:RelocationWait(await api!.GetAsync(VillageApi+"/relocation/status",ct));
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(!ct.IsCancellationRequested&&panelHosts.TryGetValue("Inventory",out var host)&&host.Children.Contains(ui.Elements["detailFrame"])){
                var remaining=(long)Math.Ceiling((delay-clock.Elapsed).TotalSeconds);
                if(remaining<=0){Update("Ready to plant.");plant.IsEnabled=true;return;}
                Update("Available in "+CooldownLabel(remaining));
                await Task.Delay(1000,ct);
            }
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){}
        catch(Exception){Update("Cooldown unavailable. Reopen this item to retry.");}
    }
    static TimeSpan RelocationWait(JsonNode status){
        if(!DateTimeOffset.TryParse(status.Str("serverTimeUtc"),out var now))
            throw new InvalidOperationException("Missing server time.");
        if(status.At("nextAvailableAtUtc")==null)return TimeSpan.Zero;
        if(!DateTimeOffset.TryParse(status.Str("nextAvailableAtUtc"),out var next))
            throw new InvalidOperationException("Unable to verify the relocation cooldown.");
        return next>now?next-now:TimeSpan.Zero;
    }
    // GameplayPromptDialog appends form actions to the title/message-only site template.
    Task<bool> SitePrompt(bool move,string text,VillageOverlay? layout=null){
        CloseTradePrompt();
        var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        const string doc="ServicePrompts.editor.json";
        var node=catalog.Node(doc,"ui975")!.DeepClone();
        var ui=new SharedUi(catalog,doc,"Phone",node.Str("when"));
        var buttons=new SharedUi(catalog,TradeDoc,"Phone");
        ui.Values["ui.title"]=move?"Move Your Village":"Preview Village Site";
        ui.Values["ui.message"]=text;
        var body=node.Rows("children").Single(n=>n.Str("binding")=="ui.message");
        var width=ui.Box(node,PhoneW,PhoneH)!.Value.Width;
        var measure=SharedUi.Text(body,text);
        measure.Measure(new Size(ui.Box(body,width,node.Num("h"))!.Value.Width-28,double.PositiveInfinity));
        double extra=Math.Max(0,Math.Ceiling(measure.DesiredSize.Height)+18-body.Num("h"));
        body["h"]=body.Num("h")+extra;
        double y=node.Num("h")+extra;
        var children=node.Rows("children").ToList();
        foreach(var id in new[]{"ui330Body","ui331Body"}){
            var action=catalog.Node(TradeDoc,id)!.DeepClone();
            action["y"]=y;y+=action.Num("h")+8;
            children.Add(action);ui.ChildDocuments[id]=buttons;
        }
        node["h"]=y+6;ui.Collections["ui975"]=()=>children;
        buttons.Values["ui.negative"]=move?"Keep Current Site":"Choose another spot";
        buttons.Values["ui.positive"]=move?"Move Village Here":"Place Home and Village";
        buttons.Actions["ui.negative"]=CloseTradePrompt;
        buttons.Actions["ui.positive"]=()=>{pending.TrySetResult(true);CloseTradePrompt();};
        ShowPrompt(ui,node);
        var view=map!;var original=view.Village;var anchor=view.HomeAnchor;var roster=view.VillageNpcs;
        if(layout!=null){
            view.Village=layout;view.VillageNpcs=null;
            view.HomeAnchor=layout.Plots.FirstOrDefault(p=>p.Kind=="home")?.Center;
            view.ViewHome(layout.Origin);view.RefreshActorPositions(Environment.TickCount64);
        }
        promptDismissed=()=>{
            if(layout!=null&&map==view){
                view.Village=original;view.HomeAnchor=anchor;view.VillageNpcs=roster;
                view.CenterCamera();view.RefreshActorPositions(Environment.TickCount64);
            }
            pending.TrySetResult(false);
        };
        return pending.Task;
    }
    async Task PlantSite(JsonNode? item,bool move){
        if(preview){ShowInteractionNotice("Preview only. No village or items were changed.");return;}
        if(VillageMode||InRoom||tether!=null||tetherBusy||CombatOwnsInput||housingBusy||gameplayBusy||changingRoom||
            worldLifetime==null||map==null||movement==null||map.Spectral||world?.Connected!=true||!presenceHealthy||world.MovementBlock!=null){
            ShowInteractionNotice("Stand at the new site on the outdoor map before planting.");return;
        }
        var ct=worldLifetime.Token;villageBusy=true;held.Clear();tetherRevision++;
        bool cancelled=false;
        void LostFocus(object? sender,EventArgs args)=>cancelled=true;
        void Check(){
            ct.ThrowIfCancellationRequested();
            if(cancelled||!IsActive||CombatOwnsInput||InRoom||map.Spectral||tether!=null||!presenceHealthy||!world.Connected)
                throw new InvalidOperationException("Planting interrupted.");
        }
        try{
            while(sending)await Task.Delay(25,ct);
            Check();
            var home=(await api!.GetAsync(HomeApi,ct)).At("home");
            if(home==null||home.Bool("isPlaced")!=move||home.At("activeInstance")!=null)
                throw new InvalidOperationException(move?"Place your Home before moving it.":"Your Home is already placed.");
            long expectedAnchorRevision=home.Long("anchorRevision",-1);
            if(expectedAnchorRevision<0)throw new InvalidOperationException("Refresh your Home status and try again.");
            string inventoryItemId=item.Str("inventoryItemId");
            long expectedItemRowVersion=item.Long("rowVersion",-1);
            if((move||item!=null)&&(inventoryItemId==""||expectedItemRowVersion<0))
                throw new InvalidOperationException("Refresh your bag before planting.");
            if(move){
                var wait=RelocationWait(await api.GetAsync(VillageApi+"/relocation/status",ct));
                if(wait>TimeSpan.Zero)throw new InvalidOperationException($"Relocation available in {Math.Ceiling(wait.TotalMinutes):N0} minutes.");
            }else if(item!=null){
                Check();
                var quest=await api.PostAsync(HomeSeedApi+"/use",new{inventoryItemId,expectedItemRowVersion,clientActionId=Guid.NewGuid()},ct);
                if(quest.Str("clientAction")!="open_home_site_selection")
                    throw new InvalidOperationException(quest.Str("message","Your Home Seed is not ready."));
            }
            Check();
            var point=movement.Position;
            var cell=await world.SendPresenceAsync(point,movement.Heading,ct);
            Check();acceptedCell=cell;lastSent=point;lastHeartbeat=DateTime.UtcNow;
            ClosePanel("Inventory");ClosePanel("Housing");
            if(item!=null){
                Deactivated+=LostFocus;
                ShowInteractionNotice(move?"Planting Relocation Seed…":"Planting Home Seed…");
                audio.Play("USE_ITEM");worldFeedback?.Show("HEALING",map.PlayerEffectPoint,false);
                await Task.Delay(900,ct);Check();
                worldFeedback?.Show("HEALING",map.PlayerEffectPoint,false);
                await Task.Delay(1100,ct);Check();Deactivated-=LostFocus;
            }
            var roadEvidence=map.RoadEvidence(point);
            JsonNode result;
            if(move){
                var proposal=await api.PostAsync(VillageApi+"/relocation/preview",new{inventoryItemId,expectedItemRowVersion,roadEvidence},ct);
                Check();
                var previewToken=proposal.Str("previewToken");
                var village=proposal.At("village")?.DeepClone()??throw new InvalidOperationException("Missing village preview.");
                village["status"]="planned";village["revealState"]="revealed";
                if(previewToken==""||VillageOverlay.Parse(village) is not {} layout)throw new InvalidOperationException("Invalid village preview.");
                if(!await SitePrompt(true,"Move your Home, buildings, belongings, and village progress to this site. The entrance will move for all your characters and one Relocation Seed will be used.",layout).WaitAsync(ct))return;
                Check();
                result=await api.PostAsync(VillageApi+"/relocation/commit",new{previewToken},ct);
            }else{
                var a=(await api.PostAsync(VillageApi+"/site/assess",new{expectedAnchorRevision,roadEvidence},ct)).At("assessment");
                Check();
                var expectedCandidateHash=a.Str("candidateHash");
                if(!a.Bool("available")||expectedCandidateHash=="")throw new InvalidOperationException(a.Str("message","This site is unavailable."));
                var description=a.Str("templateDisplayName","Adaptive Private Village")+"\nLayout guide: "+roadEvidence.Str("roadClass").Replace('_',' ')+
                    (a.At("roadDistanceMeters")==null?"":$" · {a.Num("roadDistanceMeters"):F1} m away")+"\nSide: "+a.Str("roadSide","server selected")+
                    "\n\nYour Home and private village will be generated together. Nearby roads guide the layout when available. Other players can share the same area in separate villages.";
                if(item==null&&!await SitePrompt(false,description).WaitAsync(ct))return;
                Check();
                result=await api.PostAsync(VillageApi+"/site/commit",new{clientActionId=Guid.NewGuid(),expectedAnchorRevision,expectedCandidateHash,roadEvidence},ct);
            }
            ct.ThrowIfCancellationRequested();GameplayActions.CheckResult(result,null);
            await EnterWorldAsync(false);
            if(map!=null){
                worldFeedback?.Show("BUFF",map.PlayerEffectPoint,false);
                worldFeedback?.Show("HEALING",map.PlayerEffectPoint,false,delay:120);
                ShowInteractionNotice(result.Str("message",move?"Your village has moved.":"Your Home has taken root."));
            }
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){}
        catch(Exception ex){if(!ct.IsCancellationRequested)ShowInteractionNotice(ex.Message);}
        finally{Deactivated-=LostFocus;if(!ct.IsCancellationRequested)villageBusy=false;}
    }
}
