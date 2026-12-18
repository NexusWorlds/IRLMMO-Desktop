using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    CraftStation? crafting;
    Task HomeRecipes(IndoorView view,JsonNode service,string? directory=null){
        if(housingBusy||gameplayBusy||changingRoom||changingFloor||view!=indoor||view.Editing||!view.CanReach(service)||
            api==null||worldLifetime==null||tradePrompt!=null||preview&&!api.IsOfflineFixture)return Task.CompletedTask;
        ClosePanel("Housing");held.Clear();
        crafting=new CraftStation(this,view,service,directory);
        return crafting.Load();
    }

    sealed partial class CraftStation
    {
        readonly MainWindow h;
        readonly IndoorView room;
        readonly JsonNode service;
        readonly string path,instance,anchor,character;
        readonly GameApi api;
        readonly CancellationToken ct;
        readonly Grid window=new(){Background=Brushes.Transparent};
        readonly GatherJournal journal;
        CraftBook book=new(new JsonObject());
        CraftWork? work;
        Action? back;
        bool busy;
        string Key=>instance+"/"+anchor;
        bool Current=>!ct.IsCancellationRequested&&h.api==api&&h.MyCharacterId==character&&h.indoor==room&&
            h.crafting==this&&h.tradePrompt==window&&instance==room.Local.Id;
        internal CraftStation(MainWindow host,IndoorView view,JsonNode station,string? directory){
            h=host;api=h.api!;room=view;service=station;character=h.MyCharacterId;ct=h.worldLifetime!.Token;
            instance=view.Local.Id;anchor=service.Str("anchorId");path=HomeApi+"/services/"+Uri.EscapeDataString(anchor);
            journal=new(api.BaseUri,api.UserId,character,directory??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO.Desktop","Crafting"));
            h.root.Children.Add(window);Panel.SetZIndex(window,1570);
            h.tradePrompt=window;h.promptDismissed=()=>{work?.Stop();h.crafting=null;};
        }
        internal bool Back(){
            if(!Current||busy||back==null)return false;
            back();return true;
        }
        void Check(){
            if(!Current||h.changingRoom||h.changingFloor||room.Editing||!room.CanReach(service))
                throw new InvalidOperationException("Move closer to this station and open it again.");
        }
        void Busy(bool value){
            busy=value;window.IsEnabled=!value;window.Cursor=value?System.Windows.Input.Cursors.Wait:null;
        }
        void Overlay(FrameworkElement element,Action dismiss){
            window.Children.Add(element);back=dismiss;
        }
        void Prompt(string id,string title,string text,string accept,Action ok){
            const string doc="ServicePrompts.editor.json";
            var n=h.catalog.Node(doc,id)!;
            var ui=new SharedUi(h.catalog,doc,"Phone",n.Str("when"));
            ui.Values["ui.title"]=title;ui.Values["ui.message"]=text;ui.Values["ui.positive"]=accept;
            ui.Actions["ui.positive"]=ok;
            Overlay(h.PromptSurface(ui,n,true),accept=="Retry"?h.CloseTradePrompt:ok);
        }
        void Error(Exception ex,string kind="",Action? retry=null){
            if(!Current)return;
            Busy(false);
            var (id,name)=kind switch{CraftWork.Anvil=>("ui824","Blacksmithing"),CraftWork.Forge=>("ui899","Forge"),
                CraftWork.Alchemy=>("ui809","Alchemy"),CraftWork.Leather=>("ui919","Leatherworking"),CraftWork.Tailor=>("ui967","Tailoring"),_=>("ui881","Crafting")};
            Prompt(id,name+" Unavailable",ex is ApiException or InvalidOperationException?ex.Message:"Could not confirm the station request. Reopen this station to retry.",
                retry==null?"Close":"Retry",retry??h.CloseTradePrompt);
        }
        internal async Task Load(string? source=null){
            if(!Current||busy)return;
            selected=null;work?.Stop();work=null;Busy(true);
            try{
                Check();
                if(window.Children.Count==0)ShowBook("Loading recipes…");
                var root=await api.GetAsync(path+"/recipes?instanceId="+Uri.EscapeDataString(instance)+(source==null?"":"&materialSource="+Uri.EscapeDataString(source)),ct);
                if(!Current)return;
                Check();
                var data=root.At("recipeCatalogue")??root;
                if(data.Str("instanceId")!=instance||data.Str("anchorId")!=anchor||data.At("recipes") is not JsonArray||
                    service.Str("serviceDefinitionKey")!=""&&!string.Equals(data.Str("serviceDefinitionKey"),service.Str("serviceDefinitionKey"),StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The crafting station changed. Reopen the station.");
                book=new(data);Busy(false);ShowBook();
                if(journal.Read().FirstOrDefault(x=>x.Spawn==Key) is {} request)Recover(request);
            }catch(Exception ex){Error(ex,retry:()=>_=Load(source));}
        }
        void Recover(GatherRequest request){
            // Recovery is opt-in and never starts a new interaction.
            const string doc="Shared-Confirmation.component.json";
            var ui=new SharedUi(h.catalog,doc,"Phone");
            ui.Values["title"]="Pending Craft Recovery";
            ui.Values["message"]="No reply received. Recover safely without crafting twice.";
            ui.Values["accept"]="Recover Craft";
            ui.Actions["cancel"]=h.CloseTradePrompt;
            ui.Actions["accept"]=()=>_=Send(request);
            Overlay(h.PromptSurface(ui,h.catalog.Node(doc,"template")!),h.CloseTradePrompt);
        }
        internal async Task Start(){
            if(busy||selected is not {} e||!Current||work!=null)return;
            string kind=CraftWork.Kind(book.Data.Str("serviceDefinitionKey"));
            try{
                Check();
                if(e.Recipe.Str("serviceDefinitionKey",book.Data.Str("serviceDefinitionKey"))!=book.Data.Str("serviceDefinitionKey"))
                    throw new InvalidOperationException("This recipe belongs to a different station.");
                string expected=kind switch{CraftWork.Anvil or CraftWork.Forge=>"blacksmithing",CraftWork.Alchemy=>"alchemy",
                    CraftWork.Tailor=>"tailoring",CraftWork.Leather=>"leatherworking",_=>""};
                if(!string.Equals(e.Recipe.Str("professionId"),expected,StringComparison.OrdinalIgnoreCase))kind="";
                var request=book.Request(e,quantity);
                if(kind==""){await Commit(request);return;}
                Busy(true);
                var root=await api.PostAsync(path+"/craft/interaction",request,ct);
                if(!Current)return;
                Busy(false);Check();
                var session=root.At("interaction")??root;
                request["interactionSessionId"]=session.Str("interactionSessionId");
                var status=Center("",16,"#FFDE9B",true);
                work=new(h.catalog,kind,session,x=>status.Text=x,x=>h.audio.WorldEffect(x),evidence=>{
                    if(!Current||work==null)return;
                    request["interactionEvidence"]=evidence;_=Commit(request);
                });
                Overlay(Card(Stack(status,work,Center(work.Hint,11.5,"#C5B8AA")),false),()=>{
                    work?.Stop();work=null;Detail(e,quantity);
                });
            }catch(Exception ex){Error(ex,kind);}
        }
        async Task Commit(JsonObject request){
            if(!Current||busy)return;
            var pending=new GatherRequest(Key,request.Str("clientActionId"),request.Str("interactionSessionId"),request);
            try{Check();journal.Save(pending);}
            catch(Exception ex){Error(new InvalidOperationException("Could not save the request. Nothing was submitted. Reopen this station.",ex));return;}
            await Send(pending);
        }
        internal async Task Send(GatherRequest pending){
            if(!Current||busy)return;
            Busy(true);
            JsonNode result;
            try{
                Check();
                var root=await api.PostAsync(path+"/craft",pending.Evidence,ct);
                result=root.At("crafting")??root;
                if(result.At("success")==null||result.Str("clientActionId",pending.ActionId)!=pending.ActionId)
                    throw new InvalidDataException();
            }catch(Exception ex){
                if(!Current)return;
                Busy(false);
                if(ex is ApiException error&&(int)error.Status is 400 or 404 or 409 or 422){
                    try{journal.Remove(pending);}catch{Error(ex);return;}
                    Error(ex);return;
                }
                ShowBook();Recover(pending);return;
            }
            if(!Current)return;
            Busy(false);
            try{journal.Remove(pending);}
            catch{h.ShowInteractionNotice("Reopen this station to recover the confirmed receipt.");}
            work?.Stop();
            if(window.Children.Count>1&&(work!=null||selected==null))window.Children.RemoveAt(window.Children.Count-1);
            work=null;
            var recipe=book.Data.Rows("recipes").FirstOrDefault(r=>r.Str("recipeDefinitionId")==pending.Evidence.Str("recipeDefinitionId"));
            if(result.Bool("success")&&!api.IsOfflineFixture){
                h.ClosePanel("Housing");h.RefreshFurniture(room);_=Refresh();
            }
            Result(result,recipe,pending.Evidence.Str("materialSource"));
        }
        async Task Refresh(){
            _=h.RefreshQuestsAsync(true);
            try{await h.RefreshGameplayAsync(h.worldGeneration,ct,null);}
            catch{if(Current)h.ShowInteractionNotice("Reopen your inventory and character sheet to refresh.");}
        }
    }
}
