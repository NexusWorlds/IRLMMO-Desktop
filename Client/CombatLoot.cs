using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// One controller per fight. The server supplies every choice, score and winner.
internal sealed class CombatLoot(string owner)
{
    internal sealed record Offer(JsonNode Item,DateTimeOffset Opens,DateTimeOffset Deadline,JsonNode Choice)
    {
        internal string Id=>Item.Str("id");
        internal int Score=>Choice.Int("score") is >=1 and <=100?Choice.Int("score"):0;
        internal bool Answered=>DateTimeOffset.TryParse(Choice.Str("respondedAt"),out _);
        internal int Seconds(DateTimeOffset now)=>(int)Math.Clamp(Math.Ceiling((Deadline-now).TotalSeconds),0,10);
    }
    static IEnumerable<Offer> Offers(JsonNode session,string character){
        if(string.IsNullOrWhiteSpace(character)||CombatApi.Player(session,character)==null)yield break;
        foreach(var item in session.At("outcome").Rows("groupLootOffers")){
            if(string.IsNullOrWhiteSpace(item.Str("id"))||
                !DateTimeOffset.TryParse(item.Str("opensAt"),out var opens)||
                !DateTimeOffset.TryParse(item.Str("deadline"),out var deadline)||deadline<=opens)continue;
            var choice=item.Rows("choices").FirstOrDefault(c=>c.Str("characterId").Equals(character,StringComparison.OrdinalIgnoreCase));
            if(choice!=null&&!choice.Bool("isAssistant"))yield return new(item,opens,deadline,choice);
        }
    }
    internal static bool Pending(JsonNode? s)=>CombatApi.Terminal(s)&&s.Str("resultCode")=="loot_roll_pending";
    internal static bool Accepts(JsonNode current,JsonNode? next,string character)=>
        CombatApi.CanAccept(current,next,character)&&(!CombatApi.Terminal(current)||Pending(current)&&CombatApi.Terminal(next));
    readonly HashSet<string> finished=[];
    long revealUntil,nextPoll;
    string? sending;
    bool reading;
    internal bool Blocking {get;private set;}
    internal Offer? Visible {get;private set;}
    internal bool Submitting=>sending!=null;
    internal string Feedback {get;private set;}="";
    internal void Update(JsonNode session,DateTimeOffset now,long elapsed){
        if(elapsed<revealUntil)return;
        Blocking=Pending(session);
        if(!Blocking){Visible=null;return;}
        var active=Offers(session,owner).FirstOrDefault(o=>!finished.Contains(o.Id)&&now>=o.Opens&&now-o.Deadline<TimeSpan.FromSeconds(2));
        if(active?.Id!=Visible?.Id)Feedback="";
        Visible=active;
        if(active==null)return;
        if(active.Score!=0){
            finished.Add(active.Id);
            revealUntil=elapsed+2000;
        }else if(active.Answered||now>=active.Deadline){
            finished.Add(active.Id);Visible=null;
        }
    }
    internal bool StartAnswer(string id,DateTimeOffset now){
        if(Submitting||!Blocking||Visible is not {} offer||offer.Id!=id||finished.Contains(id)||
            now<offer.Opens||now>=offer.Deadline)return false;
        sending=id;Feedback="";
        return true;
    }
    internal void EndAnswer(bool received){
        if(!received&&Visible?.Id==sending)Feedback="Could not submit. Try again.";
        sending=null;
    }
    internal bool StartPoll(long elapsed){
        if(reading||Submitting||elapsed<nextPoll)return false;
        reading=true;nextPoll=elapsed+650;return true;
    }
    internal void EndPoll()=>reading=false;
}

public sealed partial class MainWindow
{
    CombatLoot? combatLoot;
    Task lootRequest=Task.CompletedTask;
    void AnswerLoot(string id,bool roll){
        if(combatLoot is not {} loot||!CombatLoot.Pending(combatSnapshot)||api==null||worldLifetime==null||
            !loot.StartAnswer(id,combatClock.Now))return;
        RefreshCombatPresentation();
        lootRequest=ReadLoot(loot,id,roll);
    }
    async Task ReadLoot(CombatLoot loot,string? offerId=null,bool roll=false){
        var sessionId=combatSnapshot.Str("combatSessionId");
        var path=CombatApi.Path(sessionId);
        bool received=false;
        bool Current()=>combatLoot==loot&&combatSnapshot.Str("combatSessionId")==sessionId;
        try{
            var token=worldLifetime!.Token;
            var response=offerId==null?await api!.GetAsync(path,token):
                await api!.PostAsync(path+"/loot",new{offerId,roll},token);
            if(!Current()||combatSnapshot==null)return;
            received=CombatLoot.Accepts(combatSnapshot,CombatApi.Snapshot(response),MyCharacterId);
            if(received)AcceptCombat(response,true);
        }catch(OperationCanceledException){}
        catch(Exception){ /* A failed poll leaves the receipt intact. Only a player can retry an answer. */ }
        finally{
            if(offerId==null)loot.EndPoll();else loot.EndAnswer(received);
            if(Current())RefreshCombatPresentation();
        }
    }
}
