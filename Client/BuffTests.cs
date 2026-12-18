using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckBuffs(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool pass,string why){if(!pass)throw new InvalidOperationException("World buffs / "+why);}
        Check(preview,"offline only");
        string owner=MyCharacterId;
        var old=api;var saved=assistantAccess;var prior=assistantSession;var oldNotice=interactionNotice;
        var time=DateTimeOffset.Parse("2026-12-17T08:00:00Z");
        bool enabled=false,denied=false,failed=false,noRows=false;
        int read=0,me=0;long revision=15;
        var changes=new List<JsonNode>();
        var gate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var save=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        object Alpha(bool active)=>new{id="alpha_madness",name="Alpha Madness",summary="200% EXP",enabled=active,revision,
            description="Double class EXP from quests and enemy kills, and profession EXP from crafting and gathering."};
        object other=new{id="future",name="New buff",summary="Faster travel",description="A second server-defined effect.",enabled=false,revision=23};
        var permission=JsonNode.Parse("""{"currentSessionId":"staff","authenticatorEnabled":true,"currentSessionMfaSatisfied":true,"gameAccess":{"canManageWorldBuffs":true}}""")!;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=async req=>{
            string path=req.RequestUri!.AbsolutePath;
            if(path=="/api/auth/login")return SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"staff"}""");
            if(path=="/api/auth/me"){me++;return SelfTest.Json(permission.ToJsonString());}
            Check(path=="/admin/world-buffs","unexpected request "+path);
            if(req.Method==HttpMethod.Post){
                var change=JsonNode.Parse(await req.Content!.ReadAsStringAsync())!;
                changes.Add(change);
                await save.Task;
                if(!denied){enabled=change.Bool("enabled");revision++;}
            }else{read++;await gate.Task;}
            if(denied||failed)return new HttpResponseMessage(HttpStatusCode.Conflict){Content=new StringContent("{}")};
            return SelfTest.Json(JsonSerializer.Serialize(new{buffs=noRows?Array.Empty<object>():new[]{Alpha(enabled),other}}));
        }},"offline-staff");
        await client.LoginAsync("fixture@example.invalid","fixture");
        void Capture(string name){LayoutMerc();render("smoke-buffs-"+name+".png",1440,900);}
        void Click(string tag){LayoutMerc();MercButtons(tradePrompt!).Single(b=>Equals(b.Tag,"ui."+tag))
            .RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
        CheckBox Box(string id){LayoutMerc();return descendants(tradePrompt!).OfType<CheckBox>().Single(b=>Equals(b.Tag,id));}
        void Tap(CheckBox b,bool on){b.IsChecked=on;b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
        object Personal(string id,double strength,int seconds)=>new{effectDefinitionId=id,strength,
            startedAt=time.AddMinutes(-1),expiresAt=time.AddSeconds(seconds)};
        JsonNode Data(bool active)=>JsonSerializer.SerializeToNode(new{characterId=owner,serverTimeUtc=time,
            activeEffects=new[]{Personal("priest_blessing_resolve",.06,3660),Personal("consumable_offensive_elixir",4,3599),
                Personal("consumable_fortitude_elixir",2,45),Personal("expired",1,-2)},worldBuffs=new[]{Alpha(active),Alpha(active),other}})!;
        try{
            api=client;assistantAccess=default;assistantSession="staff";
            OpenWorldBuffs();Check(buffDialog==null&&read==0,"unprivileged access");
            BindEffects(Data(true));
            playerHud!.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
                Environment.TickCount,System.Windows.Input.MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent});
            Check(tradePrompt is ContractRing,"player card opens self menu");
            Capture("self");
            Check(effects.Length==4&&effects.Last().Text=="Alpha Madness \u00b7 200% EXP"&&
                descendants(playerHud!).OfType<Image>().Count(i=>i.Width==15&&i.Source!=null)==3,"portrait and duplicate removal");
            var badges=descendants(tradePrompt!).OfType<CombatCooldownOverlay>().Select(b=>b.Badge).ToArray();
            Check(badges.SequenceEqual(["45s","59m","1h"]),"ordered timers "+string.Join(",",badges));
            Check(descendants(tradePrompt!).OfType<Image>().All(i=>i.Source!=null),"buff art");
            TickEffects(time.AddSeconds(46).ToUnixTimeMilliseconds(),true);LayoutMerc();
            Check(effects.Length==3&&descendants(tradePrompt!).OfType<CombatCooldownOverlay>().Count()==2,"expiry");
            CloseTradePrompt();
            var only=Data(true);only["activeEffects"]=new JsonArray();BindEffects(only);SelfActions();Capture("global");
            Check(!descendants(tradePrompt!).OfType<CombatCooldownOverlay>().Any(),"permanent effect");
            CloseTradePrompt();
            BindEffects(Data(false));Check(effects.Length==3,"disabled global leaves elixirs alone");
            var grant=AssistantAccess.From(permission,"staff");
            Check(grant.Buffs&&grant.Any&&!grant.Summon&&!grant.Reports&&!AssistantAccess.From(permission,"old").Buffs,"independent staff access");
            var all=new AssistantAccess(true,true,true,true);
            Check(all.Actions(null,owner,false).Any(a=>a.Id=="world_buffs"&&a.Enabled),"full access");
            assistantAccess=all;ShowAssistantActions();Capture("full");CloseTradePrompt();
            assistantAccess=grant;
            SelfActions();LayoutMerc();((ContractRing)tradePrompt!).Activate(1);await permissionRequest;
            Check(me==1&&tradePrompt is ContractRing,"session refresh");Capture("admin");
            ((ContractRing)tradePrompt!).Activate(0);
            var dialog=buffDialog!;
            Capture("loading");
            Check(!MercButtons(tradePrompt!).Single(b=>Equals(b.Tag,"ui.neutral")).IsEnabled,"refresh disabled during load");
            gate.SetResult(true);await dialog.Pending;
            Check(read==1&&Box("alpha_madness").IsChecked==false&&Box("future").IsChecked==false,"server rows");
            Capture("off");
            var stale=Box("alpha_madness");Tap(stale,true);Capture("saving");
            save.SetResult(true);await dialog.Pending;
            Check(changes.Count==1&&changes[0].AsObject().Count==3&&changes[0].Long("revision")==15&&
                changes[0].Str("id")=="alpha_madness"&&changes[0].Bool("enabled")&&Box("alpha_madness").IsChecked==true,"revisioned save");
            Capture("on");Tap(stale,false);Check(changes.Count==1,"obsolete control ignored");
            denied=true;Tap(Box("alpha_madness"),false);await dialog.Pending;Capture("conflict");
            Check(changes.Count==2&&changes.Last().Long("revision")==16&&!changes.Last().Bool("enabled")&&enabled,"failed write");
            denied=false;Click("neutral");await dialog.Pending;Check(Box("alpha_madness").IsChecked==true,"read saved state");
            Tap(Box("alpha_madness"),false);await dialog.Pending;
            Check(!enabled&&Box("alpha_madness").IsChecked==false&&changes.Count==3,"disable");
            failed=true;Click("neutral");await dialog.Pending;Capture("error");
            failed=false;noRows=true;Click("neutral");await dialog.Pending;Capture("empty");
            Click("positive");Check(tradePrompt==null&&buffDialog==null,"Done");
            permission["gameAccess"]!["canManageWorldBuffs"]=false;
            SelfActions();LayoutMerc();((ContractRing)tradePrompt!).Activate(1);await permissionRequest;
            Check(me==2&&!assistantAccess.Buffs&&tradePrompt==null,"permission revoked before opening");
        }finally{
            gate.TrySetResult(true);save.TrySetResult(true);CloseTradePrompt();api=old;assistantAccess=saved;assistantSession=prior;
            effects=[];effectNext=0;interactionNotice=oldNotice;RefreshPlayerHud();RefreshStatus();
        }
    }
}
