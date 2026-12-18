using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string TradeDoc="Windows.editor.json";
    Action? promptDismissed;
    void CloseTradePrompt(){
        if(tradePrompt!=null)root.Children.Remove(tradePrompt);
        tradePrompt=null;var cleanup=promptDismissed;promptDismissed=null;cleanup?.Invoke();
    }
    void ConfirmAction(string title,string message,string positive,Action accept){
        const string doc="Shared-Confirmation.component.json";
        CloseTradePrompt();
        var ui=new SharedUi(catalog,doc,"Phone");
        var node=catalog.Node(doc,"template")!;
        ui.Values["title"]=title;ui.Values["message"]=message;ui.Values["accept"]=positive;
        ui.Actions["cancel"]=CloseTradePrompt;
        ui.Actions["accept"]=()=>{CloseTradePrompt();accept();};
        ShowPrompt(ui,node);
    }
    void TradeQuestion(string template,Action accept,string? title=null,string? message=null,TextBox? input=null,string doc="SocialPrompts.editor.json",string? positive=null,string? negative=null,Action? cancel=null){
        CloseTradePrompt();
        
        var node=catalog.Node(doc,template)!;
        var ui=new SharedUi(catalog,doc,"Phone",node.Str("when"));
        if(negative!=null)ui.Values["ui.negative"]=negative;
        if(positive!=null)ui.Values["ui.positive"]=positive;
        if(title!=null)ui.Values["ui.title"]=title;
        if(message!=null)ui.Values["ui.message"]=message;
        if(input!=null){ui.Controls["ui.custom"]=input;ui.Values["ui.positive"]=positive??"Apply";ui.Values["ui.negative"]=negative??"Cancel";}
        ui.Actions["ui.negative"]=()=>{CloseTradePrompt();cancel?.Invoke();};
        ui.Actions["ui.positive"]=()=>{CloseTradePrompt();accept();};
        ShowPrompt(ui,node);
        if(input!=null){input.Focus();input.SelectAll();}
    }
    void ShowPrompt(SharedUi ui,JsonNode node,bool sheet=false){
        var container=PromptSurface(ui,node,sheet);
        tradePrompt=container;root.Children.Add(container);Panel.SetZIndex(container,1570);
    }
    Grid PromptSurface(SharedUi ui,JsonNode node,bool sheet=false){
        var box=ui.Box(node,PhoneW,PhoneH)!.Value;
        if(sheet)box.Height=Math.Min(PhoneH,ui.SheetHeight(node,box.Width,box.Height));
        var container=new Grid{Background=UiCatalog.Brush(null,"",sheet?"#99000000":"#90000000")};
        var content=ui.Build(node,box.Width,box.Height);
        container.Children.Add(new Viewbox{Child=content,StretchDirection=StretchDirection.DownOnly});
        if(sheet)container.MouseLeftButtonDown+=(_,e)=>{
            if(!new Rect(content.RenderSize).Contains(e.GetPosition(content))){e.Handled=true;CloseTradePrompt();}
        };
        return container;
    }
    void OpenTrade(){
        if(!panels.ContainsKey("Trade"))OpenPanel("Trade");else BringFront(panels["Trade"]);
        RenderTrade();nextTrade=0;
    }
    void CloseTrade(){
        if(trade.Completed)tradeReceipts.Add(trade.Id);
        CloseTradePrompt();ClosePanel("Trade");
    }
    void RenderTrade(){
        if(!panels.ContainsKey("Trade"))return;
        var ui=PanelUi("Trade",catalog.Node(TradeDoc,"ui246").Str("when"));
        ui.Values["ui.heading"]=trade.Completed?"Trade receipt":"Trade";
        ui.Actions["ui.close"]=CloseTrade;
        ui.Factories["ui.list"]=(w,h)=>BuildTradeBody(w,h);
        ShowSharedPanel("Trade",ui);
    }
    FrameworkElement BuildTradeBody(double w,double h){
        var stack=new StackPanel{Width=w-20,HorizontalAlignment=HorizontalAlignment.Center};
        var scroll=new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var current=trade.Session;string id=trade.Id;long revision=trade.Revision;
        bool editable=!tradeWriting&&!tradeUncertain&&!CombatOwnsInput;
        bool Valid()=>editable&&!tradeWriting&&!tradeUncertain&&trade.Id==id&&trade.Revision==revision&&trade.Open;
        JsonNode Node(string key)=>catalog.Node(TradeDoc,key)!;
        Button ActionButton(string caption,Action action,bool primary=false,bool allowed=true){
            var b=Button(caption,action);var skin=Node(primary?"ui39Body":"ui40Body");SharedUi.StyleButton(b,skin);UiAudit.Mark(b,TradeDoc,skin,"role");
            b.Margin=new Thickness(2,3,2,3);b.Height=skin.Num("h",43);b.IsEnabled=allowed&&!tradeWriting;return b;
        }
        TextBlock Info(string text,bool heading=false){
            var skin=Node(heading?"ui23Body":"ui38Body");var label=SharedUi.Text(skin,text);UiAudit.Mark(label,TradeDoc,skin,"role");
            label.TextWrapping=TextWrapping.Wrap;label.Margin=new Thickness(4,4,4,4);
            label.MinHeight=19;return label;
        }
        if(tradeStatus!="")stack.Children.Add(Info(tradeStatus));
        if(trade.Completed&&!tradeReceipts.Contains(id)){
            stack.Children.Add(Info("Trade completed with "+SafeName(current.Str("counterpartDisplayName")),true));
            var receipt=current.At("receipt");
            foreach(bool received in new[]{true,false}){
                stack.Children.Add(Info(received?"Received":"Sent",true));
                bool Match(JsonNode line)=>line.Str(received?"destinationCharacterId":"sourceCharacterId")==MyCharacterId;
                foreach(var item in receipt.Rows("items").Where(Match))stack.Children.Add(Info($"{item.Int("quantity")} × {item.Str("itemName")}"));
                foreach(var amount in receipt.Rows("gold").Where(Match))stack.Children.Add(Info(amount.Str("amount")+" Gold"));
            }
            stack.Children.Add(Info(SocialTime(receipt,"completedAt")));
            stack.Children.Add(ActionButton("Done",CloseTrade,true));return scroll;
        }
        if(!trade.Open){
            stack.Children.Add(Info("Select a nearby player and choose Trade to invite them."));
            foreach(var inv in tradeState.Rows("incomingInvitations").Concat(tradeState.Rows("outgoingInvitations")).Where(x=>x.Str("status","pending")=="pending")){
                stack.Children.Add(Info(SafeName(inv.Str("counterpartDisplayName"))+"   "+SocialTime(inv,"expiresAt"),true));
                if(inv.Str("direction")=="incoming"){
                    stack.Children.Add(ActionButton("Accept invitation",()=>AnswerTrade(inv,"accept"),true));
                    stack.Children.Add(ActionButton("Decline",()=>AnswerTrade(inv,"decline")));
                }else stack.Children.Add(ActionButton("Cancel invitation",()=>AnswerTrade(inv,"cancel")));
            }
            stack.Children.Add(ActionButton("Refresh",()=>{nextTrade=0;tradeBag=null;}));return scroll;
        }
        var inventory=tradeBag.Rows("entries").Where(x=>TradeDraft.Eligible(x)>0).OrderBy(x=>x.Int("containerSlot",int.MaxValue)).ThenBy(x=>x.Str("name")).ToArray();
        var status=Info("");stack.Children.Add(status);
        var update=ActionButton("Update Offer",()=>TradeCommand(id,revision,"offer"),true);
        var confirm=ActionButton(current.Bool("youConfirmed")?"Confirmed":"Confirm Trade",()=>TradeCommand(id,revision,"confirm"),true);
        void UpdateActions(){
            update.IsEnabled=editable&&trade.Dirty;confirm.IsEnabled=editable&&trade.CanConfirm;
            update.Content=trade.Dirty?"Update Offer":"Offer Current";
            status.Text=trade.Dirty?"Draft changed. Update your offer before confirming.":$"Revision {revision}   •   Both players must confirm the same offer.";
        }
        void SetItem(JsonNode item,bool edit=false){
            if(!Valid())return;
            var key=item.Str("inventoryItemId");var max=TradeDraft.Eligible(item);
            if(!edit&&trade.Lines.ContainsKey(key))return;
            if(!edit&&trade.Lines.Count>=TradeDraft.Slots){ShowInteractionNotice("Your offer has six item slots.");return;}
            void Set(int quantity){if(!Valid())return;trade.Set(item,quantity);RenderTrade();}
            if(max<=0)return;
            if(max==1){Set(1);return;}
            var input=new TextBox{Text=(trade.Lines.GetValueOrDefault(key)?.quantity??1).ToString(),VerticalContentAlignment=VerticalAlignment.Center,Foreground=Brushes.White,Background=UiCatalog.Brush(null,"","#19242F")};
            TradeQuestion("ui1149",()=>{if(int.TryParse(input.Text,out var quantity)&&quantity>=1&&quantity<=max)Set(quantity);else ShowInteractionNotice($"Choose 1–{max}.");},item.Str("name"),$"Choose 1–{max}.",input);
        }
        void Remove(JsonNode item){if(Valid()&&trade.Lines.Remove(item.Str("inventoryItemId"))){trade.Dirty=true;RenderTrade();}}
        FrameworkElement Tile(JsonNode? item,int quantity,string kind){
            var node=Node(kind=="bag"?"ui32":"ui24");
            var box=new Border{Margin=new Thickness(2),Height=kind=="bag"?68:59,Background=UiCatalog.Brush(node,"fill","#271F17"),BorderBrush=UiCatalog.Brush(node,"stroke","#846338"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(node.Num("radius",7))};
            UiAudit.Mark(box,TradeDoc,node,"role");if(item==null)return box;
            var grid=new Grid();
            var name=item.Str("itemName",item.Str("name"));
            var image=new Image{Source=ItemArt("Inventory",item),Height=35,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,2,0,0)};
            grid.Children.Add(image);
            grid.Children.Add(new TextBlock{Text=name,FontSize=10,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=cream,Margin=new Thickness(2),VerticalAlignment=VerticalAlignment.Bottom});
            grid.Children.Add(new TextBlock{Text=quantity.ToString(),Background=Brushes.Black,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Padding=new Thickness(2),FontSize=11});
            box.Child=grid;System.Windows.Automation.AutomationProperties.SetName(box,$"{quantity} × {name}");
            if(kind=="remote"||!editable)return box;
            box.Cursor=Cursors.Hand;
            box.MouseLeftButtonUp+=(_,e)=>{if(kind=="bag")SetItem(item);else Remove(item);e.Handled=true;};
            if(kind=="offer")box.MouseRightButtonUp+=(_,e)=>{SetItem(item,true);e.Handled=true;};
            DragSource(box,"trade."+kind,new ItemDrag(tradeBag??new JsonObject(),item));
            return box;
        }
        var offers=new UniformGrid{Columns=2,Rows=1};stack.Children.Add(offers);
        foreach(bool local in new[]{false,true}){
            var offer=current.At(local?"yourOffer":"counterpartOffer");
            var card=new StackPanel{Margin=new Thickness(2)};
            var title=Info(local?"Your offer":SafeName(current.Str("counterpartDisplayName"))+"'s offer",true);
            title.TextTrimming=TextTrimming.CharacterEllipsis;title.TextWrapping=TextWrapping.NoWrap;card.Children.Add(title);
            card.Children.Add(Info(current.Bool(local?"youConfirmed":"counterpartConfirmed")?"Confirmed":"Awaiting confirmation"));
            var slots=new UniformGrid{Columns=2};
            if(local){
                foreach(var pair in trade.Lines.Values){
                    var item=inventory.FirstOrDefault(e=>e.Str("inventoryItemId")==pair.inventoryItemId)??offer.Rows("items").FirstOrDefault(e=>e.Str("inventoryItemId")==pair.inventoryItemId);
                    slots.Children.Add(Tile(item,pair.quantity,"offer"));
                }
                DropTarget<ItemDrag>(slots,"trade.bag",drag=>Valid()&&ReferenceEquals(drag.Data,tradeBag),drag=>SetItem(drag.Item));
            }else foreach(var item in offer.Rows("items"))slots.Children.Add(Tile(item,item.Int("quantity"),"remote"));
            while(slots.Children.Count<TradeDraft.Slots)slots.Children.Add(Tile(null,0,"offer"));
            card.Children.Add(slots);
            if(local){
                var row=new DockPanel{Height=36};
                row.Children.Add(Info("Gold"));
                var input=new TextBox{Text=trade.Gold,IsEnabled=editable,MaxLength=19,Foreground=Brushes.White,CaretBrush=Brushes.White,Background=UiCatalog.Brush(Node("ui30Body"),"fill","#151F2B"),Padding=new Thickness(6),VerticalContentAlignment=VerticalAlignment.Center};
                input.TextChanged+=(_,_)=>{if(Valid()){trade.Gold=input.Text;trade.Dirty=true;UpdateActions();}};
                row.Children.Add(input);card.Children.Add(row);
            }else card.Children.Add(Info(offer.Str("gold","0")+" Gold"));
            offers.Children.Add(card);
        }
        stack.Children.Add(Info("Your inventory",true));
        var bag=new UniformGrid{Columns=4};
        foreach(var row in inventory.Where(x=>!trade.Lines.ContainsKey(x.Str("inventoryItemId"))))bag.Children.Add(Tile(row,TradeDraft.Eligible(row),"bag"));
        while(bag.Children.Count<8)bag.Children.Add(Tile(null,0,"bag"));
        DropTarget<ItemDrag>(bag,"trade.offer",_=>Valid(),drag=>Remove(drag.Item));
        stack.Children.Add(new ScrollViewer{Content=bag,Height=146,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        if(tradeBag==null)stack.Children.Add(ActionButton("Refresh inventory",()=>_=ReadTradeBag()));
        stack.Children.Add(Info("Click or drag to add or remove items. Right-click an offered stack to change its quantity."));
        var actions=new UniformGrid{Columns=2};actions.Children.Add(update);actions.Children.Add(confirm);stack.Children.Add(actions);
        stack.Children.Add(ActionButton("Cancel Trade",()=>TradeQuestion("ui1095",()=>TradeCommand(id,revision,"cancel")),allowed:editable));
        UpdateActions();return scroll;
    }
}
