using System.IO;
using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

// Android MercenaryContracts.kt. Remaining time, human substitutions, limits and
// the final grace period always come from the selected character's server snapshot.
internal sealed record MercenaryContract(string Id,string Role,int Paid,int Limit,int Period,int Remaining,int Final,bool Paused)
{
    internal int Available=>Math.Max(0,Limit-Paid);
    internal bool LastCall=>Final>0;
    internal (string,int,bool) WarningKey=>(Id,Paid,LastCall);
    internal bool Urgent(int minutes)=>LastCall||(!Paused&&Remaining>0&&Remaining<=minutes*60L);
    internal string Duration(int count)=>Period==3600?$"{count} hr":$"{(long)count*Period/60} min";
    internal string TimeLabel(){
        int seconds=LastCall?Final:Remaining;
        string time=$"{seconds/60}:{seconds%60:00}";
        return LastCall?"Last call "+time:Paused?"Paused "+time:Remaining==0?"Finishing fight":time+" left";
    }
    internal JsonObject Line(int periods)=>new(){["id"]=Id,["periods"]=periods,["paid"]=Paid};
}

internal sealed record MercenaryOffer(string Name,string Label,string Profession,string[] Lines);
internal sealed record MercenaryBook(MercenaryContract[] Contracts,Dictionary<string,MercenaryOffer> Roster,
    long Gold,int Hire,int Renewal,int Minutes,int Limit,int Warning,bool Fighting)
{
    internal static MercenaryBook Parse(JsonNode data,bool tavern){
        if(data.At("error")!=null)throw new InvalidOperationException(data.Str("error","Unable to refresh contracts."));
        GameplayActions.CheckResult(data,null);
        static void Require(bool ok){
            if(!ok)throw new InvalidDataException("The tavern could not load the latest contracts. Try again.");
        }
        var offers=new Dictionary<string,MercenaryOffer>();
        foreach(var row in data.Rows("roster")){
            string profession=row.Str("classId");
            Require(row.Str("name").Trim()!=""&&row.Str("displayRole")!=""&&profession!=""&&row.At("lines") is JsonArray);
            var lines=row["lines"]!.AsArray().Select(v=>v!.GetValue<string>()).ToArray();
            Require(offers.TryAdd(row.Str("role"),new(row.Str("name"),row.Str("displayRole"),char.ToUpperInvariant(profession[0])+profession[1..],lines)));
        }
        var contracts=new List<MercenaryContract>();
        foreach(var c in data.Rows("contracts")){
            Require(c.Str("id")!=""&&c.Int("periodSeconds")>0&&c.Int("paid",-1)>=0&&c.Int("limit")>0&&
                c.Int("remaining",-1)>=0&&c.Int("finalSeconds",int.MinValue)!=int.MinValue&&bool.TryParse(c.Str("paused"),out _)&&
                contracts.All(x=>x.Id!=c.Str("id")&&x.Role!=c.Str("role")));
            if(!offers.ContainsKey(c.Str("role")))throw new InvalidDataException("Missing contract details. Try again.");
            contracts.Add(new(c.Str("id"),c.Str("role"),c.Int("paid"),c.Int("limit"),c.Int("periodSeconds"),
                c.Int("remaining"),c.Int("finalSeconds"),c.Bool("paused")));
        }
        Require(contracts.Count<=4);
        if(tavern)Require(IndoorView.Posts.All(p=>offers.ContainsKey(p.Role))&&data.Int("minutes")>0&&data.Int("maxPeriods")>0);
        if(tavern||contracts.Count>0)Require(data.Long("gold")>=0&&data.Int("hireGold")>0&&data.Int("renewGold")>0);
        return new(contracts.ToArray(),offers,data.Long("gold",0),data.Int("hireGold"),data.Int("renewGold"),
            data.Int("minutes"),data.Int("maxPeriods"),data.Int("warningMinutes"),data.Bool("fighting"));
    }
    internal Dictionary<string,int> Selectable(bool maximum)=>Contracts.Where(c=>c.Available>0)
        .ToDictionary(c=>c.Id,c=>maximum?c.Available:1);
    internal long Price(Dictionary<string,int> selected)=>checked(selected.Values.Sum(n=>(long)n)*Renewal);
}

internal sealed class ContractWarnings
{
    readonly HashSet<(string,int,bool)> seen=[];
    internal bool Pending(MercenaryBook book){
        seen.IntersectWith(book.Contracts.Select(c=>c.WarningKey));
        return !book.Fighting&&book.Contracts.Any(c=>c.Urgent(book.Warning)&&!seen.Contains(c.WarningKey));
    }
    internal void Seen(MercenaryBook book){
        if(book.Fighting||!book.Contracts.Any(c=>c.Urgent(book.Warning)))return;
        foreach(var c in book.Contracts)
            if(c.LastCall||(!c.Paused&&c.Remaining>0&&c.Remaining<=book.Warning*60L+120))seen.Add(c.WarningKey);
    }
}
