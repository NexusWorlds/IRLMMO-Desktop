using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    LessonHistory? history;
    long nextLesson;
    Func<bool>? lessonValid;
    bool lessonUnavailable;
    void BeginLessons(){
        EndLesson();
        if(preview||layoutPreferences==null){history=null;return;}
        history??=new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IRLMMO.Desktop","Tutorials"));
        history.Select(MyCharacterId);
        nextLesson=Environment.TickCount64+1200;
    }
    void EndLesson(){
        if(lessonValid!=null)coachEscape?.Invoke();
        lessonValid=null;
    }
    static IEnumerable<string> Milestones(JsonNode? data,bool quest){
        yield return "first_login";
        if(quest)yield return "first_quest";
        var current=data.At("currentClass");
        if(data.Rows("classes").Any(c=>c.Int("level")>1)||current.Int("level")>1)yield return "first_level";
        if(current.Int("unspentProgressionPoints")>0)yield return "first_talent";
        if(data.Rows("classes").Skip(1).Any())yield return "first_class_unlock";
    }
    bool LessonsBlocked=>map==null||map.Spectral||worldLifetime==null||changingRoom||changingFloor||sessionOverlay!=null||
        CombatOwnsInput||tradePrompt!=null||lanternDialog!=null||heroFlow!=null||socialPopup!=null||recovery.Notice!=null||
        levelUp?.Pending==true||hudMenu!=null||gameplayBusy||npcBusy;
    void LessonTick(){
        if(lessonValid!=null){
            if(LessonsBlocked||!lessonValid())EndLesson();
            else positionCoach?.Invoke();
            return;
        }
        if(preview||history==null||!IsActive||coach!=null||lessonUnavailable||Environment.TickCount64<nextLesson)return;
        nextLesson=Environment.TickCount64+1000;
        if(LessonsBlocked||TextInputFocused||panels.Count>0||run!=null||procedural!=null||tether!=null)return;
        if(indoor is {Cottage:true,Owner:true} home){
            bool edit=home.Editing;
            OfferLesson("house",[edit?"first_edit":"first_house"],null,()=>panels.Count==0&&home==indoor&&edit==home.Editing);
        }else if(indoor==null&&sheet!=null&&sheet.Str("characterId",MyCharacterId)==MyCharacterId)
            OfferLesson("world",Milestones(sheet,quests?.All.Count>0),null,()=>panels.Count==0&&indoor==null&&run==null&&tether==null);
    }
    void ModalLesson(string name,string screen,string trigger){
        if(preview||history==null||lessonUnavailable||!panelHosts.TryGetValue(name,out var host))return;
        var frame=host.Children.OfType<FrameworkElement>().FirstOrDefault();
        bool Current()=>panelHosts.GetValueOrDefault(name)==host&&host.Children.Contains(frame!)&&
            panels.Values.MaxBy(Panel.GetZIndex)==panels[name];
        Dispatcher.InvokeAsync(()=>{
            if(frame!=null&&IsActive&&!LessonsBlocked&&Current())OfferLesson(screen,[trigger],frame,Current);
        },System.Windows.Threading.DispatcherPriority.Loaded);
    }
    void OfferLesson(string screen,IEnumerable<string> triggers,FrameworkElement? source,Func<bool> current){
        if(history==null||coach!=null)return;
        JsonNode? lesson;
        try{lesson=Book.Lessons(screen,triggers).FirstOrDefault(l=>history.Eligible(l.Str("id")));}
        catch(Exception ex)when(ex is IOException or System.Text.Json.JsonException or InvalidDataException){
            lessonUnavailable=true;ShowInteractionNotice("Could not read adventure tutorials. "+ex.Message);return;
        }
        if(lesson==null)return;
        string id=lesson.Str("id");
        var pages=TutorialBook.ReadPages(lesson).ToArray();
        int index=0;
        void Finish(bool complete){
            HideCoach();lessonValid=null;
            if(!complete)history.Interrupt(id);
            else if(!history.Complete(id))ShowInteractionNotice("Tutorial progress could not be saved on this device.");
            nextLesson=Environment.TickCount64+1000;
        }
        void Advance(){
            if(!current()){Finish(false);return;}
            if(index==pages.Length){Finish(true);return;}
            var page=pages[index++];
            var (title,body,target)=DesktopPage(page);
            var label=LifetimeProgress.FieldText(page,"button",index==pages.Length?"Finish":"Next");
            FrameworkElement? element=LessonTarget(source,target);
            if(source!=null)element?.BringIntoView();
            ShowCoach(page,$"{title}  \u2022  {index}/{pages.Length}",body,label,Advance,()=>Finish(true),()=>Finish(false),
                ()=>LessonBounds(source,target,element));
        }
        lessonValid=current;Advance();
    }
    void ResetLessons(){
        TradeQuestion("resetAdventure_ui1299",()=>{
            if(history?.Reset()!=true){ShowInteractionNotice("Could not reset tutorials on this device.");return;}
            nextLesson=Environment.TickCount64+1000;ClosePanel("Settings");
        },doc:CoachDoc);
    }
    Rect? LessonBounds(FrameworkElement? source,string target,FrameworkElement? cached){
        if(target=="world_avatar"&&map!=null){
            var pt=map.TranslatePoint(map.PlayerEffectPoint,root);
            var box=new Rect(pt.X-46,pt.Y-62,92,124);box.Intersect(new Rect(root.RenderSize));
            return box.IsEmpty?null:box;
        }
        return LiveBounds(cached!=null&&root.IsAncestorOf(cached)?cached:LessonTarget(source,target));
    }
    FrameworkElement? LessonTarget(FrameworkElement? source,string key){
        FrameworkElement? Tagged(DependencyObject? scope,string tag)=>TutorialParts(scope).FirstOrDefault(e=>Equals(e.Tag,tag));
        if(source==null)return key switch{
            "world_bar"=>hudBar,"world_status"=>playerHud,"world_portrait"=>TutorialParts(playerHud).OfType<AnimatedAvatar>().FirstOrDefault(),
            "world_radar"=>radar,"world_mail"=>mailIndicator is {Visibility:Visibility.Visible}?mailIndicator:null,"world_tracker" when quests?.Tracked.Count>0=>questTracker,
            "world_zoom"=>hudElements.FirstOrDefault(p=>p.Value=="hud_zoom").Key,
            "house_location"=>Tagged(hudBar,"hud.location"),"house_bag"=>Tagged(hudBar,"hud.inventory"),
            "world_character" or "world_inventory" or "world_objective" or "world_social" or "world_location" or "world_system"=>Tagged(hudBar,"hud."+key[6..]),
            _=>null};
        if(key=="class_switch")return TutorialParts(source).OfType<Button>().FirstOrDefault(b=>Equals(b.Tag,"ui.switch")&&b.IsEnabled);
        if(key=="quest_track")return TutorialParts(source).OfType<CheckBox>().FirstOrDefault(b=>b.IsEnabled);
        if(key=="quest_row")return TutorialParts(source).FirstOrDefault(e=>e.Tag is string s&&s.StartsWith("quest.open."));
        var tag=key switch{
            "quest_active"=>"quest.tab.0","quest_completed"=>"quest.tab.1",
            "skills_points"=>"skill.points","skills_tree"=>"skill.tree.0","skills_node"=>"skill.node.0","skills_reset"=>"skill.reset",
            "skills_tabs"=>"skill.tab.1","skills_bar"=>"skill.bar.0","skills_ability"=>"skill.ability.0",
            "class_status"=>"ui.current","class_current"=>"ui.activeClass","storage_status"=>"ui.stored","storage_expansion"=>"ui.chests",
            "storage_vault"=>"ui.vault","storage_bag"=>"ui.bag","mail_header"=>"ui.heading",
            "mail_tabs" or "mail_message" or "mail_compose"=>key,_=>""};
        return tag==""?null:Tagged(source,tag);
    }
    static (string Title,string Body,string Target) DesktopPage(JsonNode page){
        string title=LifetimeProgress.FieldText(page,"title","Adventure guide");
        string body=page.Str("text").Replace("Tap ","Click ").Replace("tap ","click ").Replace("pinch the map","scroll the mouse wheel");
        return title switch{
            "Location controls" when body.Contains("anchor")=>(title,"Open Location to center the map or use nearby services. Inside a building this button shows actions for that space, including how to leave.","world_location"),
            "Movement: GPS"=>("Walking on Windows","Use W, A, S and D or the arrow keys to walk. Release them to stop. Desktop movement is virtual. You don't need GPS and you won't earn offline walking XP here.","world_avatar"),
            "Movement: joystick"=>("Moving diagonally","Hold two directions together to walk diagonally. If the chat box has focus, finish your message before using the movement keys.","world_avatar"),
            "Switching back to GPS"=>("Look ahead","Right-drag to pan and scroll to zoom. Panning moves the camera while your adventurer stays in place. Press Home to center the view again.","world_zoom"),
            "Joystick anchor"=>("Finding your way back","Location opens the commands for your current area. Use Center on the outdoor map if you've panned away from your adventurer.","world_location"),
            "Radar orientation"=>("Reading the radar","The Windows radar keeps north at the top. Look for nearby markers, then move closer on the main map to interact.","world_radar"),
            "Mail notifications"=>("Checking your mail","Visit the mailbox at your home to read messages and claim attachments, returned items and Gold. The mailbox lesson will show you where to look.","none"),
            "Walking indoors" when body.Contains("joystick")=>(title,body.Replace("Drag the joystick","Use WASD or the arrow keys").Replace("release to stop","release the keys to stop"),"none"),
            _=>(title,body,page.Str("target"))};
    }
}
