using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class MercenarySession
    {
        const string Doc="Mercenaries.editor.json",GroupScene="Mercenary contracts";
        readonly Dictionary<string,int> chosen=new();
        string scene="";
        FrameworkElement? window;
        ScrollViewer? scroll;
        bool IsOpen=>window!=null&&host.tradePrompt==window;
        void Page(string name,Dictionary<string,string> labels,Dictionary<string,Action?> actions,HashSet<string>? skip=null){
            if(!Available||host.tradePrompt!=null&&!IsOpen)return;
            var offset=scene==name?scroll?.VerticalOffset??0:0;
            var template=host.catalog.Document(Doc).Rows("nodes").Single(n=>n.Str("when")==name);
            var ui=new SharedUi(host.catalog,Doc,"Phone",name);
            foreach(var (key,value) in labels)ui.Values["ui."+key]=value;
            foreach(var (key,action) in actions){
                ui.Actions["ui."+key]=action??Disabled;
                if(action==null)ui.Disabled.Add("ui."+key);
            }
            if(skip!=null)foreach(string key in skip)ui.Hidden.Add("ui."+key);
            if(IsOpen)host.CloseTradePrompt();
            host.held.Clear();host.ShowPrompt(ui,template,sheet:true);
            scene=name;window=host.tradePrompt;
            host.promptDismissed=()=>{scene="";scroll=null;window=null;};
            scroll=(ui.Elements[template.Str("id")] as Grid)?.Children.OfType<ScrollViewer>().SingleOrDefault();
            if(offset>0)scroll?.ScrollToVerticalOffset(offset);
            static void Disabled(){}
        }
        void Hire(string role){
            var b=book!;
            var npc=b.Roster[role];
            bool held=b.Contracts.Any(c=>c.Role==role);
            string quote=npc.Lines.Length==0?$"Looking for a {npc.Label.ToLowerInvariant()}?":
                npc.Lines[Random.Shared.Next(npc.Lines.Length)].Split('|')[0];
            Page("Hire mercenary",new(){
                ["name"]=npc.Name,["role"]=$"{npc.Label}  /  {npc.Profession}  [ai]",["quote"]=quote,
                ["terms"]=$"{b.Minutes} min for {b.Hire}g. Each extension costs {b.Renewal}g. Maximum {(long)b.Minutes*b.Limit} min. Paid time pauses offline and when a human takes the seat.",
                ["balance"]=$"Your gold    {b.Gold}g",["hire"]=held?"Already hired":$"Hire for {b.Hire}g"
            },new(){
                ["hire"]=held||b.Gold<b.Hire?null:()=>Confirm("Confirm hire",$"{npc.Name}\n{b.Minutes} minutes",
                    b.Hire,new JsonObject{["action"]="hire",["role"]=role},()=>Hire(role)),
                ["contracts"]=()=>Group(null),["close"]=host.CloseTradePrompt
            });
        }
        void Group(string? role){
            chosen.Clear();
            foreach(var c in book!.Contracts)
                if(c.Available>0&&(c.Role==role||c.Urgent(book.Warning)))chosen[c.Id]=1;
            DrawGroup();
        }
        void DrawGroup(){
            var b=book!;
            warnings.Seen(b);
            var labels=new Dictionary<string,string>{
                ["summary"]=$"{b.Gold}g available    /    {b.Renewal}g per extension",
                ["notice"]=b.Contracts.Length==0?"No current contracts. Visit the mercenaries in the tavern.":
                    b.Fighting?"Finish this fight before changing contracts.":
                    b.Contracts.Any(c=>c.LastCall)?"Last call! Renew before the timer ends or rehire at the tavern.":
                    b.Contracts.All(c=>c.Available==0)?"Maximum time purchased. Hire again at the tavern when time runs out.":
                    "Tap + time to cycle through extra periods. Remaining time is shown in minutes and seconds."
            };
            var actions=new Dictionary<string,Action?>{["close"]=host.CloseTradePrompt};
            var skip=new HashSet<string>();
            foreach(var id in chosen.Keys.ToArray())
                if(!b.Contracts.Any(c=>c.Id==id&&c.Available>=chosen[id]))chosen.Remove(id);
            for(int i=0;i<4;i++){
                if(i>=b.Contracts.Length){skip.Add("row"+i);continue;}
                var c=b.Contracts[i];
                var npc=b.Roster[c.Role];
                int count=chosen.GetValueOrDefault(c.Id);
                labels["name"+i]=npc.Name;
                labels["time"+i]=$"{npc.Label} / {c.TimeLabel()} / {c.Paid} of {c.Limit}";
                labels["add"+i]=c.Available==0?"Limit":count==0?"+ time":"+"+c.Duration(count);
                actions["add"+i]=c.Available==0?null:()=>{
                    if(count>=c.Available)chosen.Remove(c.Id);else chosen[c.Id]=count+1;
                    DrawGroup();
                };
                actions["dismiss"+i]=b.Fighting?null:()=>Confirm("End contract?",
                    $"Dismiss {npc.Name} now? Unused time is lost. A new hire costs {b.Hire}g.",0,
                    new JsonObject{["action"]="dismiss",["lines"]=new JsonArray(c.Line(0))},DrawGroup);
            }
            void Option(string key,string title,Dictionary<string,int> selection){
                long cost=b.Price(selection);
                labels[key]=$"{title}    {cost}g";
                actions[key]=selection.Count==0||b.Fighting||cost>b.Gold?null:()=>{
                    var lines=new JsonArray();var summary=new List<string>();
                    foreach(var c in b.Contracts)if(selection.TryGetValue(c.Id,out int periods)){
                        lines.Add(c.Line(periods));summary.Add(b.Roster[c.Role].Name+"   +"+c.Duration(periods));
                    }
                    Confirm("Confirm renewal",string.Join("\n",summary),cost,
                        new JsonObject{["action"]="renew",["lines"]=lines},DrawGroup);
                };
            }
            if(b.Contracts.All(c=>c.Available==0))skip.UnionWith(["renew","all","maximum"]);
            else{
                Option("renew","Renew selected",new(chosen));
                Option("all","Renew all",b.Selectable(false));
                Option("maximum","Extend to maximum",b.Selectable(true));
            }
            Page(GroupScene,labels,actions,skip);
        }
        void Confirm(string title,string details,long cost,JsonObject command,Action back){
            Page("Confirm contract",new(){
                ["heading"]=title,["details"]=details,["total"]=cost==0?"No refund":$"{cost}g    /    {book!.Gold}g available",
                ["accept"]=cost==0?"End contract":$"Pay {cost}g"
            },new(){["cancel"]=back,["accept"]=()=>Submit(command,cost)});
        }
    }
}
