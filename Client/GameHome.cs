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

    static (Version Version,string Text) ParseNote(string line){
        var parts=line.Split('|',2);
        if(parts.Length!=2||!Version.TryParse(parts[0],out var version)||string.IsNullOrWhiteSpace(parts[1]))
            throw new System.IO.InvalidDataException("Invalid Desktop patch note: "+line);
        return (version,parts[1]);
    }

    void ShowDesktopNotes(Action back){
        const string doc="Windows.editor.json",frame="ui266";
        var ui=new SharedUi(catalog,doc,"Phone",catalog.Node(doc,frame)!.Str("when"));
        var skin=new WindowForm(catalog,frame);
        ui.Actions["ui.close"]=back;
        ui.Factories["ui.list"]=(w,h)=>{
            var list=new StackPanel{Width=w};
            using var notes=new System.IO.StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("DesktopPatchNotes.txt")!);
            while(notes.ReadLine() is {} line){
                var (version,text)=ParseNote(line);
                list.Children.Add(skin.Text("section","Desktop "+version));
                if(version==UpdateCheck.Current){
                    list.Children.Add(skin.Text("status",skin.Part("status").Str("text")));
                    list.Children.Add(skin.Text("change",WindowsPacks.Active is {} packs ? $"Pack revision {packs.Revision}" : "Bundled game packs"));
                }
                list.Children.Add(skin.Text("change",text));
            }
            list.Children.Add(skin.Action("primary",skin.Part("primary").Str("text"),back));
            return new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
        };
        AccountBackground();
        var box=ui.Box(catalog.Node(doc,frame)!,PhoneW,PhoneH)!.Value;
        MountAccountPage(ui.Render(frame,box.Width,box.Height));
    }
}
