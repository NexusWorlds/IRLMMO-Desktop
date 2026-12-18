using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    readonly DispatcherTimer progressTimer=new(){Interval=TimeSpan.FromSeconds(1)};
    long? visibleSince;
    long visibleMillis,awardDue;
    string playedBy="",playedSession="";
    Task reportingTime=Task.CompletedTask;
    readonly Dictionary<string,SocialNotice> achievements=[];
    readonly HashSet<string> acknowledgedAwards=[];
    bool fetchingAwards;
    void SetupProgress(){
        progressTimer.Tick+=(_,_)=>ProgressPulse();
        Activated+=(_,_)=>ProgressPulse();
        Deactivated+=(_,_)=>FlushTime();
        StateChanged+=(_,_)=>ProgressPulse();
        progressTimer.Start();
    }
    void ProgressCharacter(string id){
        if(id==playedBy&&playedSession==api?.SessionId)return;
        FlushTime();visibleMillis=0;playedBy=id;playedSession=api?.SessionId??"";
        achievements.Clear();acknowledgedAwards.Clear();
        ProgressPulse();
    }
    void ProgressPulse(){
        if(closing||!IsActive||WindowState==WindowState.Minimized||sessionOverlay!=null||playedBy==""||
           api?.SignedIn!=true||playedSession!=api.SessionId||api.IsOfflineFixture){FlushTime();return;}
        long now=Environment.TickCount64;
        visibleSince??=now;
        if(now-visibleSince+visibleMillis>=30000){FlushTime();visibleSince=now;}
        if(!preview&&worldLifetime!=null&&map!=null&&awardDue>0&&now>=awardDue&&!fetchingAwards&&!CombatOwnsInput){
            awardDue=now+20000;_=CheckAchievements();
        }
    }
    void FlushTime(){
        if(visibleSince is not {} start)return;
        visibleSince=null;
        visibleMillis+=Math.Max(0,Environment.TickCount64-start);
        var seconds=visibleMillis/1000;visibleMillis%=1000;
        if(seconds>0&&api is {} client)reportingTime=SendPlayed(reportingTime,client,playedSession,playedBy,seconds);
    }
    static async Task SendPlayed(Task previous,GameApi client,string session,string owner,long seconds){
        await previous;
        while(seconds>0&&client.SignedIn&&client.SessionId==session&&owner!=""){
            int chunk=(int)Math.Min(90,seconds);
            try{await client.PostAsync(LifetimeProgress.Path+"/time-played",new{
                clientOperationId=Guid.NewGuid().ToString(),expectedCharacterId=owner,elapsedSeconds=chunk});}
            catch(Exception){return;} // Best effort. Never replay an ambiguous result.
            seconds-=chunk;
        }
    }
    async Task CheckAchievements(){
        if(api==null||worldLifetime==null||fetchingAwards)return;
        fetchingAwards=true;var generation=worldGeneration;
        try{
            var data=await api.GetAsync(LifetimeProgress.Path,worldLifetime.Token);
            if(generation==worldGeneration&&ProgressOwner(data))SyncAwards(data);
        }catch(Exception){/* The next foreground refresh reconciles the pending list. */}
        finally{fetchingAwards=false;}
    }
    void SyncAwards(JsonNode data){
        achievements.Clear();
        var pending=new HashSet<string>();
        foreach(var n in data.Rows("pendingAchievementUnlocks")){
            var key=n.Str("key").Trim();if(key.Length==0)continue;
            var scope=n.Str("scopeType","character").Trim().ToLowerInvariant();
            var owner=data.Str(scope=="account"?"userId":"characterId");
            if(owner=="")continue;
            var version=Math.Max(1,n.Int("definitionVersion"));
            var id=$"achievement-unlock:{scope}:{owner}:{key}:v{version}";
            if(!pending.Add(id)||acknowledgedAwards.Contains(id))continue;
            achievements[id]=new(id,"ui509","Achievement Unlocked",LifetimeProgress.FieldText(n,"name","Achievement"),
                n.Str("description"),null,()=>{if(!panels.ContainsKey("Progress"))OpenPanel("Progress");
                    else{BringFront(panels["Progress"]);_=LoadProgress(true);}},Primary:"View",
                OnClose:()=>_=AcknowledgeAward(id,key,scope,version));
        }
        acknowledgedAwards.IntersectWith(pending);
    }
    async Task AcknowledgeAward(string id,string key,string scope,int version){
        if(api==null||!acknowledgedAwards.Add(id))return;
        achievements.Remove(id);
        try{await api.PostAsync(LifetimeProgress.Path+"/achievements/"+Uri.EscapeDataString(key)+"/acknowledge",
            new{scopeType=scope,definitionVersion=version});}
        catch(Exception){acknowledgedAwards.Remove(id);dismissedNotices.Remove(id);}
    }
}
