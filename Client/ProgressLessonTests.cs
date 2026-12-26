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
            var goals=data.DeepClone();
            goals["achievementShelf"]=JsonNode.Parse("""
            {"characterId":"preview","selected":"Lightbringer","pins":["trail","first","h"],
              "titles":[{"key":"first","name":"Lightbringer"},{"key":"winter","name":"Winter Forager"}],"revision":4}
            """);
            goals["characterAchievements"]![2]!["description"]="Visit your first village. · Title: Lightbringer";
            goals["accountAchievements"]![1]!["scopeType"]="account";
            goals["accountAchievements"]![1]!["category"]="Village";
            Verify(AchievementBook.Pins(goals).Single().Str("key")=="trail","only live visible pins");
            Verify(AchievementBook.Visible(goals).Count()==4,"no secret goals");
            pinnedGoals=AchievementBook.Pins(goals);RenderTracker();
            ResetBook();bookScope="";DrawBook(goals);Capture("achievement-home");
            Click(host,"shortcut");Verify(bookFocus=="trail","shortcut opens goal");Click(host,"goBack");
            Click(host,"group");Capture("achievement-list");
            Verify(bookGroup=="Exploration","first category");
            Click(host,"goal");Capture("achievement-detail");
            Verify(bookFocus=="trail","open exact achievement");
            Click(host,"goBack");Click(host,"goBack");
            Click(host,"realm");Verify(bookScope=="account","account filter");
            Click(host,"allOwners");Click(host,"filter");Capture("achievement-filter");
            Click(host,"goBack");LayoutMerc();
            TutorialParts(host).OfType<TextBox>().Single().Text="lightBRINGER";
            Click(host,"find");Capture("achievement-search");
            Click(host,"goal");Verify(bookFocus=="first","search by title");Capture("achievement-earned");
            goals["achievementShelf"]!["selected"]="";
            DrawBook(goals);Capture("achievement-equip");
            Click(host,"goBack");Click(host,"reset");Click(host,"numbers");Capture("achievement-stats");
            Click(host,"stories");
            Click(host,"events");Click(host,"returnBook");Click(host,"stories");Click(host,"returnBook");
            ResetBook(titles:true);DrawBook(goals);Capture("achievement-titles");
            Click(host,"discover");Verify(bookFilter=="Title rewards","title discovery");
            ResetBook(titles:true);DrawBook(data);Capture("achievement-legacy");
            var linked=goals.DeepClone();
            linked["characterAchievements"]=JsonNode.Parse("""
            [{"key":"seasoned","name":"Seasoned Adventurer","category":"Combat","description":"Earn any three of these four achievements.",
              "targetValue":3,"currentValue":2,"progressPermille":666,"prize":"Title · The Seasoned","titleReward":"The Seasoned","needed":3,
              "linked":[{"key":"veteran"},{"key":"help"},{"key":"gather"},{"key":"make"}]},
             {"key":"veteran","name":"Wilds Veteran","isCompleted":true},
             {"key":"gather","name":"Resourceful","isCompleted":true},
             {"key":"help","name":"Helping Hand","category":"Quests","currentValue":8,"targetValue":10,"progressPermille":800,"description":"Complete and claim 10 quests."},
             {"key":"make","name":"Practiced Maker","category":"Crafting","currentValue":6,"targetValue":10},
             {"key":"forge","name":"From Field to Forge","category":"Crafting","description":"Earn both gathering and crafting milestones.",
              "prize":"5 × Copper Ingot","delivery":"Sent to your Mail.","isCompleted":true,"needed":2,
              "linked":[{"key":"veteran"},{"key":"gather"}]},
             {"key":"custom","currentValue":210,"targetValue":1000,"progressPermille":210,"category":"Combat","name":"Together","description":"Complete both goals.","prize":"100 gold",
              "needed":1,"gates":[{"key":"gather"}],"linked":[{"key":"help"}],"parts":[{"text":"Enemies Defeated · 42 / 100"}]}]
            """);
            ResetBook("seasoned");bookQuery="seasoned";DrawBook(linked);Capture("achievement-linked");
            Click(host,"linkedGoal");Verify(bookFocus=="help","jump to first unfinished child");
            Click(host,"goBack");Verify(bookFocus=="seasoned"&&bookQuery=="seasoned","return to original linked goal");
            ResetBook("forge");DrawBook(linked);Capture("achievement-mailed");
            Verify(AchievementBook.Match(linked["characterAchievements"]![5]!,"","copper","With rewards"),"item search");
            ResetBook("custom");DrawBook(linked);Capture("achievement-mixed");
            Click(host,"linkedGoal");Verify(bookFocus=="gather","gate links");
            Verify(LifetimeProgress.Caption(linked["characterAchievements"]!.AsArray().Last()!)=="21%","mixed criteria use percentage");
            var adventures=goals.DeepClone();
            adventures["accountAchievements"]=new JsonArray();
            adventures["characterAchievements"]=JsonNode.Parse("""
            [{"key":"first","name":"Into the Depths","category":"Dungeons","description":"Complete a dungeon.","displayOrder":1,"isCompleted":true},
             {"key":"ten","name":"Return to the Depths","category":"Dungeons","description":"Complete 10 dungeons.","displayOrder":2,"progressPermille":300,"currentValue":3,"targetValue":10},
             {"key":"ally","name":"A Reliable Ally","category":"Dungeons","description":"Clear 10 dungeons with another contributing player.","displayOrder":3,"progressPermille":700,"currentValue":7,"targetValue":10,"prize":"Title · Stalwart Ally"},
             {"key":"secret","name":"Hidden","category":"Dungeons","isVisible":false,"progressPermille":990}]
            """);
            ResetBook();bookScope="";DrawBook(adventures);Click(host,"group");Capture("achievement-dungeons");
            Verify(bookGroup=="Dungeons & Raids","dungeon grouping");
            Click(host,"goal");Verify(bookFocus=="ally","closest unfinished first");
            Click(host,"goBack");Verify(bookGroup=="Dungeons & Raids","preserve dungeon group");
            pinnedGoals=[];RenderTracker();ResetBook();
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
