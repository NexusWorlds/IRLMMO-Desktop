using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using static IRLMMO.Desktop.DiscordNative;

namespace IRLMMO.Desktop;

internal sealed class DiscordPresence : IDisposable
{
    internal static readonly Dictionary<string,string[]> Lines=ReadLines();
    static Dictionary<string,string[]> ReadLines(){
        var source=ClientData.Text("DiscordPresenceLines.txt");
        return Regex.Matches(source,@"(?ms)^    ([A-Z_]+)\(\s*(.*?)^    \)").ToDictionary(m=>m.Groups[1].Value,
            m=>Regex.Matches(m.Groups[2].Value,"\"([^\"]+)\"").Select(x=>x.Groups[1].Value).ToArray());
    }
    private static readonly Result completed=Completed;
    private static int sequence;
    private static DiscordPresence? active;
    private readonly Dictionary<string,int> previous=new();
    private long next,deadline,refresh;
    private bool reconnect;
    internal static bool Due(long now,long next,long deadline,long refresh,bool unchanged) =>
        deadline==0 && now>=next && (!unchanged || now>=refresh);

    internal static string Failure(int type,int code) => type switch {
        9 => "Open the Discord desktop app and sign in. Retrying automatically.",
        1 => "Discord network unavailable. Retrying automatically.",
        8 => "Discord denied access. Check the signed-in desktop account.",
        _ => $"Discord update failed ({type}/{code}). Retrying automatically."
    };
    private readonly ulong started=(ulong)DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    private int generation;
    private nint client;
    private string scene="",details="",sent="";
    internal string Status="Waiting for activity.";
    internal static string PartyText(int players)=>players switch{1=>"Flying solo. First pick of the loot!",>=2 and <=64=>$"Party of {players}. We had a plan.",_=>""};
    static void Completed(nint result,nint tag){
        if(result==0)return;
        try{
            if(active is not {} p||tag!=p.generation)return;
            p.deadline=0;
            if(Discord_ClientResult_Successful(result)!=0)p.Status="Sent to Discord\n"+p.sent;
            else{
                p.Status=Failure(Discord_ClientResult_Type(result), Discord_ClientResult_ErrorCode(result));
                p.reconnect=true;
                p.next=Environment.TickCount64+1000L*(long)Math.Clamp(Discord_ClientResult_RetryAfter(result)+1,15,86400);p.sent="";
            }
        }finally{Discord_ClientResult_Drop(result);}
    }
    internal void Update(string desired,int count){
        long now=Environment.TickCount64;
        if(deadline>0&&now>=deadline){Dispose();next=now+15000;Status="Discord did not respond. Retrying.";}
        if(scene!=desired){
            var lines=Lines[desired];
            var i=previous.TryGetValue(desired,out var last)&&lines.Length>1?(last+Random.Shared.Next(1,lines.Length))%lines.Length:Random.Shared.Next(lines.Length);
            previous[desired]=i;scene=desired;details=lines[i];
        }
        string line=PartyText(count);
        string summary=details+(line.Length>0?" • "+line:"");
        // The local Discord process can restart without notifying an idle RPC client.
        if(!Due(now,next,deadline,refresh,sent==summary))return;
        if(reconnect){Dispose();reconnect=false;}
        if(client==0){Discord_Client_Init(ref client);if(client==0)throw new InvalidOperationException();Discord_Client_SetApplicationId(ref client,AppId);}
        nint activity=0,timestamps=0;
        void SetText(string value,bool state){
            var buffer=new DiscordNative.Buffer{Data=Marshal.StringToCoTaskMemUTF8(value),Size=(nuint)Encoding.UTF8.GetByteCount(value)};
            try{if(state)Discord_Activity_SetState(ref activity,ref buffer);else Discord_Activity_SetDetails(ref activity,ref buffer);}
            finally{Marshal.FreeCoTaskMem(buffer.Data);}
        }
        try{
            Discord_Activity_Init(ref activity);Discord_ActivityTimestamps_Init(ref timestamps);
            if(activity==0||timestamps==0)throw new InvalidOperationException();
            Artwork(ref activity);
            Discord_Activity_SetType(ref activity,0);SetText(details,false);if(line!="")SetText(line,true);
            Discord_ActivityTimestamps_SetStart(ref timestamps,started);Discord_Activity_SetTimestamps(ref activity,ref timestamps);
            next=now+5000;deadline=now+15000;refresh=now+120000;active=this;generation=++sequence;sent=summary;Status="Updating Discord\n"+sent;
            Discord_Client_UpdateRichPresence(ref client,ref activity,completed,0,generation);
        }finally{if(timestamps!=0)Discord_ActivityTimestamps_Drop(ref timestamps);if(activity!=0)Discord_Activity_Drop(ref activity);}
    }
    public void Dispose(){
        if(active==this)active=null;
        if(client!=0){Discord_Client_ClearRichPresence(ref client);Discord_RunCallbacks();Discord_Client_Drop(ref client);client=0;}
        deadline=0;sent="";
    }
}
