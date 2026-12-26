using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private QuestSnapshot? quests;
    private QuestApi? questApi;
    private StackPanel? questBody;
    private Canvas? questTracker;
    private bool questBusy, questStale, questCompletedPage, trackerCollapsed, questLogRenderedBusy;
    private string? questSelectedKey;
    private bool questInstanceSelected;
    private string questMessage = "";
    private DateTime lastQuestRefresh;

    private void StartQuests()
    {
        questBody = null; questBusy = false; questStale = false; questSelectedKey = null; questInstanceSelected=false; questCompletedPage = false; trackerCollapsed = false; questMessage = "";
        quests = preview ? new QuestSnapshot(DemoData.For("Quests")) : null;
        questApi = preview ? null : new QuestApi(api!, character.Str("characterId"));
        lastQuestRefresh = DateTime.MinValue;
        LayoutHud(); RenderTracker();
        if (!preview) _ = RefreshQuestsAsync();
    }
    private async Task RefreshQuestsAsync(bool force = false)
    {
        if (preview || questBusy || questApi == null || worldLifetime == null || (!force && DateTime.UtcNow - lastQuestRefresh < TimeSpan.FromSeconds(20))) return;
        var generation = worldGeneration;
        var ct = worldLifetime.Token;
        questBusy = true; lastQuestRefresh = DateTime.UtcNow;
        var oldSignature = quests?.Signature; var oldStale = questStale;
        if (quests == null) RenderQuestLog();
        try
        {
            var result = await questApi.ReadAsync(ct);
            if (generation != worldGeneration) return;
            quests = result; questStale = false;
            gathering?.ObjectivesChanged(result);
            if (oldStale || questLogRenderedBusy && questMessage == "Refreshing quests. Please try again in a moment.") questMessage = "";
        }
        catch (Exception ex) when (generation == worldGeneration)
        { questStale = true; questMessage = AccountError(ex, "Quest refresh failed"); }
        catch (Exception) when (generation != worldGeneration) { }
        finally
        {
            if (generation == worldGeneration)
            {
                questBusy = false;
                if (force || quests == null || oldSignature != quests.Signature || oldStale != questStale || questLogRenderedBusy)
                { RenderTracker(); RenderQuestLog(); }
            }
        }
    }
    private async Task PerformQuestActionAsync(string key, bool? track)
    {
        if (questBusy) { questMessage = "Refreshing quests. Please try again in a moment."; RenderQuestLog(); return; }
        if (questStale || quests == null || worldLifetime == null) return;
        var objective = quests.All.FirstOrDefault(q => QuestSnapshot.Key(q) == key);
        if (objective == null || (track.HasValue ? !quests.CanToggle(objective) : !QuestSnapshot.Claimable(objective))) return;
        if (preview)
        {
            if (track.HasValue) { quests = quests.PreviewTrack(key, track.Value); RenderTracker(); RenderQuestLog(); }
            return;
        }
        var generation = worldGeneration; var ct = worldLifetime.Token;
        questBusy = true; questMessage = track.HasValue ? "Updating quest tracking…" : "Claiming reward from the server…";
        RenderQuestLog();
        string? confirmedClaim = null;
        try
        {
            if (questApi == null) return;
            if (track.HasValue)
            {
                var result = await questApi.TrackAsync(key, track.Value, ct);
                if (generation != worldGeneration) return;
                quests = result; questMessage = "";
            }
            else
            {
                // Never assume an award or repeat a claim automatically. Refresh authoritative state afterwards.
                var message = await questApi.ClaimAsync(key, ct);
                if (generation != worldGeneration) return;
                confirmedClaim = message; questMessage = message;
                _ = RefreshAfterRewardAsync(generation, ct);
                var result = await questApi.ReadAsync(ct);
                if (generation != worldGeneration) return;
                quests = result;
            }
            questStale = false;
        }
        catch (Exception ex) when (generation == worldGeneration)
        { questStale = true; questMessage = (confirmedClaim != null ? confirmedClaim + " " + AccountError(ex, "Quest refresh failed") : AccountError(ex, track.HasValue ? "Tracking update failed" : "Claim could not be confirmed")) + " Refresh the log before retrying."; }
        catch (Exception) when (generation != worldGeneration) { }
        finally
        {
            if (generation == worldGeneration)
            { questBusy = false; lastQuestRefresh = DateTime.UtcNow; RenderTracker(); RenderQuestLog(); }
        }
    }
    private async Task RefreshAfterRewardAsync(int generation, CancellationToken ct)
    {
        var fight=combatProgress;var before=sheet;
        try
        {
            var result = await api!.GetAsync("/api/game/character-sheet", ct);
            if (generation != worldGeneration || sheet!=before || combatProgress!=fight || CombatOwnsInput || gameplayBusy) return;
            if (!result.At("character").Str("characterId",MyCharacterId).Equals(MyCharacterId,StringComparison.OrdinalIgnoreCase))return;
            sheet = result; RefreshPlayerHud();
            foreach (var name in new[] { "Character", "Inventory" })
                if (panels.TryGetValue(name, out var frame) && panelHosts.TryGetValue(name, out var body))
                { body.Children.Clear(); _ = PopulatePanelAsync(name, body, frame); }
        }
        catch { /* The accepted reward remains authoritative; other windows can be reopened to refresh. */ }
    }
    private void OpenQuestLog(StackPanel body)
    {
        questBody = body; questSelectedKey = null; questInstanceSelected=false; questCompletedPage = false;
        RenderQuestLog();
        if (!preview && quests == null) _ = RefreshQuestsAsync(true);
    }
    private void RenderQuestLog()
    {
        if(questBody==null||!panels.ContainsKey("Quests"))return;
        questLogRenderedBusy=questBusy;
        var instance=run?.Journal;
        var selected=questInstanceSelected
            ?instance!=null&&QuestSnapshot.Key(instance)==questSelectedKey?instance:null
            :quests?.All.FirstOrDefault(q=>QuestSnapshot.Key(q)==questSelectedKey);
        if(questInstanceSelected&&selected==null){questInstanceSelected=false;questSelectedKey=null;}
        if(selected!=null){RenderQuestDetail(run?.Project(selected)??selected);return;}
        var ui=PanelUi("Quests");ui.Actions["quest.exit"]=()=>ClosePanel("Quests");ui.Actions["quest.tab.0"]=()=>{questCompletedPage=false;RenderQuestLog();};ui.Actions["quest.tab.1"]=()=>{questCompletedPage=true;RenderQuestLog();};ui.Selected.Add(questCompletedPage?"quest.tab.1":"quest.tab.0");
        ui.Values["quest.caption"]=questMessage.Length>0?questMessage:questCompletedPage?"Completed":$"Track {quests?.Tracked.Count??0}/{quests?.MaximumTracked??0}";
        var rows=quests?.Page(questCompletedPage).ToArray()??[];
        if(instance!=null&&QuestSnapshot.IsOpen(instance)!=questCompletedPage)rows=[..rows,instance];
        ui.Factories["questList"]=(w,h)=>{
            var stack=new StackPanel();var doc=PanelDocument("Quests");
            if(questStale||quests==null){stack.Children.Add(Button(questBusy?"Loading quests…":"Refresh quests",()=>_=RefreshQuestsAsync(true)));}
            if(rows.Length==0&&quests!=null){var empty=PanelUi("Quests");empty.Values["quest.empty"]=questCompletedPage?"No completed quests.":"No active quests.";stack.Children.Add(empty.Render("emptyBody",w,60));}
            for(int i=0;i<rows.Length;i++){
                var q=rows[i];var key=QuestSnapshot.Key(q);var ix=Math.Min(i,11);var local=PanelUi("Quests");var row=catalog.Node(doc,"questRow"+ix)!;local.Values[$"quest.open.{ix}"]=q.Str("title",key);local.Actions[$"quest.open.{ix}"]=()=>{questSelectedKey=key;questInstanceSelected=q==instance;RenderQuestLog();};
                if(q!=instance&&QuestSnapshot.Trackable(q)){var tracked=q.Bool("isTracked");var check=new CheckBox{IsChecked=tracked,IsEnabled=!questBusy&&!questStale&&quests!.CanToggle(q),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,ToolTip=tracked?"Stop tracking":"Track quest",Tag=$"quest.track.{ix}"};System.Windows.Automation.AutomationProperties.SetName(check,"Track "+q.Str("title"));check.Click+=(_,_)=>{check.IsChecked=tracked;_=PerformQuestActionAsync(key,!tracked);};local.Controls[$"quest.track.{ix}"]=check;}else local.Hidden.Add($"quest.track.{ix}");
                if(q==instance||!QuestSnapshot.Trackable(q)){
                    row=row.DeepClone();
                    var title=row.Rows("children").Single(c=>c.Str("binding")==$"quest.open.{ix}");
                    title["w"]=-title.Num("x")-12;
                }
                var r=local.Build(row,w,row.Num("h",56));r.Margin=new Thickness(0,row.Num("y",6),0,0);stack.Children.Add(r);
            }
            return new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};};
        ShowSharedPanel("Quests",ui);
        if(!questCompletedPage&&quests?.Page(false).Any()==true)ModalLesson("Quests","quest_log","first_journal");
    }
    private void RenderQuestDetail(JsonNode q)
    {
        var ui=PanelUi("Quests");ui.Actions["quest.back"]=()=>{questSelectedKey=null;questInstanceSelected=false;RenderQuestLog();};ui.Values["quest.title"]=q.Str("title");ui.Values["quest.status"]=QuestSnapshot.Status(q);ui.Values["quest.story"]=q.Str("description");ui.Values["quest.progress"]=QuestSnapshot.Progress(q);ui.Values["quest.people"]=QuestSnapshot.People(q);ui.Values["quest.rewards"]=QuestSnapshot.Rewards(q);
        foreach(var (id,binding) in new[]{("storyBody","quest.story"),("progressBody","quest.progress"),("peopleBody","quest.people"),("rewardsBody","quest.rewards")}){var n=catalog.Node(PanelDocument("Quests"),id)!;var t=SharedUi.Text(n,ui.Values[binding]);t.Measure(new Size(PanelBox("Quests").Width-44,double.PositiveInfinity));ui.Heights[id]=Math.Max(n.Num("h"),t.DesiredSize.Height+12);}
        if(q==run?.Journal)ui.Hidden.Add("questAction");
        else if(q.Bool("canTurnIn"))ui.Values["quest.action"]="Ready to turn in to NPC";
        else if(QuestSnapshot.Claimable(q)){var b=Button(preview?"Claim (unavailable in preview)":"Claim reward",()=>_=PerformQuestActionAsync(QuestSnapshot.Key(q),null));b.IsEnabled=!preview&&!questBusy&&!questStale;ui.Controls["quest.action"]=b;}
        else ui.Hidden.Add("questAction");ShowSharedPanel("Quests",ui,"questDetail");
    }
    private void RenderTracker()
    {
        if (questTracker == null) return;
        var surface = questTracker; surface.Children.Clear();
        surface.Visibility=run?.Map.Expanded==true?Visibility.Hidden:Visibility.Visible;
        var dungeonRows=run?.Tracked(quests).ToArray()??[];
        var tracked=dungeonRows.Length>0?dungeonRows:quests?.Tracked.ToArray()??[];
        var width = Math.Max(1, surface.ActualWidth); var height = Math.Max(1, surface.ActualHeight);
        var design = catalog.Node("WorldHud.editor.json", "hud_tracking");
        var caption = quests == null ? "Quests · loading" : $"Tracked {quests.Tracked.Count}/{quests.MaximumTracked}";
        if (questStale) caption = "Quests · unavailable";
        if(dungeonRows.Length>0)caption=$"Dungeon quests · {tracked.Length}";
        if(pinnedGoals.Length>0)caption+="  ★ "+pinnedGoals.Length;
        var button = Button(caption + (trackerCollapsed ? "  ▾" : "  ▴"), () => { trackerCollapsed = !trackerCollapsed; LayoutHud(); RenderTracker(); });
        button.Margin = new Thickness(0); button.Padding = new Thickness(1); button.FontSize = design.Num("font", 12); button.Background = Brushes.Transparent; button.BorderThickness = new Thickness(0);
        Place(button, design, surface, width, height);
        if (trackerCollapsed) return;
        var listDesign = catalog.Node("WorldHud.editor.json", "hud_questList");
        var list = new StackPanel();
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Place(scroll, listDesign, surface, width, height);
        if (tracked.Length > 0)
        {
            for (var i = 0; i < tracked.Length; i++)
            {
                var q = tracked[i]; var key = QuestSnapshot.Key(q); var index = Math.Min(i, 4);
                var row = catalog.Node("WorldHud.editor.json", "hud_quest_" + index);
                var n = catalog.Node("WorldHud.editor.json", "hud_questName_" + index);
                var d = catalog.Node("WorldHud.editor.json", "hud_questDetail_" + index);
                var title = Label(q.Str("title", key), n.Num("font", 13), UiCatalog.Brush(n, "ink", "#FFE099"), true); title.TextTrimming = TextTrimming.CharacterEllipsis; title.TextWrapping = TextWrapping.NoWrap;
                var guidance=dungeonRows.Length>0&&q.Bool("canTurnIn")?"Return to quest giver":QuestSnapshot.Progress(q);
                var detail = Label(guidance, d.Num("font", 11), UiCatalog.Brush(d, "ink", "#FFF4DE")); detail.TextTrimming = TextTrimming.CharacterEllipsis; detail.TextWrapping = TextWrapping.NoWrap;
                var open = Button("", () => { if (!panels.ContainsKey("Quests")) OpenPanel("Quests"); if (panels.TryGetValue("Quests", out var frame)) BringFront(frame); questSelectedKey = key; questInstanceSelected=q==run?.Journal; RenderQuestLog(); });
                open.Content = Stack(title, detail); open.HorizontalContentAlignment = HorizontalAlignment.Stretch; open.Padding = new Thickness(6, 3, 3, 3); open.Margin = new Thickness(0, 1, 0, 1); open.Background = UiCatalog.Brush(row, "fill", "#332C23"); open.BorderBrush = UiCatalog.Brush(row, "stroke", "#806039"); open.MinHeight = Math.Max(32, row.Num("h", 45)); open.ToolTip = q.Str("title") + "\n" + QuestSnapshot.Progress(q);
                list.Children.Add(open);
            }
        }
        else if(pinnedGoals.Length==0)list.Children.Add(Button(quests == null ? "Open quest log" : "Track quests in log", () => { if (!panels.ContainsKey("Quests")) OpenPanel("Quests"); else BringFront(panels["Quests"]); }));
        foreach(var goal in pinnedGoals){
            var row=catalog.Node("WorldHud.editor.json","hud_quest_4");
            var title=catalog.Node("WorldHud.editor.json","hud_questName_4");
            var detail=catalog.Node("WorldHud.editor.json","hud_questDetail_4");
            var pin=Button("",()=>BrowseGoal(goal.Str("key")));
            pin.Content=Stack(Label("★ "+goal.Str("name"),title.Num("font",13),UiCatalog.Brush(title,"ink","#FFE099"),true),
                Label(LifetimeProgress.Caption(goal),detail.Num("font",11),UiCatalog.Brush(detail,"ink","#FFF4DE")));
            pin.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            pin.Padding=new Thickness(6,3,3,3);pin.Margin=new Thickness(0,1,0,1);
            pin.Background=UiCatalog.Brush(row,"fill","#332C23");pin.BorderBrush=UiCatalog.Brush(row,"stroke","#806039");
            pin.MinHeight=Math.Max(32,row.Num("h",45));list.Children.Add(pin);
        }
    }
    private static void Place(FrameworkElement element, JsonNode? node, Canvas canvas, double width, double height)
    {
        var bounds = UiCatalog.Bounds(node, width, height);
        element.Width = Math.Max(0, bounds.Width); element.Height = Math.Max(0, bounds.Height); Canvas.SetLeft(element, bounds.X); Canvas.SetTop(element, bounds.Y); canvas.Children.Add(element);
    }
}
