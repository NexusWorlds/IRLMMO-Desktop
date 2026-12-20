using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    static JsonNode? SelectedAdventurer(JsonNode roster){
        var rows=roster.Rows("characters");
        return rows.FirstOrDefault(c=>c.Bool("isSelected"))??
            rows.FirstOrDefault(c=>c.Str("characterId")!=""&&c.Str("characterId")==roster.Str("selectedCharacterId"));
    }

    // GameHomeState and GameHomeActivity. A staff layout grants no capabilities.
    // Windows has no mobile elevation key, so require verified desktop MFA and
    // leave the actual console disabled until Windows has its own secure entry.
    void ShowGameHome(JsonNode account,JsonNode roster,string notice=""){
        const string doc="Account.editor.json";
        var selected=SelectedAdventurer(roster);
        ProgressCharacter(selected.Str("characterId"));
        int count=roster.Rows("characters").Count();
        string[] roles=(account.At("roles") as JsonArray??[]).Select(r=>r?.ToString()??"").Where(r=>!string.IsNullOrWhiteSpace(r)).ToArray();
        bool mfa=account.Bool("authenticatorEnabled");
        bool staff=account.Bool("isPrivileged")&&mfa&&account.Bool("currentSessionMfaSatisfied")&&
            assistantSession!=""&&account.Str("currentSessionId")==assistantSession&&
            roles.Any(r=>r.ToLowerInvariant() is "owner" or "administrator" or "moderator" or "support");
        bool enter=selected!=null&&selected.Str("status","active").Equals("active",StringComparison.OrdinalIgnoreCase)&&
            selected.Str("characterId")!=""&&account.Str("selectedCharacterId")==selected.Str("characterId");
        string scene=staff?"Staff home":selected==null?"First adventurer":"Game home";
        var ui=new SharedUi(catalog,doc,"Phone",scene);
        ui.Values["account.welcome"]="Welcome back, "+account.Str("displayName");
        ui.Values["account.hero"]=selected?.Str("name")??"No adventurer selected";
        ui.Values["account.summary"]=selected==null?
            "Create your first adventurer, choose a starting class, and the server will select that character for play.":
            $"{selected.Str("currentClassName",selected.Str("currentClassId"))} • Level {selected.Int("level",1)}\n{count} of {roster.Int("maximumCharacters",3)} character slots used";
        ui.Values["account.security"]=(mfa?"Authenticator enabled":"Password protected")+"    ·    "+(roles.Length==0?"Player":string.Join(", ",roles));
        ui.Values["account.do.select"]=count==0?"Create Your Adventurer":"Choose Adventurer";
        ui.Values["account.version"]=$"Desktop {UpdateCheck.Current}";
        void Back()=>ShowGameHome(account,roster,notice);
        ui.Actions["account.do.enter"]=()=>{
            if(!enter||closing)return;
            character=selected;
            _=EnterWorldAsync(false);
        };
        if(!enter)ui.Disabled.Add("account.do.enter");
        ui.Actions["account.do.select"]=()=>ChooseAdventurer(account,roster);
        ui.Actions["account.do.logout"]=()=>_=ExplicitSignOutAsync();
        ui.Actions["account.do.notes"]=()=>ShowDesktopNotes(Back);
        ui.Actions["account.do.gallery"]=()=>ShowGallery(Back);
        ui.Actions["account.do.security"]=()=>OpenSecurity(account,roster);
        ui.Actions["account.do.customize"]=()=>{if(selected!=null)StartHero(account,roster,selected,true);};
        if(selected==null)ui.Disabled.Add("account.do.customize");
        ui.Actions["account.do.staff"]=()=>{};
        ui.Disabled.Add("account.do.staff");
        ClearView();
        var background=ui.Render("account45",PhoneW,PhoneH);
        background.Width=background.Height=double.NaN;
        root.Children.Add(background);
        var viewport=catalog.Node(doc,"account98")!;
        var height=viewport.Rows("children").Where(n=>n.Str("when","Always")=="Always"||n.Str("when")==scene)
            .Sum(n=>ui.Box(n,PhoneW,PhoneH)?.Bottom??0)+8;
        var page=ui.Render("account98",PhoneW,height);
        foreach(var b in ui.Elements.Values.OfType<Button>().Where(b=>!b.IsEnabled)){
            if(!Equals(b.Tag,"account.do.staff"))continue;
            b.ToolTip="Available on Android. This feature is still being ported to Windows.";
            ToolTipService.SetShowOnDisabled(b,true);
        }
        if(notice.Length>0)page=Stack(Label(notice,13,cream),page);
        MountAccountPage(page);
    }

    void MountAccountPage(FrameworkElement page){
        root.Children.Add(new Viewbox{Child=page,MaxWidth=PhoneW,MaxHeight=PhoneH,
            Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
    }

    void ShowDesktopNotes(Action back){
        const string doc="Windows.editor.json",frame="ui266";
        var ui=new SharedUi(catalog,doc,"Phone",catalog.Node(doc,frame)!.Str("when"));
        var skin=new WindowForm(catalog,frame);
        ui.Actions["ui.close"]=back;
        ui.Factories["ui.list"]=(w,h)=>{
            var list=new StackPanel{Width=w};
            void Release(string version,string text,bool current=false){
                list.Children.Add(skin.Text("section","Desktop "+version));
                if(current){
                    list.Children.Add(skin.Text("status",skin.Part("status").Str("text")));
                    list.Children.Add(skin.Text("change",WindowsPacks.Active is {} packs ? $"Pack revision {packs.Revision}" : "Bundled game packs"));
                }
                list.Children.Add(skin.Text("change",text));
            }
            Release(UpdateCheck.Current.ToString(),"Find dungeons through the Wanted Board. Staff can open World Bosses from the Admin radial menu.",true);
            Release("0.0.117","Accept a staff invitation at sign-in, set up an authenticator or skip until next login.");
            Release("0.0.116","Summon checks your party cards. Test Dungeon entry shows progress and explains blocked attempts.");
            Release("0.0.115","Smoother indoor movement and more precise dungeon clicks. South-facing gates fit their painted doorways.");
            Release("0.0.114","Completed gathers can recover after a disconnect. Return to the same run or tap a node to check the result.");
            Release("0.0.113","Graphical startup checks, verified downloads and server version requirements.");
            Release("0.0.76","Character and account progress, achievement notices and adventure tutorials. Replay lessons in Settings.",false);
            Release("0.0.75","Corrected crafted armor and jewelry icons in the character sheet, inventory and storage.",false);
        Release("0.0.74","Change class with safe retries, cast self support and recover your class companion from the player or pet card.",false);
        Release("0.0.73","Create an adventurer, customize appearance at home or in the world, and manage character deletion from the roster.",false);
        Release("0.0.72","Account & sessions now has Security and Devices tabs, a fixed Back button and a separate history for revoked sessions.",false);
        Release("0.0.71","Account & sessions now supports password changes, device sign-out, authenticator setup and recovery codes.",false);
        Release("0.0.70","Search learned recipes and craft batches at your home anvil, forge, alchemy, tailoring and leatherworking stations.",false);
        Release("0.0.69","Gather herbs with three sickle sweeps or mine ore with three pickaxe strikes. Learn each profession to track its nodes on the radar.",false);
            Release("0.0.68","Session notices explain why you were signed out. Multi-target casts now group scrolling combat results.");
        Release("0.0.67","Smoother event entry and return to movement, steadier enemy positions and a clearer Bone Warden cast warning.");
        Release("0.0.66","Battle the Bone Warden and check your active buffs beneath the self menu. Authorized staff can manage World Buffs under Admin.");
            Release("0.0.65","Follow the green mist to Slime Bloom. Fight the packs, defeat Bloomheart and review your phase rewards.",false);
        Release("0.0.64","Choose normal or leader-scaled procedural dungeons on an updated server. Watch for the False Bloom hold-fire countdown.");
        Release("0.0.63","See class XP, gold and Dungeon Fatigue when you complete a dungeon. Reconnect to see an unread result and return to the world.");
            Release("0.0.62","Engage dungeon enemies and assist allies. Follow the map edge markers to dungeons and nearby events. Select an event for its status.");
            Release("0.0.61","Procedural dungeon walls now follow angled rooms and leave space at doorways and narrow passages.");
            Release("0.0.60","Discover procedural dungeon entrances and check your party at the door. Use System for entrance recovery and leaving.");
            Release("0.0.59","Receive boss alerts in social rooms. Party assistants wait outside and follow in dungeons. Nearby adventurers can show their own assistants.");
            Release("0.0.58","Summon a World Boss with a ritual item or join from the group finder, gather at the shield and fight with your raid.");
            Release("0.0.57","Guild messages of the day appear in chat at login. Assistants and hired mercenaries follow each other in single file.");
            Release("0.0.56","Social updates now explain what happened. Assistants and hired mercenaries follow your path through turns.");
            Release("0.0.55","Party followers spread out indoors and outdoors. Dungeon quest icons, centered loot timers and staff Fight Stats are available.");
            Release("0.0.54","Verified staff can open the Test Dungeon from System. Dungeon recovery now checks your position, gates and party after combat.");
            Release("0.0.53","Dungeon fights now resume in your run. Roll or pass on group loot and see who won.");
            Release("0.0.52","Use the Tavern Wanted Board to find dungeon groups and check world boss recruitment.");
            Release("0.0.51","Menus, prompts and inventory actions now use one softer button sound.");
            Release("0.0.50","Game Home opens after sign-in. Pets accompany you indoors. Clicking a mercenary keeps the Contract menu open.");
            Release("0.0.49","Your pets wander while you rest and follow on their own sides when you move.");
            Release("0.0.48","Cosmetic pets follow on the left and class pets on the right. Assistants and mercenaries follow behind you.");
            list.Children.Add(skin.Action("primary",skin.Part("primary").Str("text"),back));
            return new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        };
        AccountBackground();
        var box=ui.Box(catalog.Node(doc,frame)!,PhoneW,PhoneH)!.Value;
        MountAccountPage(ui.Render(frame,box.Width,box.Height));
    }
}
