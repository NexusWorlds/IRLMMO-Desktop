using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    // A desktop popup is a phone-sized editor viewport. The only independent
    // desktop geometry is the overall scale and draggable window position.
    private const double PhoneW = 440, PhoneH = 840;
    private readonly Dictionary<string, StackPanel> panelHosts = new();
    private readonly Dictionary<string, JsonNode> panelData = new();
    private string PanelDocument(string name) => name switch {
        "Progress"=>ProgressDoc,"Classes"=>"Adventurers.editor.json","Storage"=>"Housing.editor.json","Inventory"=>"Inventory.editor.json", "Character"=>"Character.editor.json", "Quests"=>"Quests.editor.json",
        "Talents" or "Abilities"=>"Talents.editor.json", "Auction"=>"AuctionHouse.editor.json","NPC"=>"Npcs.editor.json", "Social"=>"Social.editor.json","Guild"=>"Guild.editor.json", _=>"Windows.editor.json" };
    private string FrameId(string name) => name switch { "Appearance"=>"styleRoom","Progress"=>"ui40","Classes"=>"ui198","Inventory"=>"bagFrame","Character"=>"sheetFrame","Quests"=>"questFrame","Talents" or "Abilities"=>"skillsFrame","Auction"=>"marketFrame","NPC"=>"npcFrame","Social"=>"socialWindow","Guild"=>"guildWindow","Trade"=>"ui246",_=>"ui310" };
    private Rect PanelBox(string name,string? id=null) => UiCatalog.Frame(catalog.Node(PanelDocument(name),id??FrameId(name))!,PhoneW,PhoneH,"Phone")!.Value;
    private SharedUi PanelUi(string name,string scene="Always")=>new(catalog,PanelDocument(name),"Phone",scene);
    private void OpenPanel(string name,int? requestedPage=null,bool journal=false,string? focusPage=null,string goal="",bool titles=false)
    {
        if(floating==null)return;
        if(panels.TryGetValue(name,out var existing)){RemovePanel(name,existing);return;}
        audio.Play(name=="Inventory"?"BAG":"OPEN");
        var b=PanelBox(name); var host=new StackPanel { Width=b.Width, Height=b.Height };
        var frame=new Border { Child=new Viewbox { Child=host, Stretch=Stretch.Uniform },Tag=name,ClipToBounds=true };
        panels[name]=frame;panelHosts[name]=host;ScalePanel(frame);
        var start=positions.GetValueOrDefault(name,new Point((root.ActualWidth-frame.Width)/2+panels.Count*16,(root.ActualHeight-frame.Height)/2));
        Canvas.SetLeft(frame,start.X);Canvas.SetTop(frame,start.Y);floating.Children.Add(frame);BringFront(frame);ClampPanel(frame);
        frame.PreviewMouseDown+=(_,_)=>BringFront(frame);
        if(name=="Progress"){_=LoadProgress(true,journal,focusPage,goal,titles);return;}
        if(name=="Classes"){OpenClasses();return;}
        if(name=="Quests"){OpenQuestLog(host);return;}
        if(name is "Appearance" or "NPC" or "Social" or "Guild" or "Trade" or "Housing")return;
        _=PopulatePanelAsync(name,host,frame,requestedPage);
    }
    private void ScalePanel(Border frame)
    {
        var host=panelHosts[(string)frame.Tag];var b=new Rect(0,0,host.Width,host.Height);var scale=Math.Min(1,Math.Min(Math.Max(1,root.ActualWidth-24)/b.Width,Math.Max(1,root.ActualHeight-90)/b.Height));frame.Width=b.Width*scale;frame.Height=b.Height*scale;
    }
    private void ShowSharedPanel(string name,SharedUi ui,string? id=null,string? source=null)
    {
        if(!panelHosts.TryGetValue(name,out var host)||!panels.TryGetValue(name,out var frame))return;
        var previous=host.Tag as (string Scene,ScrollViewer Scroll)?;
        var offset=previous?.Scene==ui.Scene?previous.Value.Scroll.VerticalOffset:0;
        var b=PanelBox(source??name,id);host.Children.Clear();host.Width=b.Width;host.Height=b.Height;
        host.Children.Add(ui.Render(id??FrameId(name),b.Width,b.Height));ScalePanel(frame);ClampPanel(frame);
        if(name is "Social" or "Guild"){
            host.Tag=ui.PageScroll==null?null:(ui.Scene,ui.PageScroll);
            if(offset>0)ui.PageScroll?.ScrollToVerticalOffset(offset);
        }
        // Drag the existing editor title, not an extra Windows title bar.
        var titleId=(source??name) switch {"Inventory"=>id=="detailFrame"?"detailTitle":"bagTitle","Character"=>"sheetTitle","Quests"=>id=="questDetail"?"detailTitle":"questTitle","Talents" or "Abilities"=>"skillsTitle","Auction"=>"marketTitle","NPC"=>"npcName","Social" or "Guild"=>"title",_=>"ui310"};
        var title=ui.Elements.GetValueOrDefault(id==null?titleId:id+"Title")??ui.Elements.GetValueOrDefault(titleId)??ui.Elements.Values.FirstOrDefault(x=>Equals(x.Tag,"ui.heading"));
        if(title!=null)AttachDrag(name,frame,title);
    }
    private void AttachDrag(string name,Border frame,FrameworkElement title)
    {
        title.Cursor=Cursors.SizeAll;Point start=default,origin=default;bool dragging=false;
        title.MouseLeftButtonDown+=(_,e)=>{if(floating==null)return;start=e.GetPosition(floating);origin=new(Canvas.GetLeft(frame),Canvas.GetTop(frame));dragging=true;title.CaptureMouse();e.Handled=true;};
        title.MouseMove+=(_,e)=>{if(!dragging||floating==null||e.LeftButton!=MouseButtonState.Pressed)return;var delta=e.GetPosition(floating)-start;Canvas.SetLeft(frame,origin.X+delta.X);Canvas.SetTop(frame,origin.Y+delta.Y);ClampPanel(frame);};
        title.MouseLeftButtonUp+=(_,_)=>{dragging=false;title.ReleaseMouseCapture();positions[name]=new(Canvas.GetLeft(frame),Canvas.GetTop(frame));layoutPreferences?.Save(positions);};title.LostMouseCapture+=(_,_)=>dragging=false;
    }
    private void BringFront(Border frame){foreach(var other in panels.Values)Panel.SetZIndex(other,ReferenceEquals(other,frame)?1000:Math.Min(999,Panel.GetZIndex(other)));}
    private void RemovePanel(string name,Border frame){if(name=="Settings")settingsDiscord=null;if(name=="Social")presencePreview=null;audio.Play("CLOSE");positions[name]=new(Canvas.GetLeft(frame),Canvas.GetTop(frame));floating?.Children.Remove(frame);panels.Remove(name);panelHosts.Remove(name);panelData.Remove(name);if(name=="Housing"){openEquipmentService=null;mailRefresh=null;CloseTradePrompt();}if(name=="Guild")bank=null;if(name=="Quests")questBody=null;layoutPreferences?.Save(positions);Focus();}
    private void ClosePanel(string name){if(panels.TryGetValue(name,out var frame))RemovePanel(name,frame);}
    private void ClampPanel(Border frame){Canvas.SetLeft(frame,Math.Clamp(Canvas.GetLeft(frame),0,Math.Max(0,root.ActualWidth-frame.Width)));Canvas.SetTop(frame,Math.Clamp(Canvas.GetTop(frame),0,Math.Max(0,root.ActualHeight-frame.Height-80)));}
    private void ClampAllPanels(){foreach(var f in panels.Values){ScalePanel(f);ClampPanel(f);}}
    private async Task PopulatePanelAsync(string name,StackPanel body,Border frame,int? requestedPage=null)
    {
        if(name=="Settings"){RenderSettings();return;}
        body.Children.Clear();body.Children.Add(Label("Loading…",14,muted));var generation=worldGeneration;
        try
        {
            var path=name switch {"Inventory"=>"/api/game/world/inventory","Character"=>"/api/game/character-sheet","Talents"=>"/api/game/talents/active",_=>"/api/game/abilities/active"};
            if(name=="Inventory"&&!preview&&indoor is {Editing:true} view&&worldLifetime!=null){
                await RefreshPlacementInventory(view,worldLifetime.Token);
                if(generation!=worldGeneration||!panels.ContainsKey(name))return;
            }
            var data=preview?DemoData.For(name):name=="Character"?await LoadCharacterDataAsync(worldLifetime?.Token??default,true):name=="Abilities"?await LoadAbilitiesDataAsync(worldLifetime?.Token??default):await api!.GetAsync(path,worldLifetime?.Token??default);
            if(generation!=worldGeneration||!panels.TryGetValue(name,out var active)||!ReferenceEquals(active,frame))return;
            panelData[name]=data;
            switch(name){case "Inventory":RenderInventory(data);break;case "Character":if(requestedPage==4)RenderClassList(data);else RenderCharacter(data);break;default:RenderSkills(name,data,requestedPage??(name=="Talents"?0:1));break;}
        }
        catch(Exception ex){if(generation!=worldGeneration)return;body.Children.Clear();body.Children.Add(Label(ex.Message));body.Children.Add(Button("Retry",()=>_=PopulatePanelAsync(name,body,frame)));body.Children.Add(Button("Close",()=>ClosePanel(name)));}
    }
    private void RenderInventory(JsonNode data)
    {
        const string name="Inventory";var ui=PanelUi(name);ui.Actions["inventory.close"]=()=>ClosePanel(name);ui.Actions["inventory.return"]=()=>ClosePanel(name);ui.Actions["inventory.sheet"]=()=>{ClosePanel(name);OpenPanel("Character");};
        var entries=data.Rows("entries").Where(e=>!e.Bool("isEquipped")&&string.IsNullOrWhiteSpace(e.Str("equippedSlotKey"))).ToList();
        var grid=data.At("grid");var capacity=Math.Clamp(grid.Int("capacitySlots",Math.Max(24,entries.Count)),0,1024);var columns=Math.Clamp(grid.Int("columnCount",4),3,8);var rows=(capacity+columns-1)/columns;
        var slots=new JsonNode?[capacity];foreach(var item in entries){var i=item.Int("containerSlot",-1);if(i>=0&&i<slots.Length&&slots[i]==null)slots[i]=item;}
        ui.Values["inventory.owner"]=sheet.At("character").Str("name",character.Str("name"));ui.Values["inventory.classLevel"]=ClassLabel(sheet);ui.Values["inventory.used"]=$"{entries.Count}/{capacity}";ui.Values["inventory.quantity"]=entries.Sum(e=>e.Int("quantity")).ToString();ui.Values["inventory.rows"]=rows.ToString();ui.Values["inventory.capacity"]=$"{capacity} inventory slots";ui.Values["inventory.instructions"]="Drag items to empty slots or equipment. Click an item for details.";ui.Values["inventory.gridTitle"]=$"Inventory Grid  •  {columns} x {rows}";ui.Values["inventory.revision"]=grid.Str("layoutRevision");
        var bagSlots=(data.At("expansion")??data.At("expansionSlots")).Rows("slots").ToArray();
        ui.Factories["expansion"]=(w,h)=>{
            var c=new Canvas{Width=w,Height=h};foreach(var n in catalog.Node(PanelDocument(name),"expansion").Rows("children").Where(n=>n.Str("id")!="bagCell"))if(ui.Box(n,w,h) is {} r)SharedUi.Put(c,ui.Build(n,r.Width,r.Height),r);
            var cell=(w-34)/4;for(int i=0;i<4;i++){var slot=bagSlots.FirstOrDefault(s=>s.Int("slotIndex")==i);var local=PanelUi(name);var occupied=slot.Bool("isOccupied");local.Images["inventory.bag.icon"]=occupied?ItemArt(name,slot):null;local.Values["inventory.bag.bonus"]=occupied?$"+{slot.Int("addedCapacitySlots")}":"";local.Values["inventory.bag.name"]=slot.Str("displayName");local.Values["inventory.bag.empty"]=occupied?"":"Empty";var tile=local.Render("bagCell",cell,cell);WireExpansionCell(tile,data,slot,i);SharedUi.Put(c,tile,new Rect(13+i*(cell+3),66,cell,cell));}return c;};
        var viewport=PanelBox(name).Width-8;var sectionW=viewport-28;var cellSize=(sectionW-26-(columns-1)*4)/columns;ui.Heights["itemGrid"]=Math.Max(80,52+rows*(cellSize+4));
        ui.Factories["itemGrid"]=(w,h)=>{
            var c=new Canvas{Width=w,Height=h};var n=catalog.Node(PanelDocument(name),"gridTitle")!;if(ui.Box(n,w,h) is {} r)SharedUi.Put(c,ui.Build(n,r.Width,r.Height),r);
            var size=(w-26-(columns-1)*4)/columns;for(int i=0;i<slots.Length;i++){var item=slots[i];var local=PanelUi(name);local.Images["inventory.cell.icon"]=item==null?null:ItemArt(name,item);local.Values["inventory.cell.name"]=item.Str("name",item.Str("displayName"));local.Values["inventory.cell.position"]=item==null?"":$"Slot {i+1}";local.Values["inventory.cell.quantity"]=item==null?"":item.Int("quantity",1).ToString();local.Values["inventory.cell.flag"]=item.Bool("isMoveLocked")?"Locked":"";if(!item.Bool("isMoveLocked"))local.Hidden.Add("cellFlag");local.Values["inventory.cell.empty"]=item==null?"":"";if(item==null){local.Hidden.Add("cellCaption");local.Hidden.Add("cellQty");local.Hidden.Add("cellFlag");}else local.Actions["inventory.cell"]=()=>OpenInventoryItem(data,item);var tile=local.Render("itemCell",size,size);WireBagCell(tile,data,item,i);SharedUi.Put(c,tile,new Rect(13+i%columns*(size+4),44+i/columns*(size+4),size,size));}return c;};
        ShowSharedPanel(name,ui);
    }
    private ImageSource? ItemArt(string name,JsonNode? item)=>catalog.Graphic(PanelDocument(name),item.Str("iconKey").Trim().ToLowerInvariant())??catalog.Art("icon_inventory_fallback_"+(item.Str("category").ToLowerInvariant() switch {"weapon"=>"weapon","equipment" or "armor"=>"equipment","material"=>"material","consumable"=>"consumable","quest"=>"quest",_=>"miscellaneous"}));
    private string ClassLabel(JsonNode? data)=>$"{data.At("currentClass").Str("className",character.Str("currentClassName"))}  •  Level {data.At("currentClass").Int("level",character.Int("level",1))}";
    private void RenderItemDetail(JsonNode data,JsonNode item,BankSession? vault=null)
    {
        const string name="Inventory";var ui=PanelUi(name,"Item details");ui.Images["item.icon"]=ItemArt(name,item);ui.Values["item.name"]=item.Str("name",item.Str("displayName"));ui.Values["item.type"]=item.Str("rarity")+"  •  "+item.Str("category");ui.Values["item.description"]=item.Str("description");ui.Actions["item.close"]=()=>RenderInventory(data);
        ui.Values["item.owned"]=$"{item.Int("quantity",1)} / {item.Int("stackLimit",1)}";ui.Values["item.category"]=item.Str("category");ui.Values["item.binding"]=item.Str("bindingStatus");ui.Values["item.quality"]=item.Str("quality","standard");ui.Values["item.position"]=$"Slot {item.Int("containerSlot",0)+1}";ui.Values["item.move"]=item.Bool("isMoveLocked")?"Locked":"Available";ui.Values["item.reserved"]=item.Int("reservedQuantity").ToString();ui.Values["item.version"]=item.Str("rowVersion");ui.Values["item.definition"]=item.Str("itemDefinitionId");ui.Values["item.iconKey"]=item.Str("iconKey");
        if(vault!=null){
            ShowBankDetail(vault,ui,item,ReferenceEquals(data,vault.Bag));return;
        }
        bool recipe=GameplayActions.Recipe(item),consume=GameplayActions.Consumable(item),bag=PersonalBag(item);
        var definition=item.Str("itemDefinitionId").ToLowerInvariant();
        if((definition is "quest.home_seed" or "quest.relocation_seed")&&!item.Bool("isEquipped")&&item.At("containerSlot")!=null&&item.Int("quantity")>0){
            bool relocate=definition=="quest.relocation_seed";
            ui.Values["useTitle"]="Quest Item Action";
            ui.Values["item.effect"]=relocate?RelocationHint+"Checking relocation cooldown.":"Plants here after two seconds without another prompt. The seed is used only on success.";
            EnableAction(ui,"item.use",relocate?"Plant":"Use",item.Int("reservedQuantity")==0,()=>_=PlantSite(item,relocate));
        }else if(item.Str("itemDefinitionId").Equals("quest.tavern.stone",StringComparison.OrdinalIgnoreCase)&&!item.Bool("isEquipped")&&item.At("containerSlot")!=null&&item.Int("quantity")>0){
            ui.Values["item.effect"]="Use this stone to permanently add The Tavern to this character's Social menu.";
            EnableAction(ui,"item.use","Use",!tavernUnlocked&&item.Int("reservedQuantity")==0,()=>_=RunGameplayAsync(()=>new(System.Net.Http.HttpMethod.Post,"/api/game/home/tavern/unlock",new{inventoryItemId=item.Str("inventoryItemId"),expectedItemRowVersion=item.Long("rowVersion")})));
        }else if(!recipe&&FinderSession.Ritual(item)&&indoor==null&&finder is {} session){
            ui.Hidden.Add("useTitle");ui.Hidden.Add("effect");
            EnableAction(ui,"item.use","Summon World Boss",item.Int("reservedQuantity")==0&&item.Int("quantity")>0&&!session.AtBoss,()=>session.ConfirmRitual(item));
        }else if(item.At("appearanceStudio")!=null || item.At("weaponCoating")!=null || item.Bool("isWeaponCoating")){
            ui.Values["useTitle"]="Weapon coating";
            ui.Values["item.effect"]=item.Str("description");
            EnableAction(ui,"item.use","Preview coating",item.Int("reservedQuantity")==0&&item.Int("quantity")>0&&!item.Bool("isMoveLocked"),
                ()=>ShowStudio(item.At("appearanceStudio"),MyCharacterId,item.Str("inventoryItemId"),SpineAvatar.Appearance(character)));
        }else if(recipe||consume||bag){ui.Values["item.effect"]=bag?"Drag this expansion into an empty bag slot.":item.Str("description");if(bag)ui.Hidden.Add("use");else EnableAction(ui,"item.use",recipe?"Learn recipe":item.Str("category")=="pet_cage"?"Open cage":"Use",item.Int("reservedQuantity")==0,()=>_=RunGameplayAsync(()=>GameplayActions.Use(item,recipe)));}else foreach(var id in new[]{"useTitle","effect","use"})ui.Hidden.Add(id);
        ui.Values["item.warning"]="Discard permanently removes this entire stack.";EnableAction(ui,"item.discard","Discard",GameplayActions.CanDiscard(item),()=>RenderDiscardPrompt(data,item));ui.Values["item.help"]="Drag to an empty inventory slot to move.";
        foreach(var id in new[]{"versionRow","definitionTitle","definitionRow","iconKeyRow"})ui.Hidden.Add(id);
        ShowSharedPanel(name,ui,"detailFrame");
        if(definition=="quest.relocation_seed"&&worldLifetime!=null&&ui.Elements.GetValueOrDefault("use") is Button plant&&plant.IsEnabled)
            _=ShowRelocationWait(ui,plant,worldLifetime.Token);
    }
    // CharacterSheetModal.toolIconKey -> InventoryIconResolver. The runtime
    // definition IDs are dotted keys, not the editor sample image names.
    internal static string ProfessionTool(JsonNode p){
        string id=p.Str("basicToolItemDefinitionId").Trim().ToLowerInvariant();
        string tool=id switch{
            "tool.profession.sickle.basic" or "basic_sickle"=>"sickle",
            "tool.profession.pickaxe.basic" or "basic_pickaxe"=>"pickaxe",
            "tool.profession.skinning_knife.basic" or "basic_skinning_knife"=>"skinning_knife",
            "tool.profession.blacksmith_hammer.basic" or "basic_smithing_hammer"=>"smithing_hammer",
            "tool.profession.tailoring_kit.basic" or "basic_tailoring_kit"=>"tailoring_kit",
            "tool.profession.leatherworking_knife.basic" or "basic_leatherworking_knife"=>"leatherworking_knife",
            "tool.profession.alchemy_kit.basic" or "basic_alchemy_kit"=>"alchemy_kit",
            _=>p.Str("professionId").ToLowerInvariant() switch{
                "herbalism"=>"sickle","mining"=>"pickaxe","skinning"=>"skinning_knife","blacksmithing"=>"smithing_hammer",
                "tailoring"=>"tailoring_kit","leatherworking"=>"leatherworking_knife","alchemy"=>"alchemy_kit",_=>""
            }
        };
        return tool==""?p.Str("iconKey"):"icon_inventory_basic_"+tool;
    }
    private void RenderCharacter(JsonNode data,int page=0,bool refreshTitle=true)
    {
        const string name="Character";string[] pages=["Avatar & Gear","Primary Stats","Combat Stats","Progression"];var ui=PanelUi(name,pages[page]);ui.Actions["sheet.close"]=()=>ClosePanel(name);ui.Actions["sheet.prev"]=()=>RenderCharacter(data,(page+3)%4);ui.Actions["sheet.next"]=()=>RenderCharacter(data,(page+1)%4);ui.Values["sheet.page"]=$"{pages[page]}  ({page+1}/4)";ui.Values["sheetTitle"]=data.At("character").Str("name",character.Str("name"));ui.Values["sheetClass"]=ClassLabel(data);ui.Values["sheetBadge"]=ClassLabel(data);ui.Values["sheet.hint"]=ui.Values["sheet.name"]="";
        titlePage=page;
        ui.Values["sheet.honor"]=(sheetTitle==""?"Choose title":sheetTitle)+"  ▾";
        ui.Actions["sheet.honor"]=()=>BrowseGoal(titles:true);
        if(page==0&&refreshTitle)_=LoadSheetTitle();
        var cl=data.At("currentClass");var xp=cl.Num("experienceIntoCurrentLevel");var needed=cl.Num("experienceNeededWithinCurrentLevel");ui.Meters["sheet.xp"]=needed>0?xp/needed:0;ui.Values["sheetProgress"]=needed>0?$"{xp:N0} / {needed:N0} XP":cl.Str("experience","0")+" XP";
        string[] slots=["head","face","chest","hands","legs","feet","mainhand","neck","back","waist","offhand","ring1","ring2","pet"];
        string Normal(string s)=>s.Replace("_","").Replace(" ","").Replace("-","").ToLowerInvariant();
        for(int i=0;i<slots.Length;i++){var e=data.Rows("equipment").FirstOrDefault(e=>Normal(e.Str("slotKey",e.Str("displayName")))==slots[i]);var item=e.At("item");ui.Values[$"sheet.slotName.{i}"]=item.Str("name",item.Str("displayName","Empty"));ui.Images[$"sheet.slotIcon.{i}"]=item==null?null:ItemArt(name,item);if(item!=null)ui.Hidden.Add("eqIcon"+i);string slot=slots[i];ui.Actions[$"sheet.slot.{i}"]=()=>ShowEquippedItem(data,e,slot);}
        void Studio()=>ShowStudio(data.At("appearanceStudio"),data.Str("characterId",MyCharacterId),null,preview?SpineAvatar.PreviewAppearance:SpineAvatar.SheetAppearance(data,character));
        ui.Values["sheetBadge"]="Appearance studio";
        ui.Actions["sheetBadge"]=Studio;
        ui.Actions["sheetAvatar"]=Studio;
        ui.Factories["sheetAvatar"]=(w,h)=>new AnimatedAvatar(preview?SpineAvatar.PreviewAppearance:SpineAvatar.SheetAppearance(data,character),"equipment");
        foreach(var prefix in new[]{"primaryPage","combatPage"}){var rows=data.Rows("stats").Where(s=>s.Str("group").Equals(prefix=="primaryPage"?"primary":"combat",StringComparison.OrdinalIgnoreCase)).ToList();var count=prefix=="primaryPage"?6:13;for(int i=0;i<count;i++){var id=prefix+"Row"+i;if(i>=rows.Count){ui.Hidden.Add(id);continue;}var s=rows[i];ui.Values[id+"Name"]=s.Str("name",s.Str("key"));ui.Values[id+"Bonus"]=s.At("classBaseValue")!=null?$"Base {s.Str("classBaseValue")} • Gear {s.Str("equipmentBonus")}":"";ui.Values[id+"Total"]=s.Str("totalValue");}}
        ui.Values["development0Value"]=data.At("development").Str("developmentLevel",cl.Str("level"));ui.Values["development1Value"]=data.At("development").Str("effectiveDevelopmentLevel",cl.Str("level"));ui.Values["development2Value"]=cl.Str("className");ui.Values["classes0Value"]=cl.Str("className");ui.Values["classes1Value"]=cl.Str("level");ui.Values["classes2Value"]=cl.Str("experience");ui.Values["classes3Value"]=cl.Str("unspentProgressionPoints","0");ui.Actions["sheet.classes"]=()=>RenderClassList(data);
                var professions=data.Rows("professions").OrderBy(p=>p.Str("category")!="gathering").ThenBy(p=>p.Str("professionName")).ToArray();
        if(professions.Length==0)ui.Hidden.Add("professions");else {
            const string doc="Character.editor.json";var section=catalog.Node(doc,"professions")!;var template=catalog.Node(doc,"profession0")!;double step=template.Num("h")+7;ui.Heights["professions"]=template.Num("y")+step*professions.Length+10;
            var rows=section.Rows("children").Where(n=>!n.Str("id").StartsWith("profession")||!int.TryParse(n.Str("id").Replace("profession",""),out _)).ToList();
            for(int i=0;i<professions.Length;i++){var p=professions[i];var suffix=".runtime."+i;var row=RepeatNode(doc,"profession0",suffix,ui);row["y"]=template.Num("y")+i*step;rows.Add(row);bool unlocked=p.Bool("isUnlocked");var icon=row.Rows("children").Single(n=>n.Str("id")=="profession0Icon"+suffix);
                icon["opacity"]=icon.Num("opacity",1)*(unlocked?1:.52);
                ui.Images[icon.Str("id")]=catalog.Graphic(doc,ProfessionTool(p));
                ui.Values["profession0Name"+suffix]=$"{p.Str("professionName")} • {p.Str("category")}";ui.Values["profession0Level"+suffix]=unlocked?$"Level {p.Int("level")}/{data.Int("professionMaximumLevel",50)} • Tier {p.Int("tier")}":"Locked";ui.Values["profession0Description"+suffix]=p.Str("description");var xpNeeded=p.Num("experienceNeededWithinCurrentLevel");ui.Meters["sheet.profession.0"+suffix]=unlocked?(xpNeeded>0?p.Num("experienceIntoCurrentLevel")/xpNeeded:1):0;ui.Values["profession0Status"+suffix]=unlocked?$"{p.Num("experienceIntoCurrentLevel"):N0} / {xpNeeded:N0} XP • {(p.Bool("hasBasicTool")?"Tool available":"")}":"Unlock through your profession trainer";}
            ui.Collections["professions"]=()=>rows;
        }
        ShowSharedPanel(name,ui);
        if(page==0)for(int i=0;i<slots.Length;i++)if(ui.Elements.TryGetValue("equipment"+i,out var tile)){
            var slot=slots[i];var e=data.Rows("equipment").FirstOrDefault(e=>Normal(e.Str("slotKey",e.Str("displayName")))==slot);string targetSlot=e.Str("slotKey",slot);DropTarget<ItemDrag>(tile,"IRLMMO.Inventory",d=>!gameplayBusy&&CompatibleSlot(d.Item,targetSlot)&&panelData.TryGetValue("Inventory",out var current)&&ReferenceEquals(d.Data,current),d=>{BringFront(panels["Inventory"]);_=CompareEquipmentAsync(d.Data,d.Item,targetSlot);});
        }
    }
    private void RenderSkills(string name,JsonNode data,int page,int treeIndex=0,int filter=0)
    {
        var scenes=new[]{"Talents","Abilities","Loadout"};var ui=PanelUi(name,scenes[page]);var snap=data.At("snapshot")??data;ui.Values["skill.class"]=snap.At("className")!=null?$"{snap.Str("className")} • Level {snap.Int("classLevel",sheet.At("currentClass").Int("level",1))}":ClassLabel(sheet);ui.Selected.Add("skill.tab."+page);ui.Selected.Add("skill.filter."+filter);ui.Selected.Add("skill.tree."+treeIndex);ui.Actions["skill.exit"]=()=>ClosePanel(name);
        for(int i=0;i<3;i++){int tab=i;ui.Actions[$"skill.tab.{i}"]=()=>{if(tab==page)return;var dest=tab==0?"Talents":"Abilities";if(name!=dest){ClosePanel(name);if(!panels.ContainsKey(dest))OpenPanel(dest,tab);else BringFront(panels[dest]);if(panelData.TryGetValue(dest,out var loaded))RenderSkills(dest,loaded,tab);}else RenderSkills(name,data,tab);};}
        if(page==0){var trees=snap.Rows("trees").Concat(snap.Rows("talentTrees")).ToArray();var tree=trees.ElementAtOrDefault(treeIndex);ui.Values["skill.points"]=$"{snap.Int("availablePoints")} points available";ui.Values["skill.summary"]=tree.Str("description");if(snap.Int("spentPoints",snap.Rows("trees").SelectMany(t=>t.Rows("nodes")).Sum(n=>n.Int("rank")))>0)ui.Actions["skill.reset"]=()=>TalentReset(name,data,treeIndex);else ui.Controls["resetTalents"]=new Button{Content="Reset",IsEnabled=false};for(int i=0;i<2;i++){var t=trees.ElementAtOrDefault(i);int index=i;if(t==null){ui.Hidden.Add("branch"+i);continue;}var bn=catalog.Node(PanelDocument(name),"branch"+i)!;foreach(var child in bn.Rows("children")){if(child.Str("kind")=="Image")ui.Images[child.Str("id")]=catalog.AbilityGraphic(t.Str("iconKey"));else ui.Values[child.Str("id")]=child.Str("binding").EndsWith(".spent")?t.Rows("nodes").Sum(n=>n.Int("rank"))+" points":t.Str("displayName");}ui.Actions[$"skill.tree.{i}"]=()=>RenderSkills(name,data,0,index);}
            var nodes=tree.Rows("nodes").OrderBy(n=>n.Int("rowIndex")).ThenBy(n=>n.Int("columnIndex")).ToArray();for(int i=0;i<12;i++){var node=nodes.FirstOrDefault(n=>n.Int("rowIndex")*2+n.Int("columnIndex")==i);if(node==null){ui.Hidden.Add("node"+i);continue;}ui.Images[$"skill.node.{i}.icon"]=catalog.AbilityGraphic(node.Str("iconKey"),node.Str("grantedAbilityId"));ui.Values[$"skill.node.{i}.rank"]=$"{node.Int("rank")}/{node.Int("maxRank")}";ui.Values[$"skill.node.{i}.state"]=node.Bool("canAllocate")?"Available":node.Str("lockReason");ui.Values[$"skill.node.{i}.name"]=node.Str("displayName");}}
        else BindSkillLoadout(ui,data,snap,page);
        if(page==0)
        {
            var tree=snap.Rows("trees").Concat(snap.Rows("talentTrees")).ElementAtOrDefault(treeIndex);var nodes=tree.Rows("nodes").ToArray();
            ui.Factories["network"]=(w,h)=>{
                var surface=new Canvas{Width=w,Height=h};var positionsById=new Dictionary<string,Rect>();foreach(var node in nodes){int ix=node.Int("rowIndex")*2+node.Int("columnIndex");if(ix<0||ix>=12)continue;var n=catalog.Node(PanelDocument(name),"node"+ix)!;if(ui.Box(n,w,h) is {} b)positionsById[node.Str("id")]=b;}
                foreach(var node in nodes){if(!positionsById.TryGetValue(node.Str("id"),out var end))continue;foreach(var req in node.Rows("prerequisites")){var from=nodes.FirstOrDefault(n=>n.Str("id")==req.Str("nodeId"));if(from==null||!positionsById.TryGetValue(from.Str("id"),out var start))continue;var sx=start.X+start.Width/2;var tx=end.X+end.Width/2;var sy=start.Bottom+8;var ty=end.Top-8;surface.Children.Add(new System.Windows.Shapes.Polyline{Points=new PointCollection{new(sx,start.Bottom),new(sx,sy),new(w/2,sy),new(w/2,ty),new(tx,ty),new(tx,end.Top)},Stroke=new SolidColorBrush((Color)ColorConverter.ConvertFromString(from.Int("rank")>=req.Int("requiredRank")?"#EDB951":"#796347")),StrokeThickness=2,IsHitTestVisible=false});}}
                foreach(var node in nodes){int ix=node.Int("rowIndex")*2+node.Int("columnIndex");if(ix<0||ix>=12||!positionsById.TryGetValue(node.Str("id"),out var b))continue;ui.Actions["node"+ix]=()=>TalentDetails(name,data,node,treeIndex);var tile=ui.Render("node"+ix,b.Width,b.Height);tile.ToolTip=node.Str("description",node.Str("passiveSummary"));SharedUi.Put(surface,tile,b);}return surface;};
        }
        if(page==1)BindAbilityViewport(ui,name,data,snap,treeIndex,filter);
        ShowSharedPanel(name,ui);if(page!=0)WireAbilitySlots(ui,name,data,page,filter);
        if(page!=0||snap.Int("availablePoints")>0)ModalLesson(name,"skills",page==0?"first_talent_menu":"first_abilities");
    }
    private void RenderSettings(bool sounds=false,bool privacy=false)
    {
        const string name="Settings";
        settingsDiscord=null;
        string id=sounds?"ui314":privacy?"ui306":"ui310";
        var node=catalog.Node(PanelDocument(name),id)!;var ui=PanelUi(name,node.Str("when"));
        var form=new WindowForm(catalog,id);
        ui.Actions["ui.close"]=()=>ClosePanel(name);ui.Values["ui.heading"]="Settings";
        ui.Factories["ui.list"]=(w,h)=>{
            // The linked Discord action can make General scroll. Keep the rightmost tab accessible.
            if(!sounds&&!privacy)w=Math.Max(1,w-10);
            var list=new StackPanel();var tabs=form.Part("tabs");
            foreach(var t in tabs.Rows("children")){
                var key=t.Str("binding");
                var tab=Button(t.Str("text"),()=>{audio.Play("SELECT");RenderSettings(key=="ui.settingsSounds",key=="ui.settingsPrivacy");});
                tab.IsEnabled=key is "ui.settingsGeneral" or "ui.settingsSounds" or "ui.settingsPrivacy";
                tab.ToolTip=tab.IsEnabled?t.Str("text"):"Available on Android";
                ui.Controls[key]=tab;
            }
            if(ui.Box(tabs,w,h) is {} r)list.Children.Add(ui.Build(tabs,r.Width,r.Height));
            if(privacy){AddPrivacyControls(list,ui,w);return new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};}
            if(sounds){AddSoundControls(list,form);return new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};}var title=catalog.Node(PanelDocument(name),"ui189Body")!;list.Children.Add(ui.Build(title,w,31));var text=form.Text("tutorialDescription","WASD / arrows to move\nRight drag to pan   •   Wheel to zoom\nHome to recenter   •   F11 for fullscreen\nC Character   •   I Inventory\nJ Quests   •   T Talents   •   K Abilities");
            AddNameplateSettings(list,form);
            AddDiscordSettings(list,form);
            list.Children.Add(text);
            ui.Actions["ui.tutorialReset"]=ResetLessons;
            ui.Values["ui.tutorialDescription"]="Replay adventure lessons for this adventurer on this computer.";
            foreach(string role in new[]{"tutorialTitle","tutorialDescription","tutorialReset"}){
                var row=form.Part(role);
                var element=ui.Build(row,w,row.Num("h"));
                element.Margin=new Thickness(0,row.Num("y"),0,0);
                if(role=="tutorialReset")element.IsEnabled=history!=null;
                list.Children.Add(element);
            }
            void Add(string caption,Action action)=>list.Children.Add(form.Action("secondary",caption,action));
            Add("Reset window positions",()=>{positions.Clear();foreach(var p in panels.Values){Canvas.SetLeft(p,(root.ActualWidth-p.Width)/2);Canvas.SetTop(p,(root.ActualHeight-p.Height)/2);ClampPanel(p);}layoutPreferences?.Save(positions);});Add(preview?"Return to login":"Change adventurer",async()=>{await ExitWorldAsync();if(preview)ShowLogin();else try{await ShowGameHomeAsync(choose:true);}catch{ShowLogin();}});if(!preview)Add("Sign out",async()=>await ExplicitSignOutAsync());
            return new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        };
        ShowSharedPanel(name,ui,id);
        if(!sounds&&!privacy&&!preview)_=DiscordRequest("");
    }
}
