using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class CraftStation
    {
        static string Chance(int bp)=>(Math.Clamp(bp,0,10000)/100d).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%";
        ScrollViewer? details;
        void BookOnly(){
            selected=null;back=null;details=null;
            while(window.Children.Count>1)window.Children.RemoveAt(1);
        }
        internal void Detail(CraftBook.Entry e,int count){
            if(busy||!Current)return;
            double scroll=e==selected?details?.VerticalOffset??0:0;
            BookOnly();selected=e;quantity=Math.Clamp(count,1,Math.Max(1,e.Limit));
            var ui=Ui("Recipe details");var r=e.Recipe;
            ui.Images["craft.primary"]=Art(e.Primary);
            ui.Values["craft.title"]=r.Str("name",r.Str("recipeDefinitionId"));
            ui.Values["craft.info"]=$"Tier {r.Int("recipeTier",1)}   ·   Skill {r.Int("characterProfessionLevel")} / {r.Int("requiredProfessionLevel",1)}   ·   {e.Scope}";
            ui.Actions["craft.back"]=BookOnly;
            ui.Values["craft.limit"]="Quantity     •     Max "+e.Limit;
            ui.Values["craft.quantity"]=quantity.ToString();
            void Choose(string key,string text,int value,bool enabled){
                ui.Values[key]=text;ui.Actions[key]=()=>Detail(e,value);
                if(!enabled)ui.Disabled.Add(key);
            }
            Choose("craft.minus","-",quantity-1,quantity>1);
            Choose("craft.plus","+",quantity+1,quantity<e.Limit);
            Choose("craft.five","+5",quantity+5,quantity<e.Limit);
            Choose("craft.max","Max",e.Limit,quantity<e.Limit);
            ui.Values["craft.start"]=e.Limit>0?"Craft x "+quantity:e.Reason;
            ui.Actions["craft.start"]=()=>_=Start();
            if(e.Limit==0)ui.Disabled.Add("craft.start");
            var rows=new List<JsonNode>();
            void Line(string id,string value,bool blocked=false){
                var n=Node(id).DeepClone();if(blocked)n["ink"]="#FFB391";
                var row=Ui();if(value!="")row.Values[id]=value;
                ui.RowScopes[n]=row;rows.Add(n);
            }
            void Items(string prefix,IEnumerable<JsonNode> items,bool cost){
                int i=0;
                foreach(var item in items){
                    var n=Sample("batchScroll",prefix,i).DeepClone();i++;
                    string suffix=n.Str("id")[prefix.Length..];
                    var row=Ui();row.Images[prefix+"Art"+suffix]=Art(item);
                    row.Values[prefix+"Name"+suffix]=item.Str("itemName",item.Str("itemDefinitionId"));
                    long need=item.Long("quantityPerCraft",1)*quantity,have=item.Long("selectedQuantityAvailable",0);
                    row.Values[prefix+"Cost"+suffix]=cost?$"Need {need}   ·   Have {have}"+(have<need?$"   ·   Short {need-have}":""):
                        $"x {need}   ·   "+item.Str("bindingRule").Replace('_',' ');
                    foreach(var child in n.Rows("children")){
                        if(child.Str("kind")=="Image")StyleItem(child,item,false);
                        if(child.Str("id")==prefix+"Cost"+suffix)StyleItem(child,null,cost?have<need:!r.Bool("outputCapacityAvailable"));
                    }
                    ui.RowScopes[n]=row;rows.Add(n);
                }
            }
            var description=r.Str("description").Split("Materials:")[0].Trim();
            if(description!="")Line("descriptionBody",description);
            string tool=r.Str("requiredToolCategory").Replace('_',' ');
            var status=e.Limit>0?"Ready to craft":string.IsNullOrWhiteSpace(r.Str("eligibilityMessage"))?e.Reason:r.Str("eligibilityMessage");
            Line("eligibilityBody",status+(tool==""?"":$"   ·   {tool} T{r.Int("requiredToolTier")}"),e.Limit==0);
            Line("ingredients","MATERIALS    ·    "+CraftBook.SourceName(book.Source));
            Items("material",r.Rows("ingredients"),true);Line("yields","");Items("product",r.Rows("outputs"),false);
            string bonus="Base profession XP   +"+(decimal)r.Long("baseProfessionExperience",0)*quantity;
            if(r.Bool("qualityEligible",true)){
                bonus+="\nHQ chance "+Chance(r.Int("qualityFinalChanceBasisPoints"))+" · base "+Chance(r.Int("qualityBaseChanceBasisPoints"));
                if(r.Int("qualityGuildBonusBasisPoints")>0)bonus+=" + Guild "+Chance(r.Int("qualityGuildBonusBasisPoints"));
            }
            Line("bonusesBody",bonus);
            ui.Collections["batchScroll"]=()=>rows;
            Overlay(Frame(ui,"batch"),BookOnly);
            details=((Grid)ui.Elements["batchScroll"]).Children.OfType<ScrollViewer>().Single();
            details.ScrollToVerticalOffset(scroll);
        }
        static TextBlock Center(string value,double size,string color,bool bold=false){
            var text=Label(value,size,Ink(color),bold);text.TextAlignment=TextAlignment.Center;text.Margin=new Thickness(4);return text;
        }
        static Grid Card(StackPanel body,bool reward){
            var frame=new Border{Child=body,Width=reward?370:390,Padding=reward?new Thickness(18,16,18,16):new Thickness(12),
                CornerRadius=new CornerRadius(18),BorderThickness=new Thickness(3),Background=UiCatalog.Brush(null,"fill",reward?"#2B2725":"#1F1B19"),BorderBrush=Ink("#B05C2B")};
            var layer=new Grid{Background=Ink("#94000000")};
            layer.Children.Add(new Viewbox{Child=frame,StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(12)});
            return layer;
        }
        static string Container(string key)=>key switch{
            "inventory" or "bag"=>"Bag","home_storage" or "shared_storage"=>"Shared Storage",_=>CraftBook.Title(key)};
        static string RewardName(JsonNode item){
            var name=item.Str("itemName",item.Str("itemDefinitionId"));
            return item.Str("quality")=="fine"&&!name.Contains("[HQ]",StringComparison.OrdinalIgnoreCase)?name+" [HQ]":name;
        }
        void Result(JsonNode outcome,JsonNode? recipe,string source){
            var receipt=outcome.At("receipt");var q=receipt.At("craftingQuality");var skill=receipt.At("professionProgression");
            bool replay=outcome.Bool("isReplay"),success=outcome.Bool("success");
            if(success&&receipt.Rows("outputs").Any(o=>o.Str("itemDefinitionId")=="wayfarer_lantern")&&h.api!=null&&!h.preview)
                _=RefreshLantern(h.api,h.worldLifetime?.Token??default);
            static async Task RefreshLantern(GameApi api,CancellationToken ct){
                try{await api.GetAsync("/api/game/world/inventory",ct);}
                catch(Exception){/* Reconcile on next inventory refresh. */}
            }
            var awards=success&&receipt!=null?LevelUpNotice.Awards(receipt).Where(a=>a.Profession).ToArray():[];
            void Done(){
                if(!Current||busy)return;
                if(awards.Length>0){
                    h.CloseTradePrompt();h.levelUp?.Enqueue(awards,()=>h.audio.WorldEffect("level_up"));
                }else _=Load(source);
            }
            string xp="";long amount=skill.Long("experienceAwarded",0),bonus=skill.Long("bonusExperienceAwarded",0);
            if(amount>0)xp=$"+{amount} {skill.Str("professionName",CraftBook.Title(recipe.Str("professionId")))} XP"+(bonus>0&&bonus<=amount?$" (+{bonus:N0} bonus XP)":"");
            if(skill.Int("newTier")>skill.Int("previousTier"))xp+=$"\nTier {skill.Int("previousTier")} → {skill.Int("newTier")}";
            string hq=$"HQ: {q.Int("upgradedOutputLines")} of {q.Int("totalOutputLines")}  •  {Chance(q.Int("finalChanceBasisPoints"))} chance";
            if(!success||q.Str("interactionBand")==""){
                string text=outcome.Str("message");
                if(success&&receipt!=null){
                    if(replay)text+="\nRecovered from the existing receipt. Nothing was crafted twice.";
                    text+="\n\nCreated";
                    foreach(var o in receipt.Rows("outputs"))text+=$"\n• {RewardName(o)} x{o.Int("quantity")}";
                    if(q!=null)text+="\n"+hq;
                    text+="\n\nConsumed";
                    foreach(var i in receipt.Rows("inputs"))text+=$"\n• {i.Str("itemName")} x{i.Int("quantity")} · {Container(i.Str("containerType"))}";
                    text+="\n"+xp;
                }
                Prompt("ui877",success?"Craft Complete":"Crafting Result",text,"Done",Done);return;
            }
            var (name,label)=CraftWork.Kind(receipt.Str("serviceDefinitionKey",book.Data.Str("serviceDefinitionKey"))) switch{
                CraftWork.Tailor=>("TAILORING","Threadwork"),CraftWork.Leather=>("LEATHERWORKING","Bladework"),CraftWork.Alchemy=>("ALCHEMY","Alchemy"),
                CraftWork.Forge=>("FORGE","Heat"),_=>("FORGING","Hammer")};
            var body=Stack(Center(name+" COMPLETE",22,"#F8B265",true),Center(CraftBook.Title(q.Str("interactionBand"))+"  •  "+q.Int("interactionScore"),18,"#F6CC6F",true));
            foreach(var o in receipt.Rows("outputs")){
                var item=recipe.Rows("outputs").FirstOrDefault(i=>i.Str("itemDefinitionId")==o.Str("itemDefinitionId"))??o;
                var row=new DockPanel{Height=44,Margin=new Thickness(0,4,0,4)};
                row.Children.Add(new Border{Width=44,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(2),BorderBrush=Ink(ItemFrameColor(item)),
                    Child=new Image{Source=Art(item)}});
                var count=Center("x"+o.Int("quantity"),17,"#F8B265",true);count.Width=54;DockPanel.SetDock(count,Dock.Right);row.Children.Add(count);
                var text=Label(RewardName(o),16,o.Str("quality")=="fine"?Ink("#FFD570"):Brushes.White,true);
                text.Margin=new Thickness(10,0,8,0);text.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(text);body.Children.Add(row);
            }
            if(recipe.Bool("qualityEligible",true)){
                body.Children.Add(Center(hq,14,"#E1CDAB",true));
                body.Children.Add(Center(label+" bonus  +"+Chance(q.Int("interactionBonusBasisPoints"))+" HQ",13,"#F4BC64"));
            }else body.Children.Add(Center("Cosmetic recipe • HQ not applicable",14,"#E1CDAB",true));
            if(xp!="")body.Children.Add(Center(xp,15,"#E0CDA5",true));
            if(replay)body.Children.Add(Center("Recovered safely",12,"#C4B9A4"));
            var done=Button("Done",Done);done.Height=48;body.Children.Add(done);
            Overlay(Card(body,true),Done);h.audio.WorldEffect("gather_reward");
        }
    }
}
