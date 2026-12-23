using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private bool gameplayBusy;
    private static string GameplayPath(string name)=>name switch{"Inventory"=>"/api/game/world/inventory","Character"=>"/api/game/character-sheet","Talents"=>"/api/game/talents/active","Abilities"=>"/api/game/abilities/active",_=>throw new ArgumentException(name)};
    private async Task<JsonNode> LoadCharacterDataAsync(CancellationToken ct,bool includeProfessions)
    {
        var data=await api!.GetAsync(GameplayPath("Character"),ct);
        if(includeProfessions){try{var professions=await api.GetAsync("/api/game/professions",ct);data["professions"]=professions.At("professions")?.DeepClone();data["professionMaximumLevel"]=professions.Int("maximumLevel",50);}catch(OperationCanceledException){throw;}catch(Exception){data["professionError"]="Profession progression unavailable. Reopen the Character screen to retry.";}}
        return data;
    }
    private async Task<JsonNode> LoadAbilitiesDataAsync(CancellationToken ct)
    {
        var data=await api!.GetAsync(GameplayPath("Abilities"),ct);string id=GameplayActions.SlotId(data.At("snapshot")??data,6);
        if(id.Length>0){try{var inv=await api.GetAsync(GameplayPath("Inventory"),ct);data["slottedConsumable"]=inv.Rows("entries").FirstOrDefault(e=>e.Str("inventoryItemId")==id)?.DeepClone();}catch(OperationCanceledException){throw;}catch(Exception){}}
        return data;
    }
    private async Task RefreshGameplayAsync(int generation,CancellationToken ct,JsonNode? consumable,JsonNode? confirmedBag=null,string? switchOwner=null)
    {
        var names=panelHosts.Keys.Where(n=>n is "Inventory" or "Character" or "Talents" or "Abilities").Append("Character").Distinct().ToArray();
        var loaded=await Task.WhenAll(names.Select(async n=>(Name:n,Data:n=="Inventory"&&confirmedBag!=null?confirmedBag:n=="Character"?await LoadCharacterDataAsync(ct,panels.ContainsKey("Character")):n=="Abilities"?await LoadAbilitiesDataAsync(ct):await api!.GetAsync(GameplayPath(n),ct))));
        if(generation!=worldGeneration)return;
        if(consumable!=null){
            var inventory=loaded.FirstOrDefault(e=>e.Name=="Inventory").Data??await api!.GetAsync(GameplayPath("Inventory"),ct);
            var vitals=await api!.GetAsync("/api/game/current-vitals",ct);
            if(generation!=worldGeneration)return;
            if(!inventory.Str("characterId").Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase)||
               !vitals.Str("characterId").Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The selected adventurer changed while the consumable result was refreshing.");
            ClosePanel("Inventory");
            var (key,tint)=CombatBag.Effect(consumable);
            if(!consumable.Bool("isReplay")&&map!=null&&worldFeedback!=null&&IsActive&&!CombatOwnsInput&&CombatFeedback.Sheets.TryGetValue(key,out var effect)){
                worldFeedback.Show(key,map.PlayerEffectPoint,false,tint);
                await Task.Delay(Math.Max(1,(int)(effect.Count*1000/effect.Fps)),ct);
                if(generation!=worldGeneration)return;
            }
            var characterData=loaded.First(e=>e.Name=="Character").Data;
            if(ApplyVitals(characterData,vitals,MyCharacterId))BindEffects(vitals);
        }
        foreach(var entry in loaded){
            if(entry.Name=="Character"){
                if(switchOwner!=null){
                    if(MyCharacterId!=switchOwner||entry.Data.Str("characterId")!=switchOwner)throw new InvalidOperationException("The selected adventurer changed.");
                    ApplyClassSheet(entry.Data);
                }else{
                    sheet=entry.Data;
                    if(map!=null){
                        map.Appearance=SpineAvatar.SheetAppearance(sheet,character);
                        indoor?.ApplyAppearance(map.Appearance);map.ApplyPetSheet(sheet);map.InvalidateVisual();
                    }
                    RefreshPlayerHud();
                }
            }
            if(!panels.ContainsKey(entry.Name))continue;panelData[entry.Name]=entry.Data;
            switch(entry.Name){case "Inventory":RenderInventory(entry.Data);break;case "Character":RenderCharacter(entry.Data);break;default:RenderSkills(entry.Name,entry.Data,entry.Name=="Talents"?0:1);break;}
        }
        lastQuestRefresh=DateTime.MinValue;lastActors=lastVillageRoster=DateTime.MinValue;
    }
    // A rejected or ambiguous mutation is never replayed. Fetch authoritative state
    // before enabling a new action; if refresh fails, close affected stale windows.
    private async Task RunGameplayAsync(Func<GameplayRequest> create,Func<Task>? after=null,WorldActor? actor=null,Action<JsonNode>? completed=null)
    {
        if(gameplayBusy||housingBusy||worldLifetime==null)return;
        if(preview){ShowInteractionNotice("Local preview: no game items, Gold or skills are changed.");return;}
        gameplayBusy=true;ShowInteractionNotice("Contacting game server…");int gen=worldGeneration;var ct=worldLifetime.Token;string? error=null,summary=null;JsonNode? consumable=null;
        try{
            if(actor!=null&&!await NpcReachAsync(actor,ct))throw new InvalidOperationException("Move closer to the NPC and try again.");
            if(gen!=worldGeneration)return;
            var req=create();
            var result=await api!.SendAsync(req.Method,req.Path,req.Body,ct:ct);
            GameplayActions.CheckResult(result,req.ResultEnvelope);
            if(gen!=worldGeneration)return;
            if(completed!=null){summary=result.Str("message","Updated from server.");completed(result);}
            if(req.Path=="/api/game/home/tavern/unlock"){
                if(!result.Bool("unlocked"))throw new InvalidOperationException("The Tavern unlock could not be confirmed.");
                tavernUnlocked=true;
            }
            if(req.Path.EndsWith("/consumables/use")){
                if(!result.Bool("success")||!result.Str("characterId").Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The consumable result did not match the selected adventurer.");
                consumable=result;
            }
            if(!result.Bool("isReplay")&&!result.At("operation").Bool("isReplay"))PlayGameplayCue(req,result);
        }catch(OperationCanceledException){return;}catch(Exception ex){error=ex.Message;}
        finally{
            if(gen==worldGeneration){
                try{await RefreshGameplayAsync(gen,ct,consumable);_=RefreshGoldAsync(true);if(after!=null&&gen==worldGeneration)await after();}
                catch(OperationCanceledException){}catch(Exception ex){error=(error==null?"Refresh failed. ":error+"\nRefresh failed. ")+ex.Message;foreach(var n in new[]{"Inventory","Character","Talents","Abilities"})ClosePanel(n);if(actor!=null)ClosePanel("NPC");}
                if(gen==worldGeneration){
                    gameplayBusy=false;
                    if(error==null)ShowInteractionNotice(summary??consumable.Str("message","Updated from server."));
                    else ShowInteractionNotice(error);
                }
            }
        }
    }
    private void EnableAction(SharedUi ui,string binding,string text,bool enabled,Action action)
    {
        ui.Values[binding]=text;if(enabled)ui.Actions[binding]=action;else ui.Controls[binding]=new Button{Content=text,IsEnabled=false};
    }
    // Repeated list entries retain the exact editor row geometry, style and art slots.
    private JsonNode RepeatNode(string doc,string template,string suffix,SharedUi ui,Action? action=null)
    {
        var node=catalog.Node(doc,template)!.DeepClone();
        void Rename(JsonNode n){string old=n.Str("id");n["id"]=old+suffix;if(n.At("binding")!=null)n["binding"]=n.Str("binding")+suffix;foreach(var child in n.Rows("children"))Rename(child);}
        Rename(node);if(action!=null)ui.Actions[node.Str("id")]=action;return node;
    }
    private FrameworkElement CreateDragIcon(object payload)
    {
        // Reuse the Android editor's original square icon and count badge; omit
        // bag caption/slot number so only the miniature dragged item is shown.
        var ui=PanelUi("Inventory");var item=(payload as ItemDrag)?.Item??(payload as DonationDrag)?.Item;
        var ability=(payload as AbilityDrag)?.Ability;
        ui.Images["inventory.cell.icon"]=item!=null?ItemArt("Inventory",item):AbilityPresentation.Icon(catalog,ability);
        ui.Hidden.UnionWith(new[]{"cellCaption","cellFlag","cellEmpty"});
        int quantity=item.Int("quantity",1);
        if(quantity>1)ui.Values["inventory.cell.quantity"]=quantity.ToString();else ui.Hidden.Add("cellQty");
        return ui.Render("itemCell",DragGhost.IconSize,DragGhost.IconSize);
    }
    private void DragSource(FrameworkElement element,string format,object payload,Action<bool>? highlight=null)
    {
        if(element is Panel panel&&panel.Background==null)panel.Background=Brushes.Transparent;
        Point? start=null;
        element.PreviewMouseLeftButtonDown+=(_,e)=>{if(!gameplayBusy)start=e.GetPosition(element);};
        element.PreviewMouseLeftButtonUp+=(_,_)=>start=null;
        element.PreviewMouseMove+=(_,e)=>{
            if(start is not {} p||e.LeftButton!=MouseButtonState.Pressed||gameplayBusy)return;
            var d=e.GetPosition(element)-p;
            if(Math.Abs(d.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(d.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            start=null;e.Handled=true;element.ReleaseMouseCapture();
            double originalOpacity=element.Opacity;
            using var ghost=new DragGhost(root,CreateDragIcon(payload));
            GiveFeedbackEventHandler follow=(_,_)=>ghost.FollowPointer();
            element.GiveFeedback+=follow;
            try{
                element.Opacity=originalOpacity*.55;highlight?.Invoke(true);
                DragDrop.DoDragDrop(element,new DataObject(format,payload),DragDropEffects.Move);
            }
            finally{
                // On drop, Escape cancellation, or an exception restore the
                // source and remove the ghost. Do not change inventory state.
                element.GiveFeedback-=follow;element.Opacity=originalOpacity;highlight?.Invoke(false);
            }
        };
    }
    private static void DropTarget<T>(FrameworkElement element,string format,Func<T,bool> accepts,Action<T> drop) where T:class
    {
        if(element is Panel panel&&panel.Background==null)panel.Background=Brushes.Transparent;element.AllowDrop=true;double opacity=element.Opacity;
        bool Valid(DragEventArgs e,out T? value){value=e.Data.GetDataPresent(format,false)?e.Data.GetData(format,false) as T:null;return value!=null&&accepts(value);}
        void Over(object sender,DragEventArgs e){var ok=Valid(e,out _);e.Effects=ok?DragDropEffects.Move:DragDropEffects.None;element.Opacity=ok?.8:opacity;e.Handled=true;}
        element.DragEnter+=Over;element.DragOver+=Over;element.DragLeave+=(_,_)=>element.Opacity=opacity;
        element.Drop+=(_,e)=>{element.Opacity=opacity;bool ok=Valid(e,out var value);e.Effects=ok?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;if(ok)element.Dispatcher.BeginInvoke(()=>drop(value!));};
    }
    private sealed record ItemDrag(JsonNode Data,JsonNode Item);
    private sealed record AbilityDrag(JsonNode Snapshot,JsonNode Ability);
}

