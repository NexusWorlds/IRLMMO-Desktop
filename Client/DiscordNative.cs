using System.Runtime.InteropServices;
using System.Reflection;

namespace IRLMMO.Desktop;

// x64 ABI for Discord Social SDK 1.11.25595, see DiscordSdk/cdiscord.h.
// Discord handles wrap one opaque pointer. C bool is one byte.
internal static class DiscordNative
{
    const string Lib="discord_partner_sdk.dll";
    internal const ulong AppId=1578606018185924701;
    [StructLayout(LayoutKind.Sequential)]
    internal struct Buffer { public nint Data; public nuint Size; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Result(nint result,nint context);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Change(ulong id,byte value,nint context);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Capture(nint samples,ulong frames,int rate,ulong channels,nint context);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)]
    static extern byte Discord_Activity_Details(ref nint activity,out Buffer details);
    // Exercise the SDK's x64 string ABI without creating a Discord client or submitting activity.
    internal static bool CheckActivity(string line){
        nint activity=0;Buffer returned=default;
        var text=new Buffer{Data=Marshal.StringToCoTaskMemUTF8(line),Size=(nuint)System.Text.Encoding.UTF8.GetByteCount(line)};
        try{
            Discord_Activity_Init(ref activity);
            if(activity==0)return false;
            Discord_Activity_SetDetails(ref activity,ref text);
            return Discord_Activity_Details(ref activity,out returned)!=0&&returned.Size==text.Size&&returned.Data!=0&&
                Marshal.PtrToStringUTF8(returned.Data,(int)returned.Size)==line;
        }finally{
            if(returned.Data!=0)Discord_Free(returned.Data);
            if(activity!=0)Discord_Activity_Drop(ref activity);
            Marshal.FreeCoTaskMem(text.Data);
        }
    }
    internal static bool VerifyExports(){
        var dll=NativeLibrary.Load(System.IO.Path.Combine(AppContext.BaseDirectory,Lib));
        try{
            return typeof(DiscordNative).GetMethods(BindingFlags.NonPublic|BindingFlags.Static)
                .Where(m=>m.GetCustomAttribute<DllImportAttribute>()!=null).All(m=>NativeLibrary.TryGetExport(dll,m.Name,out _));
        }finally{NativeLibrary.Free(dll);}
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_RunCallbacks();
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Free(nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_Init(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_Drop(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SetApplicationId(ref nint p0, ulong p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_Client_GetStatus(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_Connect(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_Disconnect(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Client_GetCurrentUserV2(ref nint p0, out nint p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern ulong Discord_UserHandle_Id(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_UserHandle_Drop(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Client_GetLobbyHandle(ref nint p0, ulong p1, out nint p2);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_LobbyHandle_Drop(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_UpdateToken(ref nint p0, int p1, Buffer p2, Result p3, nint p4, nint p5);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_ClientResult_Successful(nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ClientResult_Drop(nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern float Discord_ClientResult_RetryAfter(nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SetSelfMuteAll(ref nint p0, byte p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SetSelfDeafAll(ref nint p0, byte p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Client_StartCallWithAudioCallbacks(ref nint p0, ulong p1, nint p2, nint p3, nint p4, Capture p5, nint p6, nint p7, out nint p8);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_EndCall(ref nint p0, ulong p1, nint p2, nint p3, nint p4);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetParticipantChangedCallback(ref nint p0, Change p1, nint p2, nint p3);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetSpeakingStatusChangedCallback(ref nint p0, Change p1, nint p2, nint p3);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_Call_GetStatus(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_GetParticipants(ref nint p0, out Buffer p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetPTTReleaseDelay(ref nint p0, uint p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetPTTActive(ref nint p0, byte p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetAudioMode(ref nint p0, int p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetSelfMute(ref nint p0, byte p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetSelfDeaf(ref nint p0, byte p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetLocalMute(ref nint p0, ulong p1, byte p2);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_SetParticipantVolume(ref nint p0, ulong p1, float p2);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Call_Drop(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_GetRelationshipHandle(ref nint p0, ulong p1, out nint p2);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_RelationshipHandle_DiscordRelationshipType(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_RelationshipHandle_GameRelationshipType(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_RelationshipHandle_Drop(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_Init(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_Drop(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetType(ref nint p0, int p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetState(ref nint p0, ref Buffer p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetDetails(ref nint p0, ref Buffer p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityTimestamps_Init(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityTimestamps_SetStart(ref nint p0, ulong p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetTimestamps(ref nint p0, ref nint p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityTimestamps_Drop(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_UpdateRichPresence(ref nint p0, ref nint p1, Result p2, nint p3, nint p4);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_ClearRichPresence(ref nint p0);
}
