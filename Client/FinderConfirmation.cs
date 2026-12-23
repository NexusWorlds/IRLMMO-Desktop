using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class FinderSession
    {
        string? asked,reviewing,choice;
        bool confirmingLeave,stale;
        string readyMessage="";
        JsonNode? Check=>ReadCheck(queue);
        static JsonNode? ReadCheck(JsonNode? q){
            if(q.At("offer")!=null||q.At("readyCheck") is not JsonObject check||
                string.IsNullOrWhiteSpace(check.Str("id"))||check.Int("total") is <1 or >5||
                check.Int("ready",-1)<0||check.Int("ready")>check.Int("total")||
                !bool.TryParse(check.Str("leader"),out _)||!bool.TryParse(check.Str("confirmed"),out _))return null;
            return check;
        }
        static bool NeedsReply(JsonNode? check)=>check!=null&&!check.Bool("leader")&&!check.Bool("confirmed");
        static bool Complete(JsonNode? check)=>check==null||!NeedsReply(check)&&check.Int("ready")==check.Int("total");
        static string Progress(JsonNode check)=>$"{check.Int("ready")}/{check.Int("total")} players ready";
        string Description(JsonNode check){
            var reason=queue.Str("waitingReason");
            var hint=Eligible(check).Length==0?"No eligible roles available.":NeedsReply(check)?"Confirm to join your party.":"You’re ready.";
            return $"{queue.Str("dungeon","Random Dungeon")}\n{Progress(check)}\n{hint}"+(string.IsNullOrWhiteSpace(reason)?"":"\n"+reason);
        }
        static string[] Eligible(JsonNode check)=>Strings(check,"roles").Where(r=>r is "tank" or "healer" or "support" or "damage").Distinct().ToArray();
        void UpdateConfirmation(JsonNode? previous){
            var check=Check;
            if(!NeedsReply(check))asked=null;
            if(Open&&reviewing!=null){
                if(check==null||check.Str("id")!=reviewing||previous.Bool("leader")!=check.Bool("leader")||
                   previous.Bool("confirmed")!=check.Bool("confirmed")||previous.Str("role")!=check.Str("role")||
                   !JsonNode.DeepEquals(previous.At("roles"),check.At("roles"))){
                    host.CloseTradePrompt();
                    asked=null;
                }else if(!confirmingLeave&&readyMessage!=Description(check))Review(false,choice);
            }
            if(NeedsReply(check)&&asked!=check.Str("id")&&host.tradePrompt==null)Review();
        }
        void Review(bool leaving=false,string? selected=null){
            if(!Active||travelling||AtBoss||host.tradePrompt!=null&&!Open||Check is not {} check)return;
            bool leader=check.Bool("leader");
            if(leaving&&leader)return;
            string ticket=check.Str("id");
            asked=reviewing=ticket;
            confirmingLeave=leaving;
            var roles=Eligible(check);
            choice=roles.Contains(selected)?selected:roles.Contains(check.Str("role"))?check.Str("role"):roles.FirstOrDefault();
            bool modern=host.catalog.Node(Doc,"finder_ready")!=null;
            readyMessage=leaving?"You’ll leave the party and give up your spot in the dungeon.":Description(check);
            var rows=new List<Row>{new("message",readyMessage)};
            if(!leaving){
                rows.Add(new("roleTitle","Choose your role"));
                foreach(var key in roles){
                    bool chosen=choice==key;
                    rows.Add(new(chosen?"role":"roleAlt",Choice(chosen,RoleName(key)),()=>Review(false,key)));
                }
            }
            rows.Add(new(modern?"confirmRole":"preference",leaving?"Stay in party":"Confirm role",()=>{
                if(leaving)Review(false,choice);
                else if(choice!=null)Change("ready",ticket,choice);
            },leaving||choice!=null));
            if(!leader)rows.Add(new(modern?"leaveParty":"rituals",leaving?"Leave party":"Leave party…",()=>{
                if(leaving)Change("declineReady",ticket);
                else Review(true,choice);
            }));
            Page(modern?"finder_ready":"ui348",rows,leaving?"Leave party?":NeedsReply(check)?"Join dungeon?":"Change role");
        }
    }
}
