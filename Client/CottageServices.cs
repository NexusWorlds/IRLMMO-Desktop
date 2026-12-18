using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    JsonNode? openEquipmentService;
    async Task RefreshClassStorage(IndoorView view){
        if(view!=indoor||!view.Cottage)return;
        RefreshFurniture(view);
        if(openEquipmentService is not {} service||!panels.ContainsKey("Housing"))return;
        if(!view.CanReach(service)){ClosePanel("Housing");return;}
        await LoadStorage(view,service);
    }
    const string BagApi="/api/game/world/inventory";
    void OpenCottageService(IndoorView view,JsonNode service){
        if(view.Editing||!view.CanReach(service)||housingBusy)return;
        switch(service.Str("serviceType")){
            case "shared_storage":case "equipment_storage":
                if(!view.Owner){ShowInteractionNotice("Only the homeowner can use this storage.");return;}
                if(preview)PreviewStorage(view,service);else _=LoadStorage(view,service);break;
            case "mailbox":_=OpenMailbox(view,service);break;
            case "crafting_station":_=HomeRecipes(view,service);break;
            default:ShowInteractionNotice("This service isn't available yet.");break;
        }
    }
    static string StorePath(JsonNode service)=>HomeApi+(service.Str("serviceType")=="shared_storage"?"/storage":"/equipment-storage/"+Uri.EscapeDataString(service.Str("anchorId")));
    async Task LoadStorage(IndoorView view,JsonNode service,GameplayRequest? write=null){
        if(view!=indoor||!view.Owner||view.Editing||!view.CanReach(service))return;
        await HousingRequest(view,async ct=>{
            if(write!=null){
                var reply=await api!.SendAsync(write.Method,write.Path,write.Body,ct:ct);
                GameplayActions.CheckResult(reply,write.ResultEnvelope);
                if(!ct.IsCancellationRequested){ClosePanel("Inventory");RefreshFurniture(view);}
            }
            var root=await api!.GetAsync(StorePath(service)+"?instanceId="+Uri.EscapeDataString(view.Local.Id),ct);
            var store=root.At("storage")??root.At("equipmentStorage")??root;
            if(store.Str("instanceId")!=view.Local.Id||store.Str("anchorId",service.Str("anchorId"))!=service.Str("anchorId"))throw new InvalidOperationException();
            var bag=await api.GetAsync(BagApi,ct);
            return ()=>RenderStorage(view,service,store,bag);
        },()=>_=LoadStorage(view,service));
    }
    static GameplayRequest StorageTransfer(IndoorView view,JsonNode service,JsonNode store,JsonNode bag,JsonNode item,bool deposit,int count,int? slot){
        if(!view.Owner||view.Editing||!view.CanReach(service)||store.Str("instanceId")!=view.Local.Id)throw new InvalidOperationException("Move closer to storage.");
        if(service.Str("serviceType")=="shared_storage")return BankItemRequest(view.Local.Id,item,deposit,count,slot,store,bag,false);
        var command=new JsonObject{["instanceId"]=view.Local.Id,["clientActionId"]=Guid.NewGuid().ToString(),
            ["itemId"]=GameplayActions.Id(item,"inventoryItemId"),["expectedItemRowVersion"]=GameplayActions.Version(item,"rowVersion"),
            ["expectedInventoryContentRevision"]=GameplayActions.Version(bag.At("grid"),"contentRevision")};
        command["expectedInventoryContentRevision"]=GameplayActions.Version(store,"inventoryContentRevision");
        return new(HttpMethod.Post,StorePath(service)+(deposit?"/deposit":"/withdraw"),command,"transfer");
    }
    // InventoryItemBorderPolicy.kt applies a live semantic border over the editor cell.
    internal static string ItemFrameColor(JsonNode item){
        string Value(string key)=>item.Str(key).Trim().ToLowerInvariant();
        string Key(string key)=>Value(key).Replace('-','_').Replace(' ','_');
        string id=Value("itemDefinitionId"),icon=Value("iconKey"),kind=Key("itemType"),group=Key("category");
        bool Has(params string[] values)=>values.Contains(kind)||values.Contains(group);
        if(Has("quest","quest_item","quest_items")||id.StartsWith("quest.")||id.StartsWith("quest_")||icon.StartsWith("inventory.quest."))return "#4A90E2";
        if(Has("companion","companions","pet","pets")||id.StartsWith("companion.")||id.StartsWith("companion_")||id.StartsWith("pet.")||icon.StartsWith("companion.pet.")||icon.StartsWith("pet."))return "#2FB7A8";
        if(Has("consumable","consumables","potion","potions","food","foods","elixir","elixirs")||icon.StartsWith("inventory.consumable."))return "#D6A43A";
        return Key("quality")=="fine"||Key("rarity") is not ("" or "common" or "basic" or "normal" or "standard")?"#4FBF6B":"#D8D8D8";
    }
    void RenderStoredItem(string kind,string title,JsonNode item,bool bag,string? reason,Action back){
        string frame=kind switch{"wardrobe"=>"ui274","weapons_rack"=>"ui289","jewelry_stand"=>"ui304",_=>"ui259"};
        var node=catalog.Node(PanelDocument("Storage"),frame)!;
        var ui=PanelUi("Storage",node.Str("when"));
        ui.Values["ui.heading"]=title;ui.Actions["ui.close"]=()=>ClosePanel("Housing");
        ui.Images["ui.detailIcon"]=ItemArt("Inventory",item);
        ui.Values["ui.itemName"]=item.Str(bag?"name":"displayName");
        ui.Values["ui.rarity"]=item.Str("rarity");
        ui.Values["ui.description"]=item.Str("description");
        ui.Values["ui.facts"]="Quantity "+item.Int("quantity",1)+(item.Int("minimumClassLevel")>0?" • Required level "+item.Int("minimumClassLevel"):"")+
            (item.At("allowedClassNames") is JsonArray names?" • "+string.Join(", ",names.Select(x=>x?.ToString())):"");
        int index=item.Int(bag?"containerSlot":"storageSlot",-1);
        ui.Values["ui.location"]=(bag?"Backpack":title)+(index<0?"":" • Slot "+(index+1));
        ui.Values["ui.binding"]=item.Str("bindingStatus").Replace('_',' ');
        ui.Values["ui.hint"]=reason??(bag?"Drag this item into storage to deposit it.":"Drag this item to your backpack to withdraw it.");
        ui.Actions["ui.back"]=back;
        ShowSharedPanel("Housing",ui,frame,"Storage");
    }
    void RenderStorage(IndoorView view,JsonNode service,JsonNode store,JsonNode bag,string sort="class"){
        if(view!=indoor||!view.Owner)return;
        if(!panels.ContainsKey("Housing"))OpenPanel("Housing");
        string kind=store.Str("storageKind");
        string id=kind switch{"wardrobe"=>"ui128","weapons_rack"=>"ui186","jewelry_stand"=>"ui244",_=>"ui70"};
        var ui=PanelUi("Storage",catalog.Node(PanelDocument("Storage"),id)!.Str("when"));
        bool shared=service.Str("serviceType")=="shared_storage";
        string instanceId=view.Local.Id;
        var backpack=bag.At("grid");
        long content=store.Long("contentRevision"),layout=store.Long("layoutRevision"),inv=backpack.Long("contentRevision");
        string title=service.Str("displayName","Shared Storage");
        string accepted=kind switch{"weapons_rack"=>"weapon","jewelry_stand"=>"accessory",_=>"armor"};
        bool Allowed(JsonNode item)=>!item.Bool("isEquipped")&&!item.Bool("isMoveLocked")&&item.Int("reservedQuantity")==0&&item.At("containerSlot")!=null&&(shared||item.Str("itemType").Equals(accepted,StringComparison.OrdinalIgnoreCase));
        void Run(GameplayRequest req)=>_=LoadStorage(view,service,req);
        void Write(string suffix,object body)=>Run(new(HttpMethod.Post,StorePath(service)+suffix,body,suffix switch{"/organize"=>"organize","/move"=>"move",_=>"expansion"}));
        static string Classes(JsonNode item)=>item.At("allowedClassNames") is JsonArray a?string.Join(", ",a.Select(x=>x?.ToString())):"";
        void ShowItem(JsonNode item,bool deposit,int? slot){
            if(slot!=null){
                if(preview||housingBusy||deposit&&!Allowed(item))return;
                int max=shared?item.Int("quantity",1):1;
                void Transfer(int count){
                    if(view!=indoor||!panels.ContainsKey("Housing")||!view.CanReach(service)||count<1||count>max){
                        ShowInteractionNotice("Check your distance and quantity.");return;
                    }
                    try{Run(StorageTransfer(view,service,store,bag,item,deposit,count,slot));}
                    catch(InvalidOperationException ex){ShowInteractionNotice(ex.Message);}
                }
                if(max==1){Transfer(1);return;}
                var field=new TextBox{Text=max.ToString(),MaxLength=9,Foreground=Brushes.White};
                TradeQuestion("ui957",()=>Transfer(int.TryParse(field.Text,out var value)?value:0),
                    (deposit?"Store ":"Withdraw ")+item.Str(deposit?"name":"displayName"),$"Quantity (1-{max})",field,PanelDocument("Storage"),"Confirm");
                return;
            }
            RenderStoredItem(kind,title,item,deposit,deposit&&!Allowed(item)?"Item unavailable for this fixture.":null,()=>RenderStorage(view,service,store,bag,sort));
        }
        // HousingLayout.kt repeats a four-column page independently of the scroll viewport.
        var frameNode=catalog.Node(PanelDocument("Storage"),id)!;
        JsonNode Part(string role)=>frameNode.Rows("children").SelectMany(n=>n.Rows("children")).First(n=>n.Str("binding")==role);
        FrameworkElement? Cell(Canvas canvas,JsonNode[] templates,int index,JsonNode? item,string badge,double stripHeight=0){
            int count=templates.Length;
            var slot=templates[index%count];
            double page=stripHeight>0?stripHeight:((count+3)/4)*canvas.Width/4;
            if(ui.Box(slot,canvas.Width,page) is not {} box)return null;
            box.Y+=index/count*page;
            if(stripHeight>0){
                double side=Math.Min(box.Width,box.Height);
                box=new Rect(box.X+(box.Width-side)/2,box.Y+(box.Height-side)/2,side,side);
            }else box.Height=box.Width;
            var cell=new SharedUi(catalog,PanelDocument("Storage"),"Phone",ui.Scene);
            var layers=new List<JsonNode>();
            void Layer(string key){
                var layer=slot.Rows("children").Concat(templates.SelectMany(t=>t.Rows("children"))).FirstOrDefault(n=>n.Str("binding")==key);
                if(layer!=null)layers.Add(layer);
            }
            if(item==null){
                Layer("ui.emptyLabel");
                cell.Values["ui.emptyLabel"]=stripHeight>0?"+":(index+1).ToString();
            }else{
                slot=slot.DeepClone();slot["stroke"]=ItemFrameColor(item);
                Layer("ui.itemIcon");cell.Images["ui.itemIcon"]=ItemArt("Inventory",item);
                if(badge!=""){Layer("ui.badge");cell.Values["ui.badge"]=badge;}
            }
            cell.Collections[slot.Str("id")]=()=>layers;
            var element=cell.Build(slot,box.Width,box.Height);
            SharedUi.Put(canvas,element,box);
            canvas.Height=Math.Max(canvas.Height,box.Bottom+3);
            return element;
        }
        FrameworkElement Slots(bool player,double w){
            var source=player?bag:store;var meta=player?backpack:store;
            int capacity=Math.Clamp(meta.Int("capacitySlots"),0,2000),cols=4;
            var items=source.Rows(player?"entries":"items").Where(x=>!x.Bool("isEquipped")&&x.Str("equippedSlotKey")=="");
            if(player&&!shared){
                items=items.Where(x=>x.Str("itemType").Equals(accepted,StringComparison.OrdinalIgnoreCase));
                capacity=Math.Max(2*cols,((items.Count()+cols-1)/cols)*cols);
            }
            var slots=new JsonNode?[capacity];
            if(!shared){
                var ordered=sort=="level"?items.OrderBy(x=>x.Int("minimumClassLevel")).ThenBy(Classes,StringComparer.OrdinalIgnoreCase):
                    items.OrderBy(Classes,StringComparer.OrdinalIgnoreCase).ThenBy(x=>x.Int("minimumClassLevel"));
                int index=0;foreach(var i in ordered.ThenBy(x=>x.Str(player?"name":"displayName")).Take(capacity))slots[index++]=i;
            }else foreach(var i in items){int slot=i.Int(player?"containerSlot":"storageSlot",-1);if(slot>=0&&slot<capacity)slots[slot]=i;}
            var grid=new Canvas{Width=w,Height=0};
            var templates=Part(player?"ui.bag":"ui.vault").Rows("children").ToArray();
            for(int index=0;index<capacity;index++){
                int dest=index;var item=slots[index];
                var tile=Cell(grid,templates,index,item,item.Int("quantity")>1?item.Str("quantity"):"");
                if(tile==null)continue;
                if(item!=null){
                    tile.ToolTip=item.Str(player?"name":"displayName");tile.Cursor=Cursors.Hand;
                    tile.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;ShowItem(item,player,null);};
                    if(player&&!Allowed(item))tile.Opacity=.45;
                    else if(!preview)DragSource(tile,"housing.item",new ItemDrag(source,item));
                }
                if(preview)continue;
                DropTarget<ItemDrag>(tile,"housing.item",d=>!housingBusy&&(d.Data==bag||d.Data==store)&&(shared||d.Data!=source),d=>{
                    if(d.Data!=source){ShowItem(d.Item,!player,dest);return;}
                    if(player){
                        if(d.Item.Int("containerSlot")!=dest)try{Run(GameplayActions.Move(bag,d.Item,dest));}catch(InvalidOperationException ex){ShowInteractionNotice(ex.Message);}
                    }else if(d.Item.Int("storageSlot")!=dest)Write("/move",new{instanceId,clientActionId=Guid.NewGuid(),storageItemId=d.Item.Str("storageItemId"),
                        expectedSourceSlot=d.Item.Int("storageSlot"),destinationSlot=dest,expectedLayoutRevision=layout,expectedItemRowVersion=d.Item.Long("rowVersion")});
                });
            }
            return new ScrollViewer{Content=grid,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        }
        ui.Values["ui.heading"]=title;ui.Actions["ui.close"]=()=>ClosePanel("Housing");
        ui.Values["ui.stored"]=$"Stored   {store.Int("occupiedSlots")}/{store.Int("capacitySlots")}";
        ui.Values["ui.bagTitle"]=$"Backpack   {backpack.Int("occupiedSlots")}/{backpack.Int("capacitySlots")}";
        ui.Values["ui.status"]=preview?"Local preview. Transfers are disabled.":shared?"Click for details or drag between slots.":"Class switches use this storage even away from home.";
        ui.Actions["ui.retry"]=()=>_=LoadStorage(view,service);
        ui.Actions["ui.classSort"]=()=>RenderStorage(view,service,store,bag,"class");
        ui.Actions["ui.levelSort"]=()=>RenderStorage(view,service,store,bag,"level");
        ui.Actions["ui.sort"]=()=>Write("/organize",new{instanceId,clientActionId=Guid.NewGuid(),expectedContentRevision=content,expectedLayoutRevision=layout});
        ui.Factories["ui.vault"]=(w,h)=>Slots(false,w);ui.Factories["ui.bag"]=(w,h)=>Slots(true,w);
        foreach(string binding in new[]{"ui.capacity","ui.bagCapacity"}){
            var data=binding=="ui.capacity"?store:backpack;
            var fill=Part(binding).Rows("children").Single(n=>n.Str("binding")==binding+"Fill");
            var fraction=Math.Clamp(data.Num("occupiedSlots")/Math.Max(1,data.Num("capacitySlots")),0,1);
            ui.Factories[binding]=(w,h)=>{
                var bar=ui.Build(fill,w*fraction,h);bar.HorizontalAlignment=HorizontalAlignment.Left;return bar;
            };
        }
        ui.Values["ui.expansion"]=$"Chests   •   {store.Int("baseCapacitySlots",store.Int("capacitySlots"))} + {store.Int("expansionCapacitySlots")}";
        ui.Selected.Add(sort=="level"?"ui.levelSort":"ui.classSort");
        ui.Factories["ui.chests"]=(w,h)=>{
            var grid=new Canvas{Width=w,Height=h};
            var templates=Part("ui.chests").Rows("children").ToArray();
            for(int i=0;i<4;i++){
                int expansionSlot=i;var current=store.Rows("expansionSlots").FirstOrDefault(s=>s.Int("slotIndex")==expansionSlot);
                bool used=current.Bool("isOccupied");
                void Install(JsonNode item)=>HomeConfirm("Expand storage","Install "+item.Str("name")+"?","Install",()=>Write("/expansions/install",new{instanceId,clientActionId=Guid.NewGuid(),
                    inventoryItemId=item.Str("inventoryItemId"),expansionSlot,expectedStorageContentRevision=content,expectedInventoryContentRevision=inv,expectedItemRowVersion=item.Long("rowVersion")}));
                var cell=Cell(grid,templates,i,used?current:null,"+"+current.Int("addedCapacitySlots"),h);
                if(cell==null)continue;
                cell.Cursor=Cursors.Hand;
                cell.MouseLeftButtonUp+=(_,e)=>{
                    e.Handled=true;
                    if(used)HomeConfirm("Remove expansion","Return this expansion to your bag?","Remove",()=>Write("/expansions/remove",new{instanceId,clientActionId=Guid.NewGuid(),expansionSlot,
                        expectedStorageContentRevision=content,expectedInventoryContentRevision=inv,expectedInstalledItemRowVersion=current.Long("itemRowVersion")}));
                    else{
                        var rows=new StackPanel();
                        foreach(var item in bag.Rows("entries").Where(x=>x.Str("itemType")=="storage_expansion"&&Allowed(x)))HomeRow(rows,item.Str("name"),()=>Install(item));
                        if(rows.Children.Count==0)HomeText(rows,"No storage expansions in your bag.");
                        HomeRow(rows,"Back",()=>RenderStorage(view,service,store,bag));HousingPanel("ui250","Storage expansions",rows);
                    }
                };
                if(!used)DropTarget<ItemDrag>(cell,"housing.item",d=>d.Data==bag&&d.Item.Str("itemType")=="storage_expansion",d=>Install(d.Item));
            }
            return grid;
        };
        openEquipmentService=shared?null:service;
        ShowSharedPanel("Housing",ui,id,"Storage");
        ModalLesson("Housing","home_storage","first_storage");
    }
    internal static bool RequiresMiniGame(string station)=>CraftWork.Kind(station)!=string.Empty;
}
