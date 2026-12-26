using System.Runtime.InteropServices;
using System.Reflection;

namespace IRLMMO.Desktop;

// x64 ABI for Discord Social SDK 1.11.25595, see DiscordSdk/cdiscord.h.
// Discord handles wrap one opaque pointer. C bool is one byte.
internal static class DiscordNative
{
    const string Lib="discord_partner_sdk.dll";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void AuthorizationCallback(nint result,Buffer code,Buffer redirect,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationArgs_Init(ref nint args);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationArgs_Drop(ref nint args);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationArgs_SetClientId(ref nint args,ulong clientId);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern ulong Discord_AuthorizationArgs_ClientId(ref nint args);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationArgs_SetScopes(ref nint args,Buffer scopes);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationArgs_Scopes(ref nint args,out Buffer scopes);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationArgs_SetState(ref nint args,ref Buffer state);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_AuthorizationArgs_State(ref nint args,out Buffer state);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationArgs_SetCodeChallenge(ref nint args,ref nint proof);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_AuthorizationArgs_CodeChallenge(ref nint args,out nint proof);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationCodeChallenge_Init(ref nint proof);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationCodeChallenge_Drop(ref nint proof);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationCodeChallenge_SetMethod(ref nint proof,int method);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_AuthorizationCodeChallenge_Method(ref nint proof);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationCodeChallenge_SetChallenge(ref nint proof,Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_AuthorizationCodeChallenge_Challenge(ref nint proof,out Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_Authorize(ref nint client,ref nint args,AuthorizationCallback callback,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_AbortAuthorize(ref nint client);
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
            if(activity==0||!Artwork(ref activity))return false;
            Discord_Activity_SetDetails(ref activity,ref text);
            return Discord_Activity_Details(ref activity,out returned)!=0&&returned.Size==text.Size&&returned.Data!=0&&
                Marshal.PtrToStringUTF8(returned.Data,(int)returned.Size)==line;
        }finally{
            if(returned.Data!=0)Discord_Free(returned.Data);
            if(activity!=0)Discord_Activity_Drop(ref activity);
            Marshal.FreeCoTaskMem(text.Data);
        }
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityAssets_Init(ref nint assets);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityAssets_Drop(ref nint assets);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityAssets_SetLargeImage(ref nint assets,ref Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityAssets_SetLargeText(ref nint assets,ref Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetAssets(ref nint activity,ref nint assets);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_ActivityAssets_LargeImage(ref nint assets,out Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_OpenConnectedGamesSettingsInDiscord(ref nint client,Result callback,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityButton_Init(ref nint button);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityButton_Drop(ref nint button);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityButton_SetLabel(ref nint button,Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityButton_SetUrl(ref nint button,Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityButton_Url(ref nint button,out Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityButton_Label(ref nint button,out Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_AddButton(ref nint activity,ref nint button);
    internal const string DownloadUrl="https://irlmmo.nexusworlds.com/";
    internal const string WelcomeText="Get IRLMMO at "+DownloadUrl+" then link Discord. In Discord friends, select me and choose Recover party invite.";
    static bool AddDownload(ref nint activity){
        const string title="Download IRLMMO";
        nint button=0;
        var label=new Buffer{Data=Marshal.StringToCoTaskMemUTF8(title),Size=(nuint)title.Length};
        var url=new Buffer{Data=Marshal.StringToCoTaskMemUTF8(DownloadUrl),Size=(nuint)DownloadUrl.Length};
        Buffer actual=default,caption=default;
        try{
            Discord_ActivityButton_Init(ref button);
            if(button==0)return false;
            Discord_ActivityButton_SetLabel(ref button,label);
            Discord_ActivityButton_SetUrl(ref button,url);
            Discord_ActivityButton_Url(ref button,out actual);
            Discord_ActivityButton_Label(ref button,out caption);
            if(actual.Data==0||actual.Size!=url.Size||Marshal.PtrToStringUTF8(actual.Data,(int)actual.Size)!=DownloadUrl||
                caption.Data==0||caption.Size!=label.Size||Marshal.PtrToStringUTF8(caption.Data,(int)caption.Size)!=title)return false;
            Discord_Activity_AddButton(ref activity,ref button);
            return true;
        }finally{
            if(actual.Data!=0)Discord_Free(actual.Data);
            if(caption.Data!=0)Discord_Free(caption.Data);
            if(button!=0)Discord_ActivityButton_Drop(ref button);
            Marshal.FreeCoTaskMem(url.Data);Marshal.FreeCoTaskMem(label.Data);
        }
    }
    internal static bool Artwork(ref nint activity){
        bool download=AddDownload(ref activity);
        nint assets=0;
        const string key="irlmmo_compass";
        var image=new Buffer{Data=Marshal.StringToCoTaskMemUTF8(key),Size=(nuint)key.Length};
        var name=new Buffer{Data=Marshal.StringToCoTaskMemUTF8("IRLMMO"),Size=6};
        Buffer read=default;
        try{
            Discord_ActivityAssets_Init(ref assets);
            if(assets==0)return false;
            Discord_ActivityAssets_SetLargeImage(ref assets,ref image);
            Discord_ActivityAssets_SetLargeText(ref assets,ref name);
            Discord_Activity_SetAssets(ref activity,ref assets);
            return download&&Discord_ActivityAssets_LargeImage(ref assets,out read)!=0 && read.Data!=0 &&
                Marshal.PtrToStringUTF8(read.Data,(int)read.Size)==key;
        }finally{
            if(read.Data!=0)Discord_Free(read.Data);
            if(assets!=0)Discord_ActivityAssets_Drop(ref assets);
            Marshal.FreeCoTaskMem(image.Data);Marshal.FreeCoTaskMem(name.Data);
        }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void InviteCallback(nint invite,nint tag);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void JoinCallback(Buffer secret,nint tag);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void AcceptCallback(nint result,Buffer secret,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_GetRelationships(ref nint client,out Buffer rows);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_RelationshipHandle_Drop(ref nint row);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern ulong Discord_RelationshipHandle_Id(ref nint row);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_RelationshipHandle_DiscordRelationshipType(ref nint row);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_RelationshipHandle_User(ref nint row,out nint user);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_UserHandle_DisplayName(ref nint user,out Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_UserHandle_Username(ref nint user,out Buffer value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_UserHandle_Status(ref nint user);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_UserHandle_GameActivity(ref nint user,out nint game);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SetActivityJoinCallback(ref nint client,JoinCallback cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SetActivityInviteCreatedCallback(ref nint client,InviteCallback cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SetActivityInviteUpdatedCallback(ref nint client,InviteCallback cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Client_RegisterLaunchCommand(ref nint client,ulong app,Buffer command);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityInvite_Drop(ref nint invite);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityInvite_Clone(out nint copy,ref nint invite);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_ActivityInvite_Type(ref nint invite);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_ActivityInvite_IsValid(ref nint invite);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern ulong Discord_ActivityInvite_SenderId(ref nint invite);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern ulong Discord_ActivityInvite_MessageId(ref nint invite);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern ulong Discord_ActivityInvite_ApplicationId(ref nint invite);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_AcceptActivityInvite(ref nint client,ref nint invite,AcceptCallback cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SendActivityInvite(ref nint client,ulong user,Buffer message,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SendActivityJoinRequestReply(ref nint client,ref nint invite,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SendActivityJoinRequest(ref nint client,ulong id,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_BlockUser(ref nint client,ulong id,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_UnblockUser(ref nint client,ulong id,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_AcceptDiscordFriendRequest(ref nint client,ulong id,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_RejectDiscordFriendRequest(ref nint client,ulong id,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_CancelDiscordFriendRequest(ref nint client,ulong id,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_RemoveDiscordAndGameFriend(ref nint client,ulong id,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SendDiscordFriendRequest(ref nint client,Buffer username,Result cb,nint free,nint tag);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityParty_Init(ref nint h);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityParty_Drop(ref nint h);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetParty(ref nint a,ref nint h);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivitySecrets_Init(ref nint h);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivitySecrets_Drop(ref nint h);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetSecrets(ref nint a,ref nint h);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityParty_SetCurrentSize(ref nint p,int value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityParty_SetMaxSize(ref nint p,int value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityParty_SetPrivacy(ref nint p,int value);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivityParty_SetId(ref nint party,Buffer id);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_ActivitySecrets_SetJoin(ref nint secret,Buffer key);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Activity_SetSupportedPlatforms(ref nint a,int platforms);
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
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_ClientResult_Type(nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_ClientResult_ErrorCode(nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern void Discord_Client_SetSelfMuteAll(ref nint p0, byte p1);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Client_GetSelfMuteAll(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Client_GetSelfDeafAll(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Call_GetSelfMute(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Call_GetSelfDeaf(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern byte Discord_Call_GetPTTActive(ref nint p0);
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_Call_GetAudioMode(ref nint p0);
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
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32),DllImport(Lib, CallingConvention=CallingConvention.Cdecl)] internal static extern int Discord_RelationshipHandle_GameRelationshipType(ref nint p0);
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
