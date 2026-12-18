using System.Text.Json.Nodes;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class AuctionView
    {
        const string Services="ServicePrompts.editor.json";
        // Give a multiline message or editor form room inside the shared service dialog.
        void Prompt(string id,string message,Action? accept=null,string? title=null,int lines=2,
                    Action<SharedUi,JsonNode>? configure=null){
            if(!Current)return;
            host.CloseTradePrompt();
            var node=host.catalog.Node(Services,id)!.DeepClone();
            var ui=new SharedUi(host.catalog,Services,"Phone",node.Str("when"));
            if(title!=null)ui.Values["ui.title"]=title;
            ui.Values["ui.message"]=message;
            ui.Actions["ui.negative"]=host.CloseTradePrompt;
            if(accept!=null)ui.Actions["ui.positive"]=()=>{host.CloseTradePrompt();if(Current)accept();};
            if(lines>2)Fit(node,"ui.message",lines*22);
            configure?.Invoke(ui,node);
            host.ShowPrompt(ui,node);
        }
        static void Fit(JsonNode node,string binding,int height){
            var field=node.Rows("children").Single(n=>n.Str("binding")==binding);
            int add=height-field.Int("h");
            field["h"]=height;node["h"]=node.Int("h")+add;
            foreach(var n in node.Rows("children").Where(n=>n.Int("y")>field.Int("y")))n["y"]=n.Int("y")+add;
        }
        void Fatal(string reason)=>Prompt("ui820",reason,()=>host.ClosePanel("NPC"),lines:Math.Clamp(1+reason.Length/40,2,18));
        void CancelPrompt(JsonNode row)=>Prompt("ui844",
            $"The {row.Int("remainingQuantity")} unsold items return through Mail. You will forfeit the deposit for the unsold quantity.",
            ()=>_=Commit(()=>market.Cancel(row,ct),"cancel"),"Cancel "+row.Str("itemName")+"?",4);
        void ChooseQuantity(JsonNode row){
            int maximum=Math.Min(9999,row.Int("remainingQuantity"));
            void Review(int count){
                JsonNode? quote=null;
                _=Request(async()=>{quote=await market.QuoteBuy(row,count,ct);},keepScroll:true,done:()=>BuyPrompt(quote!));
            }
            if(maximum==1){Review(1);return;}
            var input=Field("1",4);
            Prompt("ui857",$"Choose 1 to {maximum}. Price is {row.Long("unitPriceGold"):N0} Gold per unit.",title:"Buy "+row.Str("itemName"),
                configure:(ui,node)=>{
                    ui.Controls["ui.custom"]=input;ui.Values["ui.custom"]=$"Quantity (1–{maximum})";
                    ui.Actions["ui.positive"]=()=>{
                        if(!int.TryParse(input.Text,out var n)||n<1||n>maximum){input.Focus();input.SelectAll();return;}
                        host.CloseTradePrompt();Review(n);
                    };
                });
            input.Focus();input.SelectAll();
        }
        void BuyPrompt(JsonNode quote){
            var row=quote.At("listing");
            long price=quote.Long("grossGold"),balance=quote.Long("buyerGoldBalance");
            Prompt("ui839",$"{row.Str("itemName")} × {quote.Int("quantity")}\nUnit price {row.Long("unitPriceGold"):N0} Gold\n"+
                $"Total {price:N0} Gold\nCurrent Gold {balance:N0}\nGold after purchase {balance-price:N0}\nPurchased items will arrive in your Home mailbox.",
                ()=>_=Commit(()=>market.Buy(quote,ct),"buy"),lines:8);
        }
        void ShowFilters(Dictionary<string,string> choices){
            Prompt("ui816","Select filters for active listings. Leave a field empty to include all values.",()=>{
                market.Applied.Clear();
                foreach(var (key,value) in choices)if(value!="")market.Applied[key]=value;
                Search();
            },configure:(ui,node)=>{
                var form=new SharedUi(host.catalog,Doc,"Phone","Auction filters");
                foreach(string key in AuctionMarket.Filters){
                    string value=choices.GetValueOrDefault(key,"");
                    if(key.EndsWith("Gold")||key.EndsWith("Level")){
                        var input=Field(value);
                        input.TextChanged+=(_,_)=>choices[key]=long.TryParse(input.Text,out long n)?
                            (key.EndsWith("Level")?Math.Clamp(n,1,50):Math.Max(0,n)).ToString():"";
                        form.Controls[key]=input;
                    }else{
                        if(value!="")form.Values[key]=FilterLabel(key,value);
                        form.Actions[key]=()=>ChooseFilter(key,choices);
                    }
                }
                ui.Actions["ui.neutral"]=()=>{host.CloseTradePrompt();market.Applied.Clear();Search();};
                int height=Node("auctionFilters").Int("h");
                Fit(node,"ui.custom",height);
                ui.Controls["ui.custom"]=form.Render("auctionFilters",PhoneW-64,height);
            });
        }
        static string FilterLabel(string key,string value)=>value==""?"Any":key.EndsWith("Tier")?"Tier "+value:Human(value);
        IEnumerable<string> Options(string key){
            if(key.EndsWith("Tier"))return ["1","2","3","4","5"];
            if(key=="rarity")return ["common","uncommon","rare","epic","legendary"];
            string defaults=key switch{
                "category"=>"equipment weapons materials housing profession_tool companions consumables miscellaneous",
                "materialType"=>"herb ore ingot cloth thread leather reagent consumable weapon armor furniture tool miscellaneous",
                _=>"herbalism mining skinning blacksmithing tailoring leatherworking alchemy"
            };
            var items=market.Listings.AsEnumerable();
            if(key!="professionCategory")items=items.Concat(market.Bag.Rows("entries"));
            return defaults.Split(' ').Concat(items.Select(x=>x.Str(key=="materialType"?"itemType":key).Trim().ToLowerInvariant()))
                .Where(v=>v!="").Distinct().Order();
        }
        void ChooseFilter(string key,Dictionary<string,string> choices){
            Prompt("ui895","Choose an option.",title:Node(key+"Label").Str("text"),configure:(ui,node)=>{
                var list=new SharedUi(host.catalog,Doc,"Phone","Auction options");
                List<JsonNode> rows=[];
                foreach(var value in Options(key).Prepend("")){
                    var option=host.RepeatNode(Services,"ui893Body",".runtime."+rows.Count,ui,()=>{
                        choices[key]=value;ShowFilters(choices);
                    });
                    string id=option.Str("id");
                    option["x"]=0;option["y"]=3;option["w"]=0;
                    ui.Values[id]=FilterLabel(key,value);
                    if(value==choices.GetValueOrDefault(key,""))ui.Selected.Add(id);
                    list.ChildDocuments[id]=ui;rows.Add(option);
                }
                list.Collections["auctionOptions"]=()=>rows;
                int height=Node("auctionOptions").Int("h");
                Fit(node,"ui.option",height);
                ui.Controls["ui.option"]=list.Render("auctionOptions",PhoneW-64,height);
                ui.Actions["ui.negative"]=()=>ShowFilters(choices);
            });
        }
    }
}
