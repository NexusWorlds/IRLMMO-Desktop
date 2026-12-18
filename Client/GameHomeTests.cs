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
            Press("account.do.notes");Capture("desktop-notes");Press("ui.close");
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
