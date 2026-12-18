using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    MercenarySession? mercs;

    // One session per world login. There is no local contract clock or party-seat allocator.
    sealed partial class MercenarySession(MainWindow host,GameApi client,string owner,CancellationToken token)
    {
        const string Endpoint="/api/game/party/mercenaries";
        readonly ContractWarnings warnings=new();
        MercenaryBook? book;
        long next=Environment.TickCount64+600;
        int generation;
        bool modifying,polling,suspended;
        internal bool HasContracts=>book?.Contracts.Length>0;
        internal Task Pending {get;private set;}=Task.CompletedTask;
        bool Current=>host.mercs==this&&!token.IsCancellationRequested&&host.MyCharacterId==owner;
        bool Available=>Current&&!host.CombatOwnsInput&&!host.changingRoom&&(host.IsActive||host.preview);
        bool InTavern=>host.indoor?.Tavern==true;
        internal void ChangeScene(){
            if(!modifying){generation++;polling=false;}
            if(IsOpen||host.tradePrompt is ContractRing)host.CloseTradePrompt();
            next=Environment.TickCount64+(InTavern?0:600);
        }
        internal void Tick(long now){
            if(!Available){
                if(!suspended){suspended=true;ChangeScene();}
                return;
            }
            if(suspended){suspended=false;next=now+600;}
            if(!modifying&&!polling&&now>=next&&(!InTavern||host.indoor!.Ready))Sync();
        }
        internal void Sync(bool show=false,string? role=null,bool hire=false){
            if(!Available||modifying||hire&&!InTavern)return;
            Pending=Request(new JsonObject{["action"]="sync"},show,role,hire);
        }
        internal void Open(string? role=null,bool hire=false)=>Sync(true,role,hire);
        internal void Staff(string role){
            if(!Available||modifying||!InTavern)return;
            if(book?.Contracts.Any(c=>c.Role==role)==true)Radial(role,null);
            else Open(role,true);
        }
        internal bool Owned(JsonNode member)=>member.Str("memberKind").Equals("party_assistant",StringComparison.OrdinalIgnoreCase)
            &&member.Str("displayName").StartsWith("[ai] ",StringComparison.Ordinal)&&owner!=""
            &&member.Str("assistantSummonerCharacterId").Equals(owner,StringComparison.OrdinalIgnoreCase);
        internal void Target(JsonNode member){
            if(!Owned(member))return;
            host.ClosePanel("Social");
            Radial(member.Str("assistantRoleKey"),member.Str("characterId"));
        }
        void Submit(JsonObject command,long cost){
            if(!Available||modifying||!IsOpen)return;
            host.CloseTradePrompt();
            command["cost"]=cost;
            Pending=Request(command,false,null,false);
        }
        async Task Request(JsonObject command,bool show,string? role,bool hire){
            var context=host.indoor;
            bool tavern=InTavern;
            string action=command.Str("action");
            bool write=action!="sync";
            int serial=++generation;
            modifying=write;polling=true;
            long revision=host.goldRevision;
            command["characterId"]=owner;command["tavern"]=tavern;
            command["actionId"]=Guid.NewGuid().ToString();
            command["cost"]=command.Long("cost",0);
            bool Valid()=>Current&&serial==generation;
            try{
                var data=await client.PostAsync(Endpoint,command,token);
                if(!Valid())return;
                var updated=MercenaryBook.Parse(data,tavern);
                if(write&&data.At("contracts") is not JsonArray)
                    throw new InvalidOperationException("No confirmed receipt. Check your contracts before trying again.");
                if(host.indoor!=context||!Available){
                    next=Environment.TickCount64+500;
                    return;
                }
                if(tavern)context!.BindOffers(data);
                bool changed=HasContracts!=(updated.Contracts.Length>0);
                book=updated;
                if(write){
                    if(data.Long("gold")>=0&&revision==host.goldRevision)host.ApplyGold(updated.Gold);
                    else _=host.RefreshGoldAsync(true);
                    host.ShowInteractionNotice(action switch{"hire"=>"Mercenary hired.","renew"=>"Contracts renewed.",_=>"Contract ended."});
                    host.socialRevision++;host.nextSocialRefresh=DateTime.MinValue;
                    _=host.RefreshSocialStateAsync(true);
                }
                if(changed&&host.panels.ContainsKey("Social")&&host.socialScene=="Party roster")host.RenderSocial("Party roster");
                next=updated.Contracts.Length==0?long.MaxValue:Environment.TickCount64+(updated.Contracts.Any(c=>c.LastCall)?5000:15000);
                bool due=warnings.Pending(updated);
                // Don't replace a trade, combat prompt or a confirmation that the player is reading.
                if(host.tradePrompt!=null&&!IsOpen)return;
                if(show||due&&!IsOpen||write&&HasContracts){
                    if(hire&&role!=null)Hire(role);
                    else Group(role);
                }else if(IsOpen&&scene==GroupScene){
                    DrawGroup();
                }
            }catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception ex){
                if(!Valid())return;
                next=Environment.TickCount64+(write?500:30000);
                if(!Available||host.indoor!=context)return;
                if(show||write){
                    string message=ex is ApiException error&&(int)error.Status is 404 or 405
                        ?$"This GameServer is missing the mercenary update (HTTP {(int)error.Status}).":ex.Message;
                    host.ShowInteractionNotice(message);
                }else if(tavern&&context!.Exchanges.Count==0&&!context.StaffRetrying){
                    context.StaffRetrying=true;context.Notice?.Invoke("Couldn't load Tavern mercenaries. Retrying.");
                }
            }finally{
                if(Valid()){modifying=polling=false;}
            }
        }
    }
}
