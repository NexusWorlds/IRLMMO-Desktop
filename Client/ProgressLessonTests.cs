using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckProgressLessons(Action<string,int,int> render){
        if(!preview)throw new InvalidOperationException("Fixture only");
        static void Verify(bool ok,string name){if(!ok)throw new InvalidOperationException("Progress and lessons / "+name);}
        void Capture(string name)=>render("smoke-"+name+".png",1440,900);
        void Click(DependencyObject scope,string tag){
            LayoutMerc();
            var button=MercButtons(scope).FirstOrDefault(b=>Equals(b.Tag,"ui."+tag)&&b.IsEnabled)
                ??throw new InvalidOperationException("Button missing "+tag);
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        var previous=api;
        var dir=Directory.CreateTempSubdirectory("irlmmo-guide-");
        var posts=new List<(string Path,JsonNode Body)>();
        using var mock=MockMerc((path,body)=>{posts.Add((path,body));return new JsonObject();});
        try{
            await mock.LoginAsync("fixture@example.invalid","fixture");api=mock;
            await SendPlayed(Task.CompletedTask,mock,mock.SessionId,"preview",191);
            Verify(posts.Select(p=>p.Body.Int("elapsedSeconds")).SequenceEqual([90,90,11])&&
                posts.All(p=>p.Path==LifetimeProgress.Path+"/time-played"&&p.Body.Str("expectedCharacterId")=="preview")&&
                posts.Select(p=>p.Body.Str("clientOperationId")).Distinct().Count()==3,"time chunks");
            var data=JsonNode.Parse("""
            {"characterId":"preview","characterName":"Morgan","userId":"user","refreshedAt":"2026-12-11T18:00:00Z",
             "characterStatistics":[
                {"key":"gold","name":"Gold collected","category":"Adventure","value":13725,"unit":"gold","description":"Gold collected from quests and encounters.","displayOrder":2},
                {"key":"time","name":"Time played","category":"Adventure","value":93720,"unit":"seconds","description":"Time spent playing this adventurer.","displayOrder":1}],
             "accountStatistics":[{"key":"a","name":"Experience earned","value":12456,"unit":"experience","description":"Across all adventurers."}],
             "characterAchievements":[
               {"key":"trail","iconKey":"inventory.adamantium.fragment","name":"Trailblazer","category":"Exploration","currentValue":23,"targetValue":50,"progressPermille":460,"description":"Visit 50 different places."},
               {"key":"h","name":"SECRET","category":"SECRET","description":"SECRET","isVisible":false,"displayOrder":3},
               {"key":"first","name":"First steps","category":"Exploration","isCompleted":true,"completedAt":"2026-12-10T18:00:00Z","description":"Visit your first village.","displayOrder":1}],
             "accountAchievements":[{"key":"one","name":"One for all","isCompleted":true,"isVisible":false,"description":"Finish your first adventure."},{"key":"explore","name":"Explorer","currentValue":1,"targetValue":4,"progressPermille":250,"description":"Explore four regions."},{"key":"secret","name":"SECRET","isVisible":false}],
             "pendingAchievementUnlocks":[{"key":"first","scopeType":"character","name":"First steps","definitionVersion":2,"description":"Visit your first village."},
               {"key":"first","scopeType":"character","name":"First steps","definitionVersion":2}]}
            """)!;
            Verify(LifetimeProgress.Value(data.Rows("characterStatistics").Last())=="1d 2h 2m","duration");
            Verify(!ProgressOwner(data),"stale account rejected");
            SyncAwards(data);UpdateSocialNotice();LayoutMerc();
            Verify(achievements.Count==1&&displayedNotice?.Layout=="ui509","duplicate award");
            Capture("progress-unlock");Click(socialPopup!,"primary");
            SyncAwards(data);
            Verify(achievements.Count==0&&posts.Count==4&&posts.Last().Path.EndsWith("/first/acknowledge")&&
                posts.Last().Body.Int("definitionVersion")==2&&posts.Last().Body.Str("scopeType")=="character","view once");
            var host=panelHosts["Progress"];
            DrawProgress(JsonNode.Parse("""{"refreshedAt":"2026-12-11T18:00:00Z"}"""));Capture("progress-empty");Click(host,"accountStats");Capture("progress-account-empty");
            Click(host,"adventures");Capture("adventure-journal-empty");
            Verify(readingJournal,"open empty journal from account");
            Click(host,"characterStats");
            var tales=data.DeepClone();
            tales["adventureJournal"]=JsonNode.Parse("""
            [{"id":"b","book":"Frozen Toy Factory","order":2,"title":"The letter","source":"Frostpeak Approach  ·  Courier’s letter","passage":"If the bell rings twice, come down. If it rings three times, leave the sack and run. I never asked what to do if it rang all night."},
             {"id":"a","book":"Frozen Toy Factory","order":1,"title":"The mountain road","source":"Frostpeak Approach  ·  Trail marker","passage":"Last stop for the mail sleigh. Beyond this post, every wish travels on foot."},
             {"id":"a","passage":"Duplicate"},{"passage":"Invalid"},
             {"id":"c","book":"Forest","order":1,"title":"The trail","source":"Scout","passage":"A hoofprint in the ash."}]
            """);
            DrawProgress(tales);Click(host,"adventures");Capture("adventure-journal");
            var pages=TutorialParts(host).OfType<TextBlock>().Select(t=>t.Text).ToList();
            Verify(pages.IndexOf("1  ·  The mountain road")>=0&&pages.IndexOf("2  ·  The letter")>pages.IndexOf("1  ·  The mountain road")&&
                pages.Contains("A hoofprint in the ash.")&&!pages.Contains("Duplicate")&&!pages.Contains("Invalid")&&
                pages.Count(x=>x=="Frozen Toy Factory")==1,"ordered, scoped journal cards");
            Click(host,"accountStats");Verify(accountProgress&&!readingJournal,"return to account");
            Click(host,"adventures");Click(host,"refresh");Verify(readingJournal,"retain journal on refresh");
            DrawProgress(tales);Click(host,"characterStats");Verify(!accountProgress&&!readingJournal,"return to character");
            DrawProgress(data);Capture("progress-character");
            var labels=TutorialParts(host).OfType<TextBlock>().Select(x=>x.Text).ToArray();
            Verify(!labels.Any(s=>s.Contains("SECRET"))&&labels.Contains("Hidden achievement")&&labels.Contains("1 of 2 achievements completed")&&
                labels.Contains("23 / 50")&&labels.Contains("13,725 Gold"),"masking and row values");
            TutorialParts(host).OfType<ScrollViewer>().First().ScrollToEnd();Capture("progress-awards");
            Click(host,"events");Capture("journal-empty");Click(host,"back");
            var archive=data.DeepClone();
            foreach(var (key,title,value) in new[]{("spirit","Spirit • Bell keeper",521),("pieces","Decorations",5),("gifts","Gifts",3),("goal","Community",97),("rank","Final rank",2),("guild","Final guild rank",1)})
                archive["characterStatistics"]!.AsArray().Add(new JsonObject{["key"]="event.winter.2026.live."+key,["name"]=title,["category"]="Event Journal • The Frostlight Festival 2026",["value"]=value});
            DrawProgress(archive);Click(host,"events");Capture("journal");
            Verify(TutorialParts(host).OfType<TextBlock>().Any(t=>t.Text.Contains("Final rank #2")),"archived ranks");
            Click(host,"back");DrawProgress(data);
            Click(host,"accountStats");Capture("progress-account");
            Verify(accountProgress&&TutorialParts(host).OfType<TextBlock>().Any(t=>t.Text=="12,456 XP"),"scope");
            TutorialParts(host).OfType<ScrollViewer>().First().ScrollToEnd();Capture("progress-account-awards");
            Click(host,"about");Capture("progress-about");Click(host,"back");Click(host,"refresh");
            DrawProgress(null,"Loading progress");Capture("progress-loading");
            DrawProgress(null,"Offline progress","Connection lost. Check your connection and try again.");Capture("progress-offline");Click(host,"retry");
            DrawProgress(null,"Error progress","Could not load progress.");Capture("progress-error");Click(host,"close");
            data["pendingAchievementUnlocks"]=JsonNode.Parse("""[{"key":"two","scopeType":"account","name":"Second","definitionVersion":1}]""");
            SyncAwards(data);UpdateSocialNotice();Click(socialPopup!,"dismiss");
            Verify(posts.Count==5&&posts.Last().Body.Str("scopeType")=="account"&&!panels.ContainsKey("Progress"),"dismiss");
            history=new LessonHistory(dir.FullName);history.Select("preview");
            var lessons=catalog.Document("Tutorials.json").Rows("tutorials").Where(x=>x.Str("screen")!="combat_training").ToArray();
            Verify(lessons.Length==13&&lessons.Sum(x=>TutorialBook.ReadPages(x).Count())==75&&
                lessons.All(l=>Book.Lessons(l.Str("screen"),[l.Str("event")]).Any()),"all milestones");
            Verify(Milestones(JsonNode.Parse("""{"classes":[{},{"level":4}],"currentClass":{"unspentProgressionPoints":1}}"""),true)
                .SequenceEqual(["first_login","first_quest","first_level","first_talent","first_class_unlock"]),"milestone priority");
            void Start()=>OfferLesson("world",["first_login"],null,()=>true);
            Start();LayoutMerc();Click(coach!,"next");LayoutMerc();
            foreach(var avatar in TutorialParts(coach).OfType<AnimatedAvatar>())await avatar.PrimeAsync();
            Capture("lesson-avatar");coachEscape!();Start();Verify(coach==null,"interrupt suppresses only visit");
            history.Select("preview");Start();
            for(int i=0;i<7;i++)Click(coach!,"next");
            LayoutMerc();positionCoach!();
            foreach(var portrait in TutorialParts(coach).OfType<AnimatedAvatar>())await portrait.PrimeAsync();
            Capture("lesson-action");Click(coach!,"options");
            history=new LessonHistory(dir.FullName);history.Select("other");Verify(history.Eligible("onboarding_first_login"),"per adventurer");
            history.Select("preview");Verify(!history.Eligible("onboarding_first_login"),"skip persisted");
            OpenPanel("Settings");Capture("lesson-settings");Click(panelHosts["Settings"],"tutorialReset");
            Capture("lesson-reset");Click(tradePrompt!,"negative");Verify(!history.Eligible("onboarding_first_login"),"cancel reset");
            Click(panelHosts["Settings"],"tutorialReset");Click(tradePrompt!,"positive");Verify(history.Eligible("onboarding_first_login"),"reset");
            OpenPanel("Quests");LayoutMerc();
            var journal=panelHosts["Quests"];
            OfferLesson("quest_log",["first_journal"],journal,()=>true);
            Verify(LiveBounds(LessonTarget(journal,"quest_active"))!=null,"journal tab");
            LayoutMerc();foreach(var portrait in TutorialParts(coach).OfType<AnimatedAvatar>())await portrait.PrimeAsync();
            Capture("lesson-journal");
            for(int i=0;i<4;i++)Click(coach!,"next");
            Verify(coach==null&&!history.Eligible("onboarding_first_journal"),"finish");
            ClosePanel("Quests");
        }finally{
            HideCoach();lessonValid=null;history=null;api=previous;achievements.Clear();acknowledgedAwards.Clear();
            ClearSocialNotice();dir.Delete(true);
        }
    }
}
