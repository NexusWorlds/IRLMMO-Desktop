using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private static bool CanMoveItem(JsonNode item)=>!item.Bool("isEquipped")&&item.Str("equippedSlotKey")==""&&item.Int("containerSlot",-1)>=0&&!item.Bool("isMoveLocked");
    private static bool PersonalBag(JsonNode item)=>item.Str("itemType").Equals("inventory_expansion",StringComparison.OrdinalIgnoreCase)&&CanMoveItem(item)&&item.Int("reservedQuantity")==0&&item.Int("quantity")==1;
    private static string NormalSlot(string value)=>value.Replace("_","").Replace("-","").Replace(" ","").ToLowerInvariant();
    private static bool CompatibleSlot(JsonNode item,string slot){string type=NormalSlot(item.Str("equipmentSlotType"));string target=NormalSlot(slot);return (item.At("canEquipForCurrentClass")==null||item.Bool("canEquipForCurrentClass"))&&(type==target||(type is "ring" or "ring1" or "ring2")&&(target is "ring1" or "ring2"));}
    private void WireBagCell(FrameworkElement tile,JsonNode data,JsonNode? item,int index)
    {
        if(item!=null&&CanMoveItem(item))DragSource(tile,"IRLMMO.Inventory",new ItemDrag(data,item));
        if(item==null)DropTarget<ItemDrag>(tile,"IRLMMO.Inventory",d=>!gameplayBusy&&ReferenceEquals(d.Data,data)&&CanMoveItem(d.Item)&&d.Item.Int("containerSlot")!=index,d=>_=RunGameplayAsync(()=>GameplayActions.Move(data,d.Item,index)));
    }
    private void WireExpansionCell(FrameworkElement tile,JsonNode data,JsonNode? bag,int slot)
    {
        if(!bag.Bool("isOccupied"))DropTarget<ItemDrag>(tile,"IRLMMO.Inventory",d=>!gameplayBusy&&ReferenceEquals(d.Data,data)&&PersonalBag(d.Item),d=>_=RunGameplayAsync(()=>GameplayActions.InstallBag(data,d.Item,slot)));
        else tile.MouseLeftButtonUp+=(_,_)=>{if(!gameplayBusy)ConfirmAction("Remove bag",$"Remove {bag.Str("displayName")} from the Bag? Items must fit within the remaining capacity.","Remove",()=>{
            if(!gameplayBusy&&panelData.GetValueOrDefault("Inventory")==data)_=RunGameplayAsync(()=>GameplayActions.RemoveBag(data,bag!));
        });};
    }
    private void OpenInventoryItem(JsonNode data,JsonNode item)
    {
        if(gameplayBusy)return;
        if(item.Str("equipmentSlotType").Length>0&&!item.Bool("isEquipped")&&!GameplayActions.Recipe(item)&&!GameplayActions.Consumable(item)){_=CompareEquipmentAsync(data,item,null);return;}
        RenderItemDetail(data,item);
    }
    private void RenderDiscardPrompt(JsonNode data,JsonNode item,int step=0)
    {
        if(!GameplayActions.CanDiscard(item)||gameplayBusy)return;
        bool strong=GameplayActions.StrongDiscard(item);string id=step switch{0=>"discardPrompt",1=>"importantPrompt",_=>"permanentPrompt"};string scene=step switch{0=>"Discard",1=>"Important item warning",_=>"Permanent discard"};var ui=PanelUi("Inventory",scene);string name=item.Str("name",item.Str("displayName"));string amount=$"{item.Int("quantity",1)} × {name}";
        ui.Values["item.name"]=step==0?$"Discard {name}?":$"Permanently discard {name}?";ui.Values["item.amount"]=step==0?$"Permanently discard {amount} from your Bag? The item will not be dropped on the ground and cannot be recovered.":$"This is your final confirmation. Permanently discard {amount}? This cannot be undone.";
        ui.Values["item.reason"]=GameplayActions.StrongDiscardWarning(item);
        if(step==1){var frame=PanelBox("Inventory",id);var body=catalog.Node("Inventory.editor.json","importantPromptBody")!;var scroll=ui.Box(catalog.Node("Inventory.editor.json","importantPromptScroll")!,frame.Width,frame.Height)!.Value;ui.Heights["importantPromptBody"]=RequiredTextHeight(body,ui.Values["item.reason"],scroll.Width-8);}
        ui.Actions["ui.back"]=()=>RenderItemDetail(data,item);ui.Actions["ui.continue"]=()=>RenderDiscardPrompt(data,item,2);ui.Actions["ui.done"]=()=>{if(strong&&step==0)RenderDiscardPrompt(data,item,1);else _=RunGameplayAsync(()=>GameplayActions.Discard(data,item));};ShowSharedPanel("Inventory",ui,id);
    }
    void ComparisonError(JsonNode data){
        var ui=PanelUi("Inventory",catalog.Node("Inventory.editor.json","compareError")!.Str("when"));
        ui.Actions["ui.back"]=()=>RenderInventory(data);
        ShowSharedPanel("Inventory",ui,"compareError");
    }
    private async Task CompareEquipmentAsync(JsonNode data,JsonNode item,string? target)
    {
        if(gameplayBusy||!panels.TryGetValue("Inventory",out var frame)||worldLifetime==null)return;int gen=worldGeneration;var ct=worldLifetime.Token;
        if(target==null&&NormalSlot(item.Str("equipmentSlotType")) is "ring" or "ring1" or "ring2"){
            var ui=PanelUi("Inventory","Choose ring slot");ui.Values["ringChoiceBody"]="Choose a ring slot to compare and equip.";ui.Actions["ui.back"]=()=>RenderInventory(data);for(int i=0;i<2;i++){int pos=i;ui.Values["ringAction"+i]="Compare Ring "+(i+1);ui.Actions["ui.ring."+i]=()=>_=CompareEquipmentAsync(data,item,"ring_"+(pos+1));}ui.Hidden.Add("ringAction2");ui.Hidden.Add("ringAction3");ShowSharedPanel("Inventory",ui,"ringChoice");return;
        }
        gameplayBusy=true;
        try{
            JsonNode comparison;
            if(preview){comparison=new JsonObject{["selectedItem"]=item.DeepClone(),["slotKey"]=target??item.Str("equipmentSlotType"),["slotDisplayName"]=target??item.Str("equipmentSlotType"),["actionCode"]="equip",["actionLabel"]="Equip",["rows"]=new JsonArray()};}
            else{string path="/api/game/equipment/comparison/"+Uri.EscapeDataString(GameplayActions.Id(item,"inventoryItemId"));if(target!=null)path+="?targetSlotKey="+Uri.EscapeDataString(target);comparison=await api!.GetAsync(path,ct);if(comparison.At("selectedItem").Str("inventoryItemId")!=item.Str("inventoryItemId"))throw new InvalidOperationException("The comparison returned a different inventory item.");}
            if(gen==worldGeneration&&panels.TryGetValue("Inventory",out var current)&&ReferenceEquals(current,frame))RenderComparison(data,item,comparison);
        }catch(OperationCanceledException){}catch(Exception){if(gen==worldGeneration&&panels.ContainsKey("Inventory"))ComparisonError(data);}
        finally{gameplayBusy=false;}
    }
    internal static double RequiredTextHeight(JsonNode node,string text,double width)
    {
        var label=SharedUi.Text(node,text);label.Measure(new Size(Math.Max(1,width),double.PositiveInfinity));return Math.Max(node.Num("h",22),Math.Ceiling(label.DesiredSize.Height+4));
    }
    private void RenderComparison(JsonNode data,JsonNode item,JsonNode result)
    {
        const string doc="Inventory.editor.json";var ui=PanelUi("Inventory","Compare equipment");ui.Values["gearCompareSlot"]=result.Str("slotDisplayName")+" • "+result.Str("actionLabel");
        // Bind the shared editor's Requirements text to the correct fields, and
        // expand the existing cards only as needed for multiple class names.
        var cards=catalog.Node(doc,"gearCompareCards")!.DeepClone();double cardsHeight=cards.Num("h");
        var frame=PanelBox("Inventory","gearCompare");var scrollBox=ui.Box(catalog.Node(doc,"gearCompareScroll")!,frame.Width,frame.Height)!.Value;
        for(int i=0;i<2;i++){
            var equipment=result.At(i==0?"equippedItem":"selectedItem");var fallback=i==1?item:null;
            var card=cards.Rows("children").First(n=>n.Str("id")=="gearCompareCard"+i);var name=card.Rows("children").First(n=>n.Str("id")=="gearCompareName"+i);var info=card.Rows("children").First(n=>n.Str("id")=="gearCompareInfo"+i);
            var cardBox=ui.Box(card,scrollBox.Width,cardsHeight)!.Value;double innerWidth=cardBox.Width-12;
            string title=equipment.Str("name",equipment==null?"Empty slot":"Item");string requirements=EquipmentRequirements.Summary(equipment,fallback);
            ui.Values[name.Str("id")]=title;ui.Images["gearComparePic"+i]=equipment==null?null:ItemArt("Inventory",equipment);ui.Values[info.Str("id")]=requirements;
            name["h"]=RequiredTextHeight(name,title,innerWidth);info["y"]=name.Num("y")+name.Num("h")+1;info["h"]=RequiredTextHeight(info,requirements,innerWidth);
            var blocked=EquipmentRequirements.Restricted(equipment,fallback);if(blocked)info["ink"]="#FF9987";
            double cursor=info.Num("y")+info.Num("h");
            void Extra(string suffix,string text,string ink){
                if(string.IsNullOrWhiteSpace(text))return;var node=info.DeepClone();node["id"]="gearCompare"+suffix+i;node["ink"]=ink;node["bold"]=false;node["y"]=cursor+3;node["h"]=RequiredTextHeight(node,text,innerWidth);ui.Values[node.Str("id")]=text;((JsonArray)card["children"]!).Add(node);cursor=node.Num("y")+node.Num("h");
            }
            if(equipment!=null){Extra("Meta",EquipmentRequirements.Metadata(equipment),"#E8C47A");Extra("Description",equipment.At("companion").Str("description",equipment.Str("description")),"#C4B9A4");if(blocked)Extra("Restriction",EquipmentRequirements.Status(equipment,fallback),"#FF9987");}
            cardsHeight=Math.Max(cardsHeight,cursor+10);
        }
        cards["h"]=cardsHeight;
        var rows=catalog.Node(doc,"gearCompareScroll")!.Rows("children").Where(n=>!n.Str("id").StartsWith("gearCompareStat")).Select(n=>n.Str("id")=="gearCompareCards"?cards:n).ToList();
        int j=0;foreach(var r in result.Rows("rows").OrderBy(r=>r.Int("displayOrder"))){string suffix=".runtime."+j++;var row=RepeatNode(doc,"gearCompareStat0",suffix,ui);var change=row.Rows("children").FirstOrDefault(n=>n.Str("id")=="gearCompareStat0c3"+suffix);if(change!=null)change["ink"]=r.Str("semanticDirection") switch{"decrease" or "removed"=>"#F08080","increase" or "added"=>"#89E08B",_=>r.Num("signedDifference")<0?"#F08080":r.Num("signedDifference")>0?"#89E08B":"#C4B9A4"};rows.Add(row);ui.Values["gearCompareStat0c0"+suffix]=r.Str("label");ui.Values["gearCompareStat0c1"+suffix]=r.Str("equippedValue","-");ui.Values["gearCompareStat0c2"+suffix]=r.Str("selectedValue","-");ui.Values["gearCompareStat0c3"+suffix]=r.At("signedDifference")!=null?r.Num("signedDifference").ToString("+0.##;-0.##;0"):r.Str("semanticDirection");}
        ui.Collections["gearCompareScroll"]=()=>rows;ui.Actions["ui.back"]=()=>RenderInventory(data);EnableAction(ui,"ui.discardGear","Discard",GameplayActions.CanDiscard(item),()=>RenderDiscardPrompt(data,item));EnableAction(ui,"ui.done",result.Str("actionLabel","Equip"),result.Str("actionCode") is "equip" or "replace",()=>_=RunGameplayAsync(()=>GameplayActions.Equip(result)));ShowSharedPanel("Inventory",ui,"gearCompare");
    }
    private void ShowEquippedItem(JsonNode data,JsonNode? equipment,string slot)
    {
        var item=equipment.At("item");if(item==null){var empty=PanelUi("Character","Empty slot");empty.Values["sheet.item.slot"]=slot+" Slot";empty.Actions["ui.back"]=()=>RenderCharacter(data);ShowSharedPanel("Character",empty,"emptySlotPrompt");return;}
        var ui=PanelUi("Character","Equipped item");ui.Values["sheet.item.slot"]=equipment.Str("displayName",slot);ui.Images["sheet.item.icon"]=ItemArt("Character",item);ui.Values["sheet.item.name"]=item.Str("name",item.Str("displayName"));ui.Values["sheet.item.type"]=item.Str("rarity")+" • "+item.Str("category");ui.Values["sheet.item.description"]=item.Str("description");ui.Values["sheet.item.key"]=item.Str("iconKey");ui.Values["gearBindingValue"]=item.Str("bindingStatus");ui.Values["gearQuantityValue"]=item.Int("quantity",1).ToString();ui.Values["allowedValue"]=EquipmentRequirements.Classes(item);ui.Values["requiredValue"]=EquipmentRequirements.MinimumLevel(item).ToString();ui.Values["eligibleValue"]=EquipmentRequirements.Status(item);
        const string doc="Character.editor.json";var rows=catalog.Node(doc,"equippedInfoScroll")!.Rows("children").Where(n=>n.Str("id") is not ("gearBonus" or "gearStamina" or "gearNoteBody")).ToList();
        var detailsFrame=PanelBox("Character","equippedInfo");var detailsScroll=ui.Box(catalog.Node(doc,"equippedInfoScroll")!,detailsFrame.Width,detailsFrame.Height)!.Value;
        foreach(var id in new[]{"allowed","eligible"}){
            var row=rows.FirstOrDefault(n=>n.Str("id")==id);if(row==null)continue;var clone=row.DeepClone();var cell=clone.Rows("children").First(n=>n.Str("id")==id+"Value");
            double valueWidth=detailsScroll.Width*cell.Num("wp",45)/100;double height=RequiredTextHeight(cell,ui.Values[id+"Value"],valueWidth-6);clone["h"]=height;
            foreach(var child in clone.Rows("children"))child["h"]=height;if(EquipmentRequirements.Restricted(item))cell["ink"]="#FF9987";rows[rows.IndexOf(row)]=clone;
        }
        var stats=new Dictionary<string,double>();foreach(var key in new[]{"baseStats","instanceStats"})if(item.At(key) is JsonObject fields)foreach(var pair in fields)if(double.TryParse(pair.Value?.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out double val))stats[pair.Key]=stats.GetValueOrDefault(pair.Key)+val;
        int statIndex=0;void Stat(string label,string value){string suffix=".runtime."+statIndex++;rows.Add(RepeatNode(doc,"gearBonus",suffix,ui));ui.Values["gearBonusLabel"+suffix]=label;ui.Values["gearBonusValue"+suffix]=value;}
        if(item.At("weaponDamageMin")!=null&&item.At("weaponDamageMax")!=null)Stat("Weapon damage",$"{item.Num("weaponDamageMin"):0.##}–{item.Num("weaponDamageMax"):0.##}");foreach(var pair in stats)Stat(pair.Key,pair.Value.ToString("+0.##;-0.##;0"));if(statIndex==0)ui.Hidden.Add("statHeading");rows.Add(catalog.Node(doc,"gearNoteBody")!);ui.Collections["equippedInfoScroll"]=()=>rows;
        ui.Actions["ui.back"]=()=>RenderCharacter(data);EnableAction(ui,"ui.done","Unequip",!string.IsNullOrEmpty(equipment.Str("slotKey")),()=>_=RunGameplayAsync(()=>GameplayActions.Unequip(equipment.Str("slotKey"))));ShowSharedPanel("Character",ui,"equippedInfo");
    }
    private void RenderClassList(JsonNode data)
    {
        const string doc="Character.editor.json";var ui=PanelUi("Character","Class progression");var rows=new List<JsonNode>();int i=0;
        foreach(var item in data.Rows("classes")){
            bool current=item.Bool("isCurrentClass")||item.Str("classId")==data.At("currentClass").Str("classId");string suffix=".runtime."+i++;string template=current?"class0":"class1";rows.Add(RepeatNode(doc,template,suffix,ui));string index=current?"0":"1";ui.Values["className"+index+suffix]=$"{item.Str("className")} • Level {item.Int("level")}";ui.Values["classStats"+index+suffix]=$"{item.Str("role")} • {item.Num("experience"):N0} XP";
            if(!current)EnableAction(ui,"sheet.switch.1"+suffix,item.Bool("canSwitch")?"Switch to "+item.Str("className"):item.Str("switchRestrictionMessage","Switch unavailable"),item.Bool("canSwitch"),()=>RenderClassConfirm(data,item));
        }
        rows.Add(catalog.Node(doc,"classNoteBody")!);ui.Collections["classListScroll"]=()=>rows;ui.Actions["ui.back"]=()=>RenderCharacter(data,3);ShowSharedPanel("Character",ui,"classList");
    }
    private void RenderClassConfirm(JsonNode data,JsonNode target)
    {
        var ui=PanelUi("Character","Switch class");ui.Values["sheet.target"]="Switch to "+target.Str("className")+"?";ui.Actions["ui.back"]=()=>RenderClassList(data);EnableAction(ui,"ui.done",indoor?.Editing==true?"Finish editing first":"Switch",target.Bool("canSwitch")&&indoor?.Editing!=true,()=>_=ChangeClass(data,target,false));ShowSharedPanel("Character",ui,"classConfirm");
    }
}
