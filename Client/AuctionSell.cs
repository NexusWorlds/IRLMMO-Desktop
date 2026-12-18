using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class AuctionView
    {
        readonly Dictionary<string,JsonNode> drags=new();
        void SellRows(SharedUi ui,List<JsonNode> rows){
            drags.Clear();
            void Add(params string[] ids){foreach(var id in ids)rows.Add(Node(id));}
            void Art(JsonNode item,string icon,string count){
                ui.Images[icon]=host.ItemArt("Inventory",item);
                if(item.Int("quantity")>1)ui.Values[count]=$"×{item.Int("quantity")}";
                else ui.Hidden.Add(count);
            }
            void Input(string key,string value,Action<string> set){
                var input=Field(value);
                ui.Controls[key]=input;
                ui.Values[key]=Node(key+"Label").Str("text");
                input.TextChanged+=(_,_)=>{
                    set(input.Text);
                    if(market.Quote==null)return;
                    market.Quote=null;
                    Render(true,key,input.CaretIndex);
                };
            }
            Add("sellHeading","sellInfo","dropTitle","dropZone");
            if(market.Selected is {} item){
                ui.Hidden.Add("dropHint");
                Art(item,"pickedIcon","pickedCount");
                ui.Actions["picked"]=()=>ChangeSelection(null);
                if(AuctionMarket.Available(item)>1){
                    Add("quantityRow");Input("quantity",market.Quantity,v=>market.Quantity=v);
                }else Add("single");
                Add("unitPriceGoldRow","duration");
                Input("unitPriceGold",market.Price,v=>market.Price=v);
                foreach(int hours in new[]{12,24,48}){
                    string id="duration"+hours;
                    if(market.Duration==hours)ui.Selected.Add(id);
                    ui.Actions[id]=()=>{market.Duration=hours;market.Quote=null;Render(true);};
                }
                if(market.Quote==null){
                    Add("review");
                    ui.Actions["review"]=()=>_=Request(()=>market.QuoteListing(ct));
                }
                if(market.Quote is {} quote){
                    Add("quoteTitle","quote","create");
                    string expires=DateTimeOffset.TryParse(quote.Str("expiresAt"),out var expiry)?expiry.ToLocalTime().ToString("g"):quote.Str("expiresAt");
                    long deposit=quote.Long("depositGold");
                    ui.Values["quote"]=$"{quote.Int("quantity")} × {quote.Str("itemName",item.Str("displayName"))} at {quote.Long("unitPriceGold"):N0} Gold each\n"+
                        $"Total asking value {quote.Long("totalAskingGold"):N0} Gold\nDeposit now {deposit:N0} Gold\n"+
                        $"Duration {market.Duration} hours · expires {expires}\nGold after deposit {quote.Long("sellerGoldBalance")-deposit:N0}";
                    ui.Actions["create"]=()=>{if(market.Quote==quote)_=Commit(()=>market.Create(quote,ct),"create");};
                }
            }else ui.Hidden.Add("picked");
            Add("bagTitle");
            int capacity=market.Bag.At("grid").Int("capacitySlots");
            var occupied=market.Bag.Rows("entries").Where(x=>!x.Bool("isEquipped")&&x.Int("containerSlot",-1)>=0)
                .GroupBy(x=>x.Int("containerSlot")).ToDictionary(g=>g.Key,g=>g.First());
            for(int start=0;start<capacity;start+=4){
                string suffix=".runtime."+start;
                var row=host.RepeatNode(Doc,"slotRow",suffix,ui);
                rows.Add(row);
                for(int col=0;col<4;col++){
                    string slot="slot"+col+suffix,icon="slotIcon"+col+suffix,count="slotCount"+col+suffix;
                    if(start+col>=capacity){ui.Hidden.Add(slot);continue;}
                    if(!occupied.TryGetValue(start+col,out var entry)){ui.Hidden.Add(icon);ui.Hidden.Add(count);continue;}
                    var cell=row.Rows("children").Single(n=>n.Str("id")==slot);
                    bool chosen=ReferenceEquals(entry,market.Selected);
                    cell["stroke"]=chosen?"#D4AD4A":ItemFrameColor(entry);cell["line"]=chosen?3:2;
                    Art(entry,icon,count);
                    if(!AuctionMarket.Eligible(entry)){cell["opacity"]=.48;continue;}
                    drags[slot]=entry;
                    ui.Actions[slot]=()=>ChangeSelection(entry);
                }
            }
            Add("eligibility");
        }
        void WireBag(SharedUi ui){
            foreach(var (id,item) in drags)if(ui.Elements.TryGetValue(id,out var source)){
                source.ToolTip=item.Str("displayName");
                host.DragSource(source,"auction.item",new ItemDrag(market.Bag!,item));
            }
            if(ui.Elements.TryGetValue("dropZone",out var zone))
                DropTarget<ItemDrag>(zone,"auction.item",v=>ReferenceEquals(market.Bag,v.Data)&&AuctionMarket.Eligible(v.Item),v=>ChangeSelection(v.Item));
            if(scroll!=null&&ui.Elements.TryGetValue("create",out var button)){
                double end=System.Windows.Controls.Canvas.GetTop(button)+button.Height+8;
                scroll.ScrollToVerticalOffset(Math.Max(0,end-scroll.Height));
            }
        }
    }
}
