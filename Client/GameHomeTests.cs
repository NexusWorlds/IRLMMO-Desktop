using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckGameHome(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException("Game Home / "+reason);}
        T Find<T>(string id) where T:FrameworkElement=>descendants(root).OfType<T>().Single(x=>Equals(x.Tag,id));
        Button Action(string key)=>Find<Button>("account.do."+key);
        void Press(string tag)=>Find<Button>(tag).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Capture(string name)=>render("smoke-"+name+".png",1440,900);
        var account=JsonNode.Parse("""{"displayName":"Preview","roles":["Player","Owner"],"isPrivileged":true,"currentSessionId":"demo","authenticatorEnabled":true}""")!;
        var roster=JsonNode.Parse("""{"characters":[],"maximumCharacters":3}""")!;
        var previous=assistantSession;
        assistantSession="demo";
        try{
            ShowGameHome(account,roster);Capture("first-adventurer");
            Check(!Action("enter").IsEnabled&&Equals(Action("select").Content,"Create Your Adventurer"),"empty roster");
            roster["characters"]=JsonNode.Parse("""[{"characterId":"one","name":"Ranger","isSelected":true,"currentClassName":"Hunter","level":50},{"characterId":"two","name":"Ash"},{"characterId":"three","name":"Finn"}]""");
            account["selectedCharacterId"]="two";
            ShowGameHome(account,roster);
            Check(!Action("enter").IsEnabled,"mismatched selection");
            account["selectedCharacterId"]="one";
            ShowGameHome(account,roster);Capture("game-home");
            Check(Action("enter").IsEnabled&&!descendants(root).OfType<Button>().Any(b=>Equals(b.Tag,"account.do.staff")),"MFA required for staff layout");
            account["currentSessionMfaSatisfied"]=true;
            ShowGameHome(account,roster);Capture("staff-home");
            Check(!Action("staff").IsEnabled&&Action("enter").IsEnabled,"no staff capability from layout");
            Press("account.do.notes");Capture("desktop-notes");
            var history=descendants(root).OfType<ScrollViewer>().Single(v=>v.Content is StackPanel);
            var body=(StackPanel)history.Content;
            var texts=body.Children.OfType<TextBlock>().Select(t=>t.Text).ToArray();
            var releases=texts.Where(s=>s.StartsWith("Desktop 0.")).Select(s=>Version.Parse(s[8..])).ToArray();
            Check(releases[0]==UpdateCheck.Current && releases.Zip(releases.Skip(1)).All(p=>p.First>p.Second),"installed version first, no duplicates");
            Check(Enumerable.Range(48,UpdateCheck.Current.Build-47).All(n=>releases.Contains(new Version(0,0,n))),"retained Windows release history");
            var form=new WindowForm(catalog,"ui266");
            var installed=form.Part("status").Str("text");
            Check(texts[1]==installed&&texts.Count(t=>t==installed)==1&&
                texts[2]==(WindowsPacks.Active is {} packs?$"Pack revision {packs.Revision}":"Bundled game packs"),"only installed release shows pack information");
            string Note(string version)=>texts[Array.IndexOf(texts,"Desktop "+version)+(version==UpdateCheck.Current.ToString()?3:1)];
            Check(Note("0.0.202").Contains("volume")&&Note("0.0.202").Contains("Discord block"),"Discord voice update appears in patch history");
            Check(Note("0.0.201").Contains("Server 799")&&Note("0.0.201").Contains("Ignore"),"Discord friends update appears in patch history");
            Check(Note("0.0.200").Contains("Server 798")&&Note("0.0.200").Contains("guest"),"Discord quick setup appears in patch history");
            Check(Note("0.0.199").Contains("Invite new player"),"Discord download appears in patch history");
            Check(Note("0.0.198").Contains("Server 796"),"Discord permission review appears in patch notes");
            Check(Note("0.0.197").Contains("Retry in browser"),"Discord approval retry appears in patch notes");
            Check(Note("0.0.196").Contains("desktop SDK"),"Discord desktop sign-in repair appears in patch notes");
            Check(Note("0.0.195").Contains("Ask to Join"),"Discord party update appears in patch notes");
            Check(Note("0.0.194").Contains("Discord Social Experience")&&Note("0.0.193").Contains("Alt+Tab"),"both Discord releases appear in Game Home");
            Check(Note("0.0.191").Contains("wallet")&&Note("0.0.118").Contains("Wanted Board")&&Note("0.0.77").Contains("launcher"),"correct historical summaries");
            history.ScrollToEnd();history.UpdateLayout();
            Check(history.VerticalOffset>0&&texts[^2]=="Desktop 0.0.48","scroll to earliest note");
            ((Button)body.Children[body.Children.Count-1]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(Action("enter").IsEnabled,"notes footer returns home");
            Press("account.do.notes");Press("ui.close");
            Check(Action("enter").IsEnabled,"notes title close returns home");
            Press("account.do.gallery");
            var actor=descendants(root).OfType<GalleryActor>().Single();
            await actor.Prime();Capture("gallery-enemy");
            Check(actor.Drawn,"enemy art");
            var pick=Find<ComboBox>("ui.creature");
            pick.SelectedIndex=Array.FindIndex(actor.Sprites.GalleryEntries,n=>n.Str("visualAssetKey")=="pet.bat");
            var clips=Find<ComboBox>("ui.animation");
            clips.SelectedIndex=clips.Items.IndexOf("Attack");
            Press("ui.facing");Press("ui.replay");
            await actor.Prime();Capture("gallery-pet");
            Check(clips.SelectedIndex>=0&&actor.Right&&actor.Drawn,"pet clip and facing");
            Press("ui.next");Press("ui.previous");Press("ui.close");
            Check(Action("enter").IsEnabled,"gallery returns home");
        }finally{assistantSession=previous;}
    }
}
