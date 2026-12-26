using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow : Window
{
    private readonly WindowsPacks.Resource<UiCatalog> catalogs = UiCatalog.ForLogin();
    private UiCatalog catalog => catalogs.Value;
    private readonly ClientSettings settings = ClientSettings.Load();
    private readonly Grid root = new();
    private GameApi? api;
    private Canvas? hud, floating;
    private WorldMap? map;
    private SeasonLayer? seasons;
    private RadarView? radar;
    private Movement? movement;
    private WorldConnection? world;
    private CancellationTokenSource? worldLifetime;
    private readonly DispatcherTimer movementTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly HashSet<Key> held = [];
    private readonly Dictionary<string, Border> panels = new();
    private readonly Dictionary<string, Point> positions;
    private readonly LayoutPreferences? layoutPreferences;
    private readonly Dictionary<FrameworkElement, string> hudElements = new();
    private TextBlock? mapStatus;
    private JsonNode? character, sheet;
    private GeoPoint lastSent;
    private GeoPoint? lastBossPresence;
    private DateTime lastHeartbeat, lastActors, lastVillageRoster;
    private TimeSpan? lastMovementFrame;
    private DateTime lastRadarDraw;
    private int worldGeneration;
    private bool sending, refreshingActors, preview, moved, fullScreen, presenceHealthy;
    private string? acceptedCell, actorRequestCell;
    private GameAudio audio;
    private LevelUpNotice? levelUp;
    private bool closing;
    private string updateStatus = "";
    private readonly Brush gold = new SolidColorBrush(Color.FromRgb(217,171,97));
    private readonly Brush muted = new SolidColorBrush(Color.FromRgb(184,177,158));
    private readonly Brush cream = new SolidColorBrush(Color.FromRgb(244,231,205));
    public MainWindow() : this(null, true) { }
    internal MainWindow(GameApi? testApi, bool persistLayout = false, ICredentialStore? testCredentials = null)
    {
        api = testApi;
        credentialStore = testCredentials;
        if (persistLayout && credentialStore == null && Uri.TryCreate(settings.ApiBaseUrl, UriKind.Absolute, out var origin) && origin.Scheme == Uri.UriSchemeHttps)
            credentialStore = new WindowsCredentialStore(origin);
        audio = new GameAudio(persistLayout);
        layoutPreferences = persistLayout ? LayoutPreferences.Default : null;
        positions = layoutPreferences?.Load() ?? new();
        Title = $"IRLMMO Desktop - Alpha {UpdateCheck.Current}";
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/IRLMMO.ico"));
        Width = 1280; Height = 850; MinWidth = 850; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; WindowState = WindowState.Maximized;
        frame.Children.Add(root);
        Content = frame;
        if(persistLayout){StartSessionWatch();SetupProgress();}
        PreviewMouseDown+=(_,e)=>{if(sessionOverlay==null&&hudMenu!=null&&!hudMenu.IsMouseOver&&hudBar?.IsMouseOver!=true){CloseHudMenu();e.Handled=true;}};
        PreviewKeyDown += KeyDownHandler; PreviewKeyUp += (_, e) => {held.Remove(e.Key);if(e.Key==Key.V)SetVoice("release");};
        Activated += (_, _) => audio.Active(true);
        Deactivated += (_, _) => OnGameFocusLost();
        Closed += (_, _) => audio.Dispose();
        movementTimer.Tick += (_, _) => Tick();
        Closing += async (_, e) =>
        {
            if (closing) return;
            e.Cancel = true; closing = true; appLifetime.Cancel();sessionTimer.Stop();
            progressTimer.Stop();FlushTime();
            try { await ExitWorldAsync(); await reportingTime; if (api != null) await api.LogoutAsync(); } catch { }
            finally
            {
                api?.Dispose();
                // Offline startup may finish cleanup synchronously. Let Closing unwind first.
                if (!Dispatcher.HasShutdownStarted) _ = Dispatcher.BeginInvoke(new Action(Close));
            }
        };
    }
    private static TextBlock Label(string text, double size = 14, Brush? color = null, bool bold = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        if (color != null) t.Foreground = color;
        if (bold) t.FontWeight = FontWeights.SemiBold;
        return t;
    }
    private static Button Button(string text, Action action, bool primary = false)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 4, 0, 4), MinHeight = 32 };
        if (primary) { b.Background = WebsiteTheme.Fill(Color.FromRgb(215,158,69)); b.Foreground = Brushes.Black; b.FontWeight = FontWeights.SemiBold; }
        b.Click += (_, _) => action(); return b;
    }
    private static StackPanel Stack(params UIElement[] children)
    {
        var s = new StackPanel(); foreach (var child in children) s.Children.Add(child); return s;
    }
    private Border Card(JsonNode? design, UIElement child, double padding = 18)
    {
        return new Border { Child = child, Padding = new Thickness(padding), Background = UiCatalog.Brush(design, "fill", "#F4211D18"),
            BorderBrush = UiCatalog.Brush(design, "stroke", "#BE8F43"), BorderThickness = new Thickness(Math.Max(1, design.Num("line", 1))),
            CornerRadius = new CornerRadius(Math.Clamp(design.Num("radius", 9), 0, 24)) };
    }
    private void ClearView()
    {
        root.Children.Clear(); hudElements.Clear();partyVoices.Clear(); panels.Clear(); panelHosts.Clear(); panelData.Clear(); hudBar=null; hudMenu=null; floating = null; hud = null; questBody = null; questTracker = null; playerHud = null;
        Background = WebsiteTheme.Fill(Color.FromRgb(19,26,32));
    }
    private void AccountBackground()
    {
        ClearView();
        if (catalog.Image("Account.editor.json", "valley") is { } img)
            root.Children.Add(new Image { Source = img, Stretch = Stretch.UniformToFill });
        root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x48,0,0,0)) });
    }
    private StackPanel CenteredAccount(string title)
    {
        AccountBackground();
        var s = new StackPanel { Width = 420, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(16, 24, 16, 24) };
        var logo = catalog.Image("Account.editor.json", "compass");
        if (logo != null) s.Children.Add(new Image { Source = logo, Height = 115, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 14) });
        else s.Children.Add(new TextBlock { Text = "IRLMMO", FontSize = 42, Foreground = gold, FontFamily = new FontFamily("Georgia"), HorizontalAlignment = HorizontalAlignment.Center });
        var inner = Stack(Label(title, 24, cream, true)); inner.Children[0].SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 13));
        s.Children.Add(Card(catalog.Node("Account.editor.json", "account9"), inner, 24));
        var scroll = new ScrollViewer { Content = s, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalAlignment = VerticalAlignment.Center };
        root.Children.Add(scroll); return inner;
    }
    public async Task StartAsync(bool offlinePreview)
    {
        if (offlinePreview) { await EnterWorldAsync(true); return; }
        await RunUpdater();
    }
    private void Field(StackPanel s, string name, FrameworkElement control)
    {
        s.Children.Add(new TextBlock { Text = name, FontSize = 13, Foreground = muted, Margin = new Thickness(0, 8, 0, 4) });
        s.Children.Add(control);
    }
    private string AccountError(Exception ex, string stage) => ex switch
    {
        HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } =>
            $"{stage}: Windows could not resolve {api?.BaseUri.Host}. Check your internet/DNS and the game server address, then try again.",
        HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } =>
            $"{stage}: the secure connection to {api?.BaseUri.Host} failed. Check the server certificate and Windows date/time.",
        HttpRequestException => $"{stage}: could not connect to {api?.BaseUri.Host}. Check your connection and try again.",
        OperationCanceledException => $"{stage}: the connection timed out. Please try again.",
        ApiException { HasServerMessage: false, Status: System.Net.HttpStatusCode.Unauthorized } when stage == "Sign in failed" =>
            "Sign-in was declined. Check your email and password and try again. (HTTP 401)",
        ApiException { HasServerMessage: false, Status: System.Net.HttpStatusCode.TooManyRequests } =>
            "Too many attempts. Wait a few minutes before trying again. (HTTP 429)",
        ApiException { HasServerMessage: false } e => $"{stage}. {e.Message}",
        ApiException e => $"{stage}: {e.Message} (HTTP {(int)e.Status}{(string.IsNullOrWhiteSpace(e.Code) ? "" : $", {e.Code}")})",
        _ => $"{stage}: {ex.Message}"
    };
    private void ShowAccountRequest(string mode)
    {
        var s = CenteredAccount(mode);
        var email = new TextBox(); var name = new TextBox();
        var password = new PasswordField(catalog.Node("Account.editor.json", "account14"), "Password");
        var confirm = new PasswordField(catalog.Node("Account.editor.json", "account15"), "Confirm password");
        if (mode == "Create account") Field(s, "Display name", name);
        Field(s, "Email address", email);
        if (mode == "Create account") { Field(s, "Password (12–128 characters)", password); Field(s, "Confirm password", confirm); }
        var status = Label("", 13, muted);
        var submit = Button(mode == "Create account" ? "Create account" : "Send email", () => { }, true);
        submit.Click += async (_, _) =>
        {
            submit.IsEnabled = false;
            try
            {
                if (mode == "Create account" && (password.Password != confirm.Password || password.Password.Length is < 12 or > 128))
                    throw new InvalidOperationException("Passwords must match and be 12–128 characters.");
                var path = mode == "Create account" ? "/api/auth/register" : mode == "Lost password" ? "/api/auth/password/forgot" : "/api/auth/confirm-email/resend";
                object data = mode == "Create account" ? new { email = email.Text.Trim(), displayName = name.Text.Trim(), password = password.Password } : new { email = email.Text.Trim() };
                var result = await api!.SendAsync(HttpMethod.Post, path, data, false);
                password.Clear(); confirm.Clear(); status.Text = result.Str("message", "Request accepted. Check your email.");
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally { submit.IsEnabled = true; }
        };
        var back = Button("Back to sign in", ShowLogin); s.Children.Add(submit); s.Children.Add(back); s.Children.Add(status); var bindings=new Dictionary<string,FrameworkElement>{["account.field.email"]=email,["account.do.back"]=back}; if(mode=="Create account"){bindings["account.field.name"]=name;bindings["account.field.newPassword"]=password;bindings["account.field.confirmation"]=confirm;bindings["account.do.register"]=submit;}else {bindings[mode=="Lost password"?"account.do.reset":"account.do.resend"]=submit;submit.Content=mode=="Lost password"?"Send reset link":"Resend confirmation";} RenderAccount(mode,s,bindings,null,status);
    }
    private async Task ShowGameHomeAsync(RememberedCredentials? remember = null, CancellationToken ct = default,bool choose=false,bool afterLogin=false)
    {
        var account = await api!.GetAsync("/api/auth/me", ct);
        if (!account.Bool("emailConfirmed")) { api.ClearSession(); throw new InvalidOperationException("Confirm your email before entering the game."); }
        if(afterLogin&&account.At("staffInvitation") is {} invite&&invite.Str("id")!=""){
            ct.ThrowIfCancellationRequested();
            if(closing)return;
            security=new AccountSecurity(this,api,account,new JsonObject());
            security.Invitation(invite,remember);
            return;
        }
        var roster = await api.GetAsync("/api/game/characters", ct);
        ct.ThrowIfCancellationRequested();
        if (closing) return;
        if(!api.IsOfflineFixture&&api.SignedIn&&api.UserId!=""&&roster.Str("userId",api.UserId)==api.UserId)
            new HeroDeletion(api).Reconcile(roster);
        assistantSession=api.SessionId;assistantAccess=AssistantAccess.From(account,api.SessionId);
        var rememberWarning = "";
        if (remember != null)
        {
            try { credentialStore?.Save(remember); }
            catch (Exception)
            {
                var forgetWarning = ForgetSavedSignIn();
                rememberWarning = "Signed in, but Windows could not save this sign-in. " + forgetWarning;
            }
        }
        if(choose)ChooseAdventurer(account,roster);
        else ShowGameHome(account,roster,rememberWarning);
    }
    private void ChooseAdventurer(JsonNode account,JsonNode roster,string notice="")
    {
        void Back()=>ShowGameHome(account,roster);
        bool selecting=false;
        var status = Label(notice, 13, muted);
        var entries = new List<(JsonNode Character,Button Select)>();
        foreach (var ch in roster.Rows("characters").Where(c => c.Str("status", "active").Equals("active", StringComparison.OrdinalIgnoreCase)))
        {
            var entry = Button(ch.Str("name"),()=>{});
            entry.Click += async (_, _) =>
            {
                if(selecting)return;
                selecting=true;root.IsEnabled=false;
                try
                {
                    var id = ch.Str("characterId");
                    if(id==""||api==null)return;
                    if(account.Str("selectedCharacterId")!=id||SelectedAdventurer(roster)!=ch)
                        await api.PostAsync($"/api/game/characters/{Uri.EscapeDataString(id)}/select");
                    await ShowGameHomeAsync(null,appLifetime.Token);
                }
                catch (Exception ex) { status.Text = ex.Message; }
                finally { selecting=false;root.IsEnabled=true; }
            };
            entries.Add((ch,entry));
        }
        RenderRoster(roster,account,entries,status,Back);
    }
    private async Task EnterWorldAsync(bool local,JsonNode? instance=null,DungeonRun? dungeon=null,JsonNode? initialParty=null)
    {
        var carry=!local&&!preview&&map?.OwnerId==MyCharacterId;
        var companion=carry?map?.ActiveCompanion:null;
        var classPet=carry?map?.ActiveClassPet:null;
        await ExitWorldAsync();
        preview = local;tavernUnlocked=local; worldGeneration++; var generation = worldGeneration;
        worldLifetime = new CancellationTokenSource();
        var ct = worldLifetime.Token;
        var initialMovement = new Movement(new GeoPoint(48.4284, -123.3656),local?double.PositiveInfinity:OutdoorPosition.RadiusMeters);
        if(dungeon!=null){run=dungeon;instance=dungeon.Instance;partyState=initialParty;}
        else if (preview)
        {
            api?.ClearSession();
            character = JsonNode.Parse("""{"characterId":"preview","name":"Preview adventurer","currentClassName":"Warrior","level":12}""");
            sheet = DemoData.Character;
        }
        else
        {
            var c = character ?? throw new InvalidOperationException("Select an adventurer first.");
            var loading = CenteredAccount("Entering the world"); loading.Children.Add(Label("Connecting to your character and joystick anchor…", 14, muted));
            try
            {
                sheet = await api!.GetAsync("/api/game/character-sheet", ct);
                ReconcileSwitch(sheet);
                var status = sheet.At("character").Str("status");
                if (status is "in_combat" or "encounter_locked") { if(await RecoverCombatOnLoginAsync(ct)) return; throw new InvalidOperationException("The server has not published the active encounter session yet. Reconnect shortly."); }
                var homeResponse=await api.GetAsync("/api/game/home",ct);
                var home=homeResponse.At("home");
                tavernUnlocked=home.Bool("tavernUnlocked");
                instance??=home.At("activeInstance");
                if(instance!=null){
                    if(instance.Str("characterId")!=c.Str("characterId"))
                        throw new InvalidOperationException("Leave this instance on Android before entering the desktop world.");
                    _=new IndoorMovement(instance);
                }else{
                    world=new WorldConnection(api,c.Str("characterId"));
                    initialMovement=await world.EnterAsync(ct,homeResponse);
                }
            }
            catch (Exception ex)
            {
                await ExitWorldAsync();
                loading.Children.Add(Label(ex.Message, 14, muted));
                loading.Children.Add(Button("Back to game home", async () => { try { await ShowGameHomeAsync(); } catch { ShowLogin(); } }));
                loading.Children.Add(SignOutButton());
                return;
            }
        }
        if (generation != worldGeneration || ct.IsCancellationRequested) return;
        movement = initialMovement;
        nextVitalsRead=0;lastSent = movement.Position; lastHeartbeat = DateTime.MinValue; lastActors = lastVillageRoster = DateTime.MinValue; moved = true; presenceHealthy = false; refreshingActors=false; acceptedCell=actorRequestCell=null;
        BuildWorld();
        if(!preview){
            map!.ActiveCompanion=companion;
            map.ActiveClassPet=classPet;
            map.ApplyPetSheet(sheet);
        }
        if(instance!=null){BuildRoom(instance);if(initialParty!=null)RenderPartyHud();}
        else{
            if(world?.ResumedVillage is {} resumed)BindVillage(resumed);
            await map!.PrimeAsync();
            if(!local&&!ct.IsCancellationRequested&&!VillageMode)await ReadTether();
        }
        if(generation!=worldGeneration||ct.IsCancellationRequested)return;
        if(!local&&instance==null&&api!=null&&map!=null){
            procedural=new(this,api,MyCharacterId,ct,new DungeonHint(api.BaseUri,MyCharacterId));
            map.SelectEntrance=procedural.Select;
            fieldEvents=new(this,api,map,MyCharacterId,ct);
            map.SelectEvent=fieldEvents.Select;
            map.BoneArrival=at=>{
                if(CombatOwnsInput||InRoom||InProcedural||AtBoss)return;
                worldFeedback?.Show("CASTING_ORBIT",at,false,"6D548F");
                worldFeedback?.Show("BUFF_RISING",at,false,"B7ACCC",delay:90);
            };
            procedural.Connect();
        }
        lastMovementFrame=null;
        CompositionTarget.Rendering+=MovementFrame;
        movementTimer.Start();
    }
    private void BuildWorld()
    {
        if(!preview)ProgressCharacter(MyCharacterId);
        awardDue=Environment.TickCount64+2500;BeginLessons();
        audio.Music(InProcedural?"music_necropolis":"music_reborn");
        ClearView();
        if(!preview){
            WorldLight.Load();
            _=WorldLight.Enter(api,MyCharacterId,worldLifetime?.Token??default);
        }
        map = new WorldMap(catalog, preview) { Plates=new NameplateDirectory(MyCharacterId,preview?null:api,worldLifetime?.Token??default), OwnerId=MyCharacterId, Nameplate = character.Str("name", "Adventurer"), Position = movement!.Position, Appearance = preview ? SpineAvatar.PreviewAppearance : SpineAvatar.SheetAppearance(sheet,character) };
        ResetFieldActions();
        map.PetClicked=OpenPetCommands;
        map.HudObstacles=MarkerObstacles;
        if (preview) map.Actors = [new("Training instructor", movement.Origin.Offset(10, 12), "npc", "preview-npc", System.Text.Json.Nodes.JsonNode.Parse("""{"hairStyle":7,"topStyle":9,"beardStyle":2,"gearRightStyle":6}"""), true,Npc:new("Instructor","A resident training new adventurers.",24,true,true,"quest")), new("Training target", movement.Origin.Offset(-25, 75), "creature", "preview-target", VisualAssetKey:"enemy.bear.grizzly",Creature:new(true,24,"",false))];
        if(preview)
        {
            var other=movement.Origin.Offset(-10,24);var nearby=new NearbyPlayers("preview");
            var demoPlayer=new JsonObject{["characterId"]="preview-visitor",["displayName"]="Fellow adventurer",["guildTag"]="AI",["level"]=12,["latitude"]=other.Latitude,["longitude"]=other.Longitude,["appearanceVersion"]="preview-a",["equipmentVisualVersion"]="preview-e",["sequence"]=1,["activeCompanion"]=new JsonObject{["characterCompanionId"]="preview-dog",["displayName"]="Pug",["visualAssetKey"]="pet.pug"}};
            nearby.Accept("PlayerAppeared",new JsonObject{["player"]=demoPlayer},movement.Origin,Environment.TickCount64);
            var request=nearby.BeginVisualRequests(Environment.TickCount64,1).Single();
            nearby.CompleteVisual(request,new JsonObject{["characterId"]=request.CharacterId,["appearanceVersion"]=request.AppearanceVersion,["equipmentVisualVersion"]=request.EquipmentVersion,["effectiveAppearance"]=JsonNode.Parse("""{"hairStyle":11,"topStyle":8,"helmetStyle":3,"gearRightStyle":6}""")},Environment.TickCount64);
            map.Nearby=nearby;map.ActiveCompanion=new("preview-companion","Mini Bramble","pet.titan.mini_bramble",false);
            
            var villageOrigin=movement.Origin.Offset(70,-90);
            var village=JsonNode.Parse("""{"villageId":"preview-village","status":"planned","revealState":"revealed","roadBearingDegrees":90,"roadSide":"right","roadCorridorJson":"[[-1600,-200],[1600,-200],[1600,200],[-1600,200]]","movementPolygonJson":"[[-1700,-300],[1700,-300],[1700,1900],[-1700,1900]]","plots":[{"plotKey":"home","plotKind":"home","localXCm":-900,"localYCm":900,"widthCm":850,"depthCm":700},{"plotKey":"blacksmith","plotKind":"service_building","serviceRole":"blacksmith_repair_placeholder","localXCm":900,"localYCm":900,"widthCm":700,"depthCm":700}]}""")!.AsObject();
            village["roadOriginLatitude"]=villageOrigin.Latitude;village["roadOriginLongitude"]=villageOrigin.Longitude;map.Village=VillageOverlay.Parse(village);map.HomeAnchor=map.Village?.Plots.FirstOrDefault(p=>p.Kind=="home")?.Center;
            var story=JsonNode.Parse("""{"story":{"villageId":"preview-village","ownerUserId":"preview-owner","isOwner":true,"npcs":[{"npcStateId":"preview-bramble","villageId":"preview-village","npcDefinitionId":"npc.story.bramble.v1","displayName":"Bramble","role":"Nature Guide","presenceState":"active","localXCm":0,"localYCm":300,"isInteractable":true,"interactionRadiusCm":800,"markerAssetKey":"pet.titan","questIndicator":"quest","presentationScale":1.15},{"npcStateId":"preview-smith","villageId":"preview-village","npcDefinitionId":"village_blacksmith_trainer","displayName":"Blacksmith trainer","presenceState":"active","localXCm":1600,"localYCm":200,"isInteractable":true,"interactionRadiusCm":500,"effectiveAppearance":{"hairStyle":2,"topStyle":7,"gearRightStyle":5}}]}}""")!;
            var smith=story.At("story").Rows("npcs").Last();
            smith["routeStartedAt"]=DateTimeOffset.UtcNow;
            smith["routeDefinitionJson"]=JsonNode.Parse("""{"schemaVersion":1,"movementSpeedCmPerSecond":145,"waypoints":[{"xCm":1600,"yCm":200,"idleMilliseconds":1100},{"xCm":1600,"yCm":1250,"idleMilliseconds":900}]}""");
            if(map.Village!=null){map.VillageNpcs=VillageNpcRoster.Parse(map.Village,story,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());map.Village.ServerBrambleActive=true;}
        }
        else if(world!=null)
        {
            map.Nearby=world.Nearby;map.HomeAnchor=world.HomeAnchor;map.Village=world.Village;map.VillageNpcs=world.VillageNpcs;
        }
        map.ActorAction=HandleActorAction;map.InteractionNotice=ShowInteractionNotice;map.HomeSelected=home=>_=OpenHousing(home);
        root.Children.Add(map);
        seasons=null;
        if(!preview){
            var owner=map;
            seasons=new SeasonLayer(scene=>{
                if(map!=owner)return;
                owner.SetSeason(scene);
                indoor?.InvalidateVisual();
            },()=>indoor?.WeatherCamera??owner.WeatherCamera);
            root.Children.Add(seasons);
        }
        worldFeedback=new CombatFeedback();root.Children.Add(worldFeedback);
        levelUp=new LevelUpNotice(catalog,()=>map.PlayerEffectPoint){IsHitTestVisible=false};root.Children.Add(levelUp);
        hud = new PassThroughCanvas { IsHitTestVisible = true }; root.Children.Add(hud);
        floating = new PassThroughCanvas { IsHitTestVisible = true }; root.Children.Add(floating);
        root.SizeChanged += WorldResize;
        playerHud = new Canvas { ClipToBounds = true, Background=Brushes.Transparent };
        playerHud.MouseLeftButtonUp+=(_,e)=>{if(map is {Spectral:false}&&!CombatOwnsInput){e.Handled=true;SelfActions();}};
        playerHud.SizeChanged += (_, _) => RefreshPlayerHud();
        AddHud("hud_player", playerHud, 0);
        gathering=new Gathering(this,map);
        radar = new RadarView { Catalog=catalog, World=map, Position = movement.Position, Actors = map.Actors };
        AddHud("hud_radar", radar, 0);
        UiAudit.Mark(radar,"WorldHud.editor.json",catalog.Node("WorldHud.editor.json","hud_radar")!,"control");
        questTracker = new Canvas { ClipToBounds = true };
        questTracker.SizeChanged += (_, _) => RenderTracker();
        AddHud("hud_tracker", questTracker, 0);
        BuildGoldHud(); BuildPartyHud();
        if(!preview){
            mercs=new(this,api!,MyCharacterId,worldLifetime!.Token);
            finder=new(this,api!,MyCharacterId,worldLifetime.Token);
        }
        var zoom = new System.Windows.Controls.Primitives.UniformGrid { Rows = 2 };
        var zoomDesign=catalog.Node("WorldHud.editor.json","hud_zoom")!;
        var plus = Button("+", () => map.ChangeZoom(1)); var minus = Button("−", () => map.ChangeZoom(-1));
        map.DungeonLockChanged=locked=>plus.IsEnabled=minus.IsEnabled=!locked;
        foreach(var b in new[]{plus,minus}) { b.Margin=new Thickness(0);b.MinHeight=0;b.Padding=new Thickness(0);b.Background=Brushes.Transparent;b.BorderThickness=new Thickness(0);b.FontSize=zoomDesign.Num("font",24);b.Foreground=UiCatalog.Brush(zoomDesign,"ink","#FFE8B1");b.FontWeight=FontWeights.Bold;zoom.Children.Add(b); }
        AddHud("hud_zoom", zoom, 0); BuildMailIndicator();
        mapStatus = Label("", 13, cream);
        var statusCard = Card(null, mapStatus, 8); Canvas.SetTop(statusCard, 12); Canvas.SetLeft(statusCard, 212); hud.Children.Add(statusCard);
        BuildSharedHudBar();SetupRecovery();InitializeDiscord();map.PlayerActions=RemoteActions;map.InspectPlayer=actor=>_=InspectSocialAsync(actor);
        chat=new ChatSession(this,worldLifetime!.Token);chat.Build();
        LayoutHud(); Focus(); RefreshStatus(); StartQuests(); _=RefreshGoldAsync(true); _=RefreshSocialStateAsync(true);
    }
    private void AddHud(string id, UIElement content, double padding)
    {
        var design = catalog.Node("WorldHud.editor.json", id);
        var frame = Card(design, content, padding); hudElements[frame] = id; hud!.Children.Add(frame);
    }
    private void WorldResize(object sender, SizeChangedEventArgs e) { LayoutHud(); ClampAllPanels(); finder?.PlaceQueue(); run?.PlaceRelease(); }
    // Keep the imported editor geometry as the authority for width, anchor
    // and neighbouring controls. The desktop has room for a square radar;
    // adapt its aspect ratio and tuck the aligned quest tracker below it.
    internal static Rect? DesktopHudFrame(UiCatalog catalog,string id,double w,double h)
    {
        const string doc="WorldHud.editor.json";string band=UiCatalog.Band(w,h);
        var frame=UiCatalog.Frame(catalog.Node(doc,id)!,w,h,band);
        if(frame is not {} r)return null;
        if(id=="hud_bar"){double width=Math.Min(w,PhoneW);return new Rect((w-width)/2,r.Y,width,r.Height);}
        // The desktop zoom buttons touch the radar's left edge. Keep the mail circle just inside that corner.
        if(id=="hud_mail"&&DesktopHudFrame(catalog,"hud_radar",w,h) is {} radar)
            return new Rect(radar.Left,r.Top,r.Width,r.Height);
        if(id=="hud_radar")return new Rect(r.X,r.Y,r.Width,r.Width);
        if(id=="hud_tracker"&&UiCatalog.Frame(catalog.Node(doc,"hud_radar")!,w,h,band) is {} radarBox&&Math.Abs(r.Right-radarBox.Right)<2&&r.Y>=radarBox.Bottom-1){
            double gap=Math.Max(0,r.Y-radarBox.Bottom);
            r.Y=radarBox.Y+radarBox.Width+gap;
            if(UiCatalog.Frame(catalog.Node(doc,"hud_bar")!,w,h,band) is {} bar)r.Height=Math.Min(r.Height,Math.Max(1,bar.Y-r.Y-4));
        }
        return r;
    }
    private void LayoutHud()
    {
        if (hud == null) return;
        var w = root.ActualWidth; var h = root.ActualHeight;
        foreach (var pair in hudElements)
        {
            var r = DesktopHudFrame(catalog,pair.Value,w,h) ?? Rect.Empty; if(r.IsEmpty||pair.Value=="hud_mail"&&(indoor!=null||mailNotice=="")||indoor!=null&&pair.Value is "hud_radar" or "hud_zoom"){pair.Key.Visibility=Visibility.Collapsed;continue;} pair.Key.Visibility=pair.Value=="hud_party"&&!HasPartyHudMembers?Visibility.Collapsed:Visibility.Visible;
            if(pair.Value=="hud_party"&&petCard!=null&&DesktopHudFrame(catalog,"hud_pet",w,h) is {} pet&&r.IntersectsWith(pet)){
                r.Y=pet.Bottom+4;
                var bottom=DesktopHudFrame(catalog,"hud_bar",w,h)?.Top??h;
                double scale=Math.Clamp((bottom-r.Y)/r.Height,0,1);
                r.Height*=scale;r.Width*=scale;
            }
            if(pair.Value=="hud_gold")r=WalletBounds(r);
            pair.Key.Width = r.Width; pair.Key.Height = pair.Value == "hud_tracker" && trackerCollapsed ? Math.Min(r.Height, catalog.Node("WorldHud.editor.json", "hud_tracking").Num("h", 36) + 4) : r.Height; Canvas.SetLeft(pair.Key, r.X); Canvas.SetTop(pair.Key, r.Y);
        }
        PlacePetCard();
        LayoutSharedHudBar(w,h);PositionRecovery(w,h);finder?.PlaceStage(w,h);chat?.Position();PositionVoice();
        foreach (var element in hud.Children.OfType<FrameworkElement>())
        {
            if (Equals(element.Tag, "bottom")) { element.Measure(new Size(w, h)); Canvas.SetLeft(element, Math.Max(0, (w - element.DesiredSize.Width) / 2)); Canvas.SetTop(element, Math.Max(0, h - element.DesiredSize.Height - 8)); }
            if (Equals(element.Tag, "movement")) { element.Measure(new Size(w, h)); Canvas.SetLeft(element, 12); Canvas.SetTop(element, Math.Max(0, h - element.DesiredSize.Height - 96)); }
        }
    }
    private bool TextInputFocused => Keyboard.FocusedElement is TextBox or PasswordBox or ComboBox;
    private void KeyDownHandler(object sender, KeyEventArgs e)
    {
        if(arena!=null){if(e.Key==Key.Escape)arena.Close();e.Handled=true;return;}
        if(sessionOverlay!=null){
            if(!e.IsRepeat&&e.Key is Key.Enter or Key.Space)_=AcknowledgeSessionAsync();
            e.Handled=true;return;
        }
        if(e.Key==Key.F12 && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift) && !e.IsRepeat){
            e.Handled=true;
            try{
                if(ClientTraffic.Current.Start()){
                    if(map!=null)ShowInteractionNotice("Traffic counters started. Press Ctrl+Shift+F12 again to save.");
                    return;
                }
                ClientTraffic.Current.Export();
                if(map!=null)ShowInteractionNotice("Saved traffic counters in %LOCALAPPDATA%\\IRLMMO\\Traffic.");
            }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
                if(map!=null)ShowInteractionNotice("Unable to save traffic counters.");
            }
            return;
        }
        if (e.Key == Key.F11 && !e.IsRepeat)
        {
            fullScreen = !fullScreen; WindowState = WindowState.Normal;
            WindowStyle = fullScreen ? WindowStyle.None : WindowStyle.SingleBorderWindow;
            ResizeMode = fullScreen ? ResizeMode.NoResize : ResizeMode.CanResize; WindowState = WindowState.Maximized;
            e.Handled = true; return;
        }
        if(training!=null){if(!e.IsRepeat)training.KeyPress(e.Key);e.Handled=true;return;}
        if(coach!=null){if(e.Key==Key.Escape&&!e.IsRepeat)coachEscape?.Invoke();e.Handled=true;return;}
        if(heroFlow!=null){
            if(e.Key==Key.Escape){heroFlow.Back();e.Handled=true;}
            return;
        }
        if(security!=null){
            if(e.Key==Key.Escape){security.Escape();e.Handled=true;}
            return;
        }
        if(tradePrompt!=null){if(e.Key==Key.Escape){if(crafting?.Back()!=true&&procedural?.ReturnToWorld()!=true&&finder?.Back()!=true)CloseTradePrompt();e.Handled=true;}return;}
        if(lanternDialog!=null){if(e.Key==Key.Escape)CloseLantern();e.Handled=true;return;}
        if(e.Key==Key.Escape&&hudMenu!=null){CloseHudMenu();e.Handled=true;return;}
        if(e.Key==Key.V&&voice!=null&&!TextInputFocused&&Keyboard.Modifiers==ModifierKeys.None){if(!e.IsRepeat)SetVoice("hold");e.Handled=true;return;}
        if(CombatOwnsInput){HandleCombatKey(e);return;}
        if(e.Key==Key.Escape&&chat?.CloseReader()==true){e.Handled=true;return;}
        if(e.Key==Key.Escape&&panels.ContainsKey("Housing")){ClosePanel("Housing");e.Handled=true;return;}
        if (map == null || TextInputFocused) return;
        if(indoor is {Editing:true} edit&&panels.Count==0&&Keyboard.Modifiers==ModifierKeys.None&&HandleEditKey(edit,e.Key,e.IsRepeat)){e.Handled=true;return;}
        if(e.Key==Key.Enter&&!e.IsRepeat){chat?.BeginTyping();e.Handled=true;return;}
        if(e.Key==Key.Escape&&map.HasSelection){map.ClearSelection();e.Handled=true;return;}
        if(e.Key==Key.Escape&&panels.ContainsKey("NPC")){ClosePanel("NPC");e.Handled=true;return;}
        if (e.Key == Key.Home && !e.IsRepeat) { map.CenterCamera(); e.Handled = true; return; }
        if (e.Key is Key.W or Key.A or Key.S or Key.D or Key.Up or Key.Down or Key.Left or Key.Right)
        {
            if(!panels.ContainsKey("NPC"))held.Add(e.Key); e.Handled = true; return;
        }
        if (e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None) return;
        var panel = e.Key switch { Key.C => "Character", Key.I or Key.B => "Inventory", Key.J or Key.Q => "Quests", Key.T => "Talents", Key.K => "Abilities", Key.Escape => "Settings", _ => null };
        if (panel != null) { OpenPanel(panel); e.Handled = true; }
    }
    Vector WalkInput(){
        double north = (held.Contains(Key.W) || held.Contains(Key.Up) ? 1 : 0) - (held.Contains(Key.S) || held.Contains(Key.Down) ? 1 : 0);
        double east = (held.Contains(Key.D) || held.Contains(Key.Right) ? 1 : 0) - (held.Contains(Key.A) || held.Contains(Key.Left) ? 1 : 0);
        return new(east,north);
    }
    // WPF can render twice for one presentation time. Advance the local motion
    // once, independently of the dispatcher timer that runs network services.
    private void MovementFrame(object? sender,EventArgs args)
    {
        var time=((RenderingEventArgs)args).RenderingTime;
        var previous=lastMovementFrame;
        lastMovementFrame=time;
        if(previous==null||time<=previous.Value||changingRoom||movement==null||map==null||worldLifetime==null)return;
        double dt=Math.Min(.05,(time-previous.Value).TotalSeconds);
        if(indoor is {} view){
            if(view.Ready&&!changingFloor&&view.Local.AdvanceVisual(dt))view.InvalidateVisual();
            return;
        }
        map.VillageFrame(Environment.TickCount64);
        if(tetherBusy||CombatOwnsInput||villageBusy||gathering?.Busy==true)return;
        if(finder is {Positioned:true} raid){
            raid.MoveBoss(IsActive&&!TextInputFocused&&tradePrompt==null&&lanternDialog==null?WalkInput():default,dt);
            return;
        }
        if(villageWalk is {} walk){VillageFrame(walk,dt);return;}
        if(!viewingHousing&&held.Count!=0 && tradePrompt==null && lanternDialog==null && (preview || presenceHealthy && world?.Connected == true && world.MovementBlock == null) && IsActive && !TextInputFocused && !panels.ContainsKey("NPC")){
            var input=WalkInput();
            double speed=Movement.SpeedForZoom(map.Zoom);
            if(movement.Advance(input.Y,input.X,dt,tether==null?speed:VisitSpeed(speed))){
                map.SetInputFacing(input.X);
                moved=true;
            }
        }
        if(tether==null)map.FollowWalk(movement.Position,dt);
        else if(!preview)AnimateVisit(dt);
    }
    private async void Tick()
    {
        if (movement == null || map == null || worldLifetime == null) return;
        if(changingRoom)return;
        TickEffects(BuffNow);
        if(!preview&&api!=null&&seasons!=null){
            var zone=indoor==null ? (InProcedural?"":"world") : indoor.Scene is { Zone:"front_yard" } room ? (room.Hall?"guild":"home") : run?.Map.OutdoorAmbience==true?"map":"";
            seasons.Tick(api,worldLifetime.Token,zone);
            if(zone!=""&&!seasons.Winter)audio.Ambience();
        }
        TickField();
        gathering?.Tick();
        if(tradePrompt is ContractRing ring)ring.Follow();
        mercs?.Tick(Environment.TickCount64);
        if(!preview){finder?.Tick(Environment.TickCount64);procedural?.Tick(Environment.TickCount64);fieldEvents?.Tick(Environment.TickCount64);}
        if(indoor==null)RecoveryTick();chat?.Tick();MultiplayerTick();LessonTick();
        if (!preview){_ = RefreshWorldVitalsAsync();_ = RefreshMailIndicator();_ = RefreshQuestsAsync();_ = RefreshGoldAsync();_ = RefreshSocialStateAsync();}
        var now = DateTime.UtcNow;
        if(indoor!=null){
            bool walk=!viewingHousing&&!changingFloor&&!panels.ContainsKey("Guild")&&IsActive&&!TextInputFocused&&!CombatOwnsInput&&tradePrompt==null&&lanternDialog==null&&!panels.ContainsKey("NPC");
            IndoorTick(indoor,walk?WalkInput():default);return;
        }
        if(now-lastRadarDraw>=TimeSpan.FromMilliseconds(90)){
            lastRadarDraw=now;
            if(radar!=null){radar.Actors=map.RadarActors;radar.Position=map.Position;radar.InvalidateVisual();}
            if(moved)RefreshStatus();
        }
        if(villageBusy)return;
        if(finder is {Positioned:true} raid){
            var bossPoint=map.Position;
            if(preview||CombatOwnsInput||sending||world?.Connected!=true||
                (now-lastHeartbeat).TotalMilliseconds<(lastBossPresence==bossPoint?2000:450))return;
            sending=true;lastHeartbeat=now;
            try{
                await world.SendPresenceAsync(bossPoint,0,worldLifetime.Token,boss:true);
                if(finder==raid&&raid.Positioned)lastBossPresence=bossPoint;
            }
            catch(Exception ex){if(finder==raid&&raid.Positioned)ShowInteractionNotice(ex.Message);}
            finally{if(finder==raid)sending=false;}
            return;
        }
        lastBossPresence=null;
        if(villageWalk is {} localVillage){_=VillageTick(localVillage);return;}
        if(tether!=null&&!CombatOwnsInput&&!preview&&!tetherBusy)_=MoveTether();
        if(!preview&&!CombatOwnsInput&&world is {Connected:true,MovementBlock:not null}&&acceptedCell!=null&&
            !refreshingActors&&!checkingReturn&&now>=retryReturn)
            _=CheckReturnAsync();
        bool eventWake=!InProcedural&&fieldEvents?.Waking==true;
        if (CombatOwnsInput || gathering?.Busy==true || preview || tetherBusy || sending || world?.Connected != true || (now - lastHeartbeat).TotalSeconds < (moved||eventWake ? 1 : 10)) return;
        sending = true; var connection = world; var gen = worldGeneration; var position = tether==null?movement.Position:map.Position; var ct = worldLifetime.Token;var sessionId=tether.Str("sessionId");
        try
        {
            var cell = tether==null?await connection.SendPresenceAsync(position,movement.Heading,ct,heartbeat:true):await connection.TetherCellAsync(position,ct);
            if (gen != worldGeneration||AtBoss||sessionId!=tether.Str("sessionId")) return;
            lastSent = position; lastHeartbeat = now; moved = movement.Position != position; presenceHealthy = true;
            acceptedCell=cell;procedural?.Presence();
            if((now-lastVillageRoster).TotalSeconds>8){lastVillageRoster=now;_=RefreshVillageRosterAsync(connection,gen,ct);}
            // NPC/creature HTTP refreshes can take seconds. Keep them off the
            // one-second presence send lane so other clients see our movement.
            if(!refreshingActors&&!checkingReturn&&(actorRequestCell!=cell||(now-lastActors).TotalSeconds>(eventWake?1:8)))
                _=RefreshActorsAsync(connection,cell,gen,ct,eventWake&&lastActors!=DateTime.MinValue);
        }
        catch (Exception ex)
        {
            if (gen != worldGeneration) return;
            if(AtBoss||sessionId!=tether.Str("sessionId"))return;
            if(tether!=null){lastHeartbeat=now;nextTether=0;return;}
            presenceHealthy = false; movement.Restore(lastSent); map.Position = lastSent; if (radar != null) { radar.Position = lastSent; radar.InvalidateVisual(); } held.Clear();
            mapStatus!.Text = "World sync failed: " + ex.Message; lastHeartbeat = now;
        }
        finally { if (gen == worldGeneration) sending = false; }
    }
    private async Task RefreshActorsAsync(WorldConnection connection,string cell,int generation,CancellationToken ct,bool urgent)
    {
        var epoch=connection.StateEpoch;
        refreshingActors=true; actorRequestCell=cell; lastActors=DateTime.UtcNow;
        try
        {
            var revision=recovery.Revision;
            var actors=await connection.ActorsAsync(cell,ct,urgent);
            if(VillageMode||AtBoss||epoch!=connection.StateEpoch){
                ClientTraffic.Current.Mark(ClientTraffic.Item.StaleWorld);
                return;
            }
            if(generation!=worldGeneration||map==null)return;
            if(acceptedCell!=cell){actorRequestCell=null;return;}
            if(revision==recovery.Revision&&!CombatOwnsInput&&!recovery.Busy&&Veilkeeper.Ghost(connection.WorldStatus)&&!map.Spectral){
                SetGhost(true);recovery.NextRead=0;UpdateRecoveryHud();
            }
            map.Actors=actors;map.ActiveCompanion=connection.ActiveCompanion;map.ActiveClassPet=connection.ActiveClassPet;map.ApplyPetSheet(sheet);map.RefreshActorPositions(Environment.TickCount64);
            if(connection.ShouldRefreshHomes(cell))_=RefreshHomesAsync(connection,generation,ct);
            else ClientTraffic.Current.Mark(ClientTraffic.Item.DeferredHome);
            
            if(connection.ActiveEncounter.Length>0&&!map.Spectral&&!CombatOwnsInput)_=ResumeEncounterAsync(connection.ActiveEncounter);
            RefreshStatus();
        }
        catch(Exception)
        {
            if(generation!=worldGeneration)return;
            // Remain conservative when the server's gameplay state cannot be
            // checked. Keep the last accepted public presence, retry the check.
            if(epoch==connection.StateEpoch){connection.BlockUntilWorldStateChecked();retryReturn=DateTime.UtcNow.AddMilliseconds(500);RefreshStatus();}
        }
        finally{if(generation==worldGeneration)refreshingActors=false;}
    }
    private async Task RefreshHomesAsync(WorldConnection connection,int generation,CancellationToken ct)
    {
        await connection.RefreshVisitableHomesAsync(ct);if(generation==worldGeneration&&map!=null){map.VisitableHomes=connection.VisitableHomes;map.InvalidateVisual();}
    }
    private async Task RefreshVillageRosterAsync(WorldConnection connection,int generation,CancellationToken ct){try{await connection.RefreshVillageNpcsAsync(ct);if(generation==worldGeneration&&map!=null){map.VillageNpcs=connection.VillageNpcs;map.InvalidateVisual();if(connection.VillageWarning is {} warning)ShowInteractionNotice(warning);}}catch(OperationCanceledException){}}
    private string? interactionNotice; private DateTime noticeUntil;
    private void ShowInteractionNotice(string message){interactionNotice=message;noticeUntil=DateTime.UtcNow.AddSeconds(4);RefreshStatus();}
    private void RefreshStatus()
    {
        if (mapStatus == null || movement == null) return;
        if(interactionNotice!=null&&DateTime.UtcNow<noticeUntil){mapStatus.Text=interactionNotice;return;}
        if(indoor!=null){mapStatus.Text=indoor.Caption;return;}
        if(AtBoss){mapStatus.Text="World Boss";return;}
        if(InProcedural){mapStatus.Text=procedural!.Name;return;}
        if(villageWalk!=null){mapStatus.Text=villageWalk.Paused?"Village movement paused":"Your Player Village";return;}
        if(tether!=null){mapStatus.Text=$"Tethered to {tether.Str("anchorDisplayName")}  {PartyTravel.Point(tether,"anchor").Distance(map!.Position):0} / {tether.Num("maximumRadiusMeters",50)} m";return;}
        var distance = movement.Origin.Distance(movement.Position);
        mapStatus.Text = preview ? $"LOCAL PREVIEW  ·  Joystick  ·  {distance:0} m" : world?.MovementBlock ?? $"Joystick  ·  {world?.AnchorLabel}  ·  {distance:0} / 500 m";
    }
    private async Task ExitWorldAsync()
    {
        EndLesson();awardDue=0;achievements.Clear();
        heroFlow?.Close();
        // Capture the final fraction of a step after the last presence heartbeat.
        // Check the phase before resetting the party or indoor session.
        if(!preview&&!VillageMode&&indoor==null&&tether==null&&presenceHealthy&&movement!=null)
            world?.RememberOutdoor(movement.Position);
        gathering=null;
        if(promptDismissed!=null||tradePrompt is ContractRing)CloseTradePrompt();
        effects=[];effectNext=nextVitalsRead=0;
        fieldEvents?.ClearPhase();fieldEvents=null;procedural=null;mercs=null;finder=null;run=null;assistantBusy=false;
        villageWalk=null;villageBusy=false;
        var stoppingDiscord=StopDiscord();chat?.Stop();chat=null;ResetMultiplayer();CloseRevivalNotice();recovery=new();CloseLantern();
        audio.Music("");worldFeedback?.Stop();worldFeedback=null;levelUp?.Stop();levelUp=null;
        foreach (var panel in panels) positions[panel.Key] = new(Canvas.GetLeft(panel.Value), Canvas.GetTop(panel.Value));
        layoutPreferences?.Save(positions);
        CompositionTarget.Rendering-=MovementFrame;
        worldGeneration++; movementTimer.Stop(); held.Clear(); worldLifetime?.Cancel();await StopRoom();await stoppingDiscord; worldLifetime?.Dispose(); worldLifetime = null;
        await StopCombatAsync(); ResetSocialState(); ResetGoldHud(); ResetMailIndicator();
        npcTarget=null;npcObjective=null;npcBusy=false;gameplayBusy=false;questApi = null; quests = null; questBusy = false; questBody = null; questTracker = null; playerHud = null;
        root.SizeChanged -= WorldResize;
        map?.Dispose(); map = null; radar = null; movement = null; retryReturn=DateTime.MaxValue; checkingReturn = sending = refreshingActors = false; acceptedCell=actorRequestCell=null;
        var current = world; world = null;
        if (current != null) try { await current.DisposeAsync(); } catch { }
    }
    internal async Task RenderSmokeAsync(string dir)
    {
        // Off-screen rendering of the actual WPF layout. No live session or tiles.
        void Render(string name, int w, int h)
        {
            frame.Measure(new Size(w, h)); frame.Arrange(new Rect(0, 0, w, h)); frame.UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(frame);
            UiAudit.Snapshot(frame,name);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(dir, name)); encoder.Save(stream);
        }
        static IEnumerable<AnimatedAvatar> VisualAvatars(DependencyObject node)
        {
            if(node is AnimatedAvatar a)yield return a;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach(var child in VisualAvatars(VisualTreeHelper.GetChild(node,i)))yield return child;
        }
        CheckUpdater(Render);
        ShowLogin(); Render("smoke-login.png", 1440, 900);
        await CheckMfaRejection(Render,Descendants);
        await CheckEndedSessionAsync(Render,Descendants);
        await CheckGameHome(Render,Descendants);
        await CheckSecurity(Render,Descendants);
        await CheckStaffInvitation(Render,Descendants);
        await CheckHeroes(Render,Descendants);
        RenderRoster(new JsonObject(),new JsonObject(),[],Label(""),()=>{});
        Render("smoke-empty-roster.png",1440,900);
        var player=JsonNode.Parse("""{"name":"Preview","characterId":"one","isSelected":true,"currentClassName":"Hunter","level":12}""")!;
        var second=player.DeepClone();second["isSelected"]=false;second["characterId"]="two";second["name"]="Morgan";
        RenderRoster(new JsonObject(),new JsonObject{["selectedCharacterId"]="one"},[(player,Button("",()=>{})),(second,Button("",()=>{}))],Label(""),()=>{});
        root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
        foreach(var avatar in VisualAvatars(root))await avatar.PrimeAsync();
        Render("smoke-roster.png",1440,900);
        TradeQuestion("ui667",()=>{},doc:"AccountPrompts.editor.json");
        Render("smoke-account-prompt.png",1440,900);CloseTradePrompt();
        await EnterWorldAsync(true);
        root.Measure(new Size(1440, 900)); root.Arrange(new Rect(0, 0, 1440, 900)); LayoutHud();
        await map!.PrimeTerrainAsync(1440,900);
        Render("smoke-world.png", 1440, 900);
        var savedSky=WorldSky.Current;
        var oldOwner=WorldLight.Owner;var oldBearer=WorldLight.Bearer;
        var wildlife=new SeasonLayer(_=>{},()=>map.WeatherCamera);
        root.Children.Insert(root.Children.IndexOf(map)+1,wildlife);
        try {
            foreach(var minute in new[]{42,80,100,5}){
                WorldSky.Current=new(new(0,0,false),minute*60000,Environment.TickCount64);
                WorldLight.Owner="fixture";
                WorldLight.Bearer=minute==100?"fixture":null;
                map.InvalidateVisual();radar!.InvalidateVisual();
                wildlife.UpdateWeather(null,"world",minute*1000);
                Render($"smoke-sky-{minute}.png",1440,900);
            }
        } finally {
            WorldSky.Current=savedSky;WorldLight.Owner=oldOwner;WorldLight.Bearer=oldBearer;
            root.Children.Remove(wildlife);map.InvalidateVisual();radar!.InvalidateVisual();
        }
        var frostlightWeather=new SeasonScene(60,true,true,true,new(),"frostlight");
        map.SetSeason(frostlightWeather);
        await map.PrimeTerrainAsync(1440,900);
        var snowfall=new SeasonLayer(_=>{},()=>map.WeatherCamera);
        root.Children.Insert(root.Children.IndexOf(map)+1,snowfall);
        snowfall.UpdateWeather(frostlightWeather,"world",12000);
        Render("smoke-world-frostlight.png",1440,900);
        snowfall.UpdateWeather(frostlightWeather,"world",12500);
        Render("smoke-world-frostlight-drift.png",1440,900);
        map.PanBy(new Vector(116,-64));
        await map.PrimeTerrainAsync(1440,900);
        snowfall.UpdateWeather(frostlightWeather,"world",12500);
        Render("smoke-world-frostlight-pan.png",1440,900);
        map.CenterCamera();
        root.Children.Remove(snowfall);
        map.SetSeason(null);
        await map.PrimeTerrainAsync(1440,900);
        if(mailIndicator==null||mailIndicator.Visibility!=Visibility.Collapsed||catalog.Art("home_service_mailbox_v1")==null||
            catalog.Graphic("WorldHud.editor.json","hud_mail_envelope") is not DrawingImage {Width:22,Height:14})
            throw new InvalidOperationException("Mail HUD must start hidden with packed envelope and Home mailbox art.");
        ApplyInbox(PreviewMail());LayoutHud();
        Render("smoke-world-mail.png",1440,900);
        if(mailCount?.Text!="1"||mailIndicator.Visibility!=Visibility.Visible||
            Math.Abs(Canvas.GetLeft(mailIndicator)-DesktopHudFrame(catalog,"hud_radar",1440,900)!.Value.Left)>1)
            throw new InvalidOperationException("Unread mailbox missing from radar corner.");
        ApplyInbox(JsonNode.Parse("""{"unreadCount":24,"messages":[]}""")!);
        Render("smoke-world-mail-24.png",1440,900);
        if(mailCount.Text!="24"||!System.Windows.Automation.AutomationProperties.GetName(mailIndicator).Contains("24 unread"))
            throw new InvalidOperationException("Mail count or accessible description missing.");
        var previousNotice=interactionNotice;
        var previousExpiry=noticeUntil;
        mailIndicator.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if(!interactionNotice.Contains("24 unread"))throw new InvalidOperationException("Mail click lost its summary.");
        interactionNotice=previousNotice;noticeUntil=previousExpiry;RefreshStatus();
        ApplyInbox(JsonNode.Parse("""{"unreadCount":0,"messages":[{"hasUnclaimedValue":true}]}""")!);
        if(mailCount.Text!="!"||!mailNotice.Contains("Gold"))throw new InvalidOperationException("Unclaimed mail badge missing.");
        Render("smoke-world-mail-value.png",1440,900);
        ApplyInbox(JsonNode.Parse("""{"unreadCount":100}""")!);
        Render("smoke-world-mail-cap.png",1440,900);
        if(mailCount.Text!="99+"||mailCount.ActualWidth>18)throw new InvalidOperationException("Unread badge cap.");
        ApplyInbox(JsonNode.Parse("""{"unreadCount":0,"messages":[]}""")!);LayoutHud();
        if(mailIndicator.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Empty badge survived resize.");
        await CheckGearAliases(Render,false);
        await CheckProgressLessons(Render);
        await CheckTraining(Render);
        await CheckFieldActions(Render,Descendants);
        await CheckGatherScreens(Render,Descendants);
        await CheckVillageScreens(Render,Descendants);
        if(radar==null||radar.ActualWidth<140||Math.Abs(radar.ActualWidth-radar.ActualHeight)>1||RadarView.PlotRadius(radar.ActualWidth,radar.ActualHeight)<68)throw new InvalidOperationException("Desktop radar did not fill its square HUD frame.");
        void ClickBar(string key){
            var button=Descendants(hudBar!).OfType<Button>().First(b=>Equals(b.Tag,"hud."+key));
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,button));
        }
        ClickBar("character");Render("smoke-character-menu.png",1440,900);
        var characterRows=Descendants(hudMenu!).OfType<Button>().ToArray();
        if(!characterRows.Select(b=>b.Tag as string).SequenceEqual(new[]{"Character Sheet","Abilities","Talents","Change Class","Customize Character","Stats and Achievements"})||
           characterRows.Any(b=>!Descendants(b).OfType<Image>().Any(i=>i.Source!=null)||b.TranslatePoint(new Point(0,b.ActualHeight),hudMenu).Y>hudMenu!.ActualHeight+.5))
            throw new InvalidOperationException("Missing or clipped Character menu row or icon.");
        ClickBar("character");if(hudMenu!=null)throw new InvalidOperationException("Character did not toggle closed.");
        ClickBar("character");ClickBar("social");Render("smoke-social-menu.png",1440,900);
        if(!Equals(hudMenu?.Tag,"social"))throw new InvalidOperationException("Social did not replace Character.");
        var shortcuts=Descendants(hudMenu!).OfType<Button>().ToArray();
        var expected=new List<string>{"Friends","Guild","Party","Guild Hall"};
        if(tavernUnlocked)expected.Add("The Tavern");
        if(!shortcuts.Select(b=>b.Tag as string).SequenceEqual(expected)||
           shortcuts.Any(b=>b.TranslatePoint(new Point(0,b.ActualHeight),hudMenu).Y>hudMenu!.ActualHeight+.5))
            throw new InvalidOperationException("Incorrect or clipped Social shortcut.");
        ClickBar("social");if(hudMenu!=null)throw new InvalidOperationException("Social did not toggle closed.");
        ClickBar("character");ClickBar("inventory");if(hudMenu!=null||!panels.ContainsKey("Inventory"))throw new InvalidOperationException("Bag left menu open.");ClosePanel("Inventory");
        ClickBar("social");ClickBar("objective");if(hudMenu!=null||!panels.ContainsKey("Quests"))throw new InvalidOperationException("Tasks left Social open.");ClosePanel("Quests");
        foreach(var other in new[]{"location","system"}){
            ClickBar("character");ClickBar(other);
            if(!Equals(hudMenu?.Tag,other))throw new InvalidOperationException(other+" did not replace Character.");
            ClickBar("social");ClickBar(other);
            if(!Equals(hudMenu?.Tag,other))throw new InvalidOperationException(other+" did not replace Social.");
            ClickBar(other);
        }
        await CheckRecoveryScreenAsync(Render);
        var previewNpc=map.Actors.First(a=>a.Kind=="npc");
        var actorPoint=map.ActorScreenPoint(previewNpc);var npcClick=new Point(actorPoint.X,actorPoint.Y-68);
        var hit=VisualTreeHelper.HitTest(root,npcClick)?.VisualHit;if(hit!=map)throw new InvalidOperationException("NPC click is intercepted by "+(hit?.GetType().Name??"no visual")+" at "+npcClick);
        map.PressAt(npcClick);if(!map.HasSelection)throw new InvalidOperationException("Click on preview NPC nameplate did not select the actor.");
        Render("smoke-radial.png",1440,900);
        var talkPoint=map.RadialScreenCenter(previewNpc)+new Vector(0,-100);if(!map.PressAt(talkPoint))throw new InvalidOperationException("Talk wedge did not receive click.");map.ReleaseAt(talkPoint);
        for(int i=0;i<30&&npcBusy;i++)await Task.Delay(25);
        root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
        foreach(var avatar in VisualAvatars(root))await avatar.PrimeAsync();
        if(!VisualAvatars(panelHosts["NPC"] ).Any(a=>a.HasFrame))throw new InvalidOperationException("NPC portrait frame did not render.");
        Render("smoke-npc.png",1440,900);
        if(!panels.ContainsKey("NPC"))throw new InvalidOperationException("NPC conversation did not open.");
        var npcChoice=Descendants(panelHosts["NPC"]).OfType<Button>().First(b=>Equals(b.Tag,"npc.choice.runtime.0"));
        npcChoice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent,npcChoice));
        for(int i=0;i<30&&npcBusy;i++)await Task.Delay(25);
        if(!Descendants(panelHosts["NPC"]).OfType<TextBlock>().Any(t=>t.Text.Contains("Keep practicing")))throw new InvalidOperationException("NPC dialogue choice did not render.");
        Render("smoke-npc-dialogue.png",1440,900);
        var shop=await LoadNpcCatalogueAsync(previewNpc,false,default);RenderVendor(previewNpc,shop,false);Render("smoke-vendor.png",1440,900);
        RenderTrade(previewNpc,shop,shop.Rows("offers").First(),false,2);Render("smoke-trade.png",1440,900);
        var trainer=await LoadNpcCatalogueAsync(previewNpc,true,default);RenderTrainer(previewNpc,trainer);Render("smoke-trainer.png",1440,900);
        ClosePanel("NPC");OpenPanel("Inventory");var inventory=panelData["Inventory"];var firstItem=inventory.Rows("entries").First();RenderItemDetail(inventory,firstItem);Render("smoke-item-detail.png",1440,900);CheckDiscardIcon("item details");RenderDiscardPrompt(inventory,firstItem);Render("smoke-discard.png",1440,900);CheckDiscardIcon("confirmation");RenderDiscardPrompt(inventory,firstItem,2);Render("smoke-permanent-discard.png",1440,900);CheckDiscardIcon("permanent confirmation");var compare=JsonNode.Parse("""{"slotKey":"main_hand","slotDisplayName":"Main hand","actionCode":"requirements_not_met","actionLabel":"Requirements not met","equippedItem":{"name":"Training sword","iconKey":"icon_equipment_training_sword","allowedClassNames":["Warrior"],"minimumClassLevel":1,"rarity":"common","itemType":"weapon","description":"A trusted training sword.","canEquipForCurrentClass":true},"selectedItem":{"inventoryItemId":"preview-sword","name":"Iron sword","iconKey":"icon_equipment_training_sword","allowedClassNames":["Warrior","Dark Knight","Paladin","Rogue"],"minimumClassLevel":25,"rarity":"rare","itemType":"weapon","weaponHandedness":"two_hand","description":"A heavy iron sword crafted by a blacksmith.","canEquipForCurrentClass":false,"equipmentRestrictionMessage":"Requires class level 25."},"rows":[{"label":"Damage","equippedValue":"5–8","selectedValue":"8–12","signedDifference":3},{"label":"Strength","equippedValue":"2","selectedValue":"5","signedDifference":3}]}""")!;RenderComparison(inventory,firstItem,compare);Render("smoke-gear-compare.png",1440,900);CheckDiscardIcon("equipment comparison");
        void CheckDiscardIcon(string scene){if(!Descendants(panelHosts["Inventory"]).OfType<Image>().Any(i=>Equals(i.Tag,"discard.icon")&&i.Source!=null))throw new InvalidOperationException("Missing trash artwork in "+scene);}
        var compareTexts=Descendants(panelHosts["Inventory"]).OfType<TextBlock>().Select(t=>t.Text).ToArray();if(!compareTexts.Contains("Warrior • Level 1")||!compareTexts.Contains("Warrior, Dark Knight, Paladin, Rogue • Level 25")||!compareTexts.Contains("Requires class level 25."))throw new InvalidOperationException("Rendered comparison omitted server class requirements or restriction.");
        ComparisonError(inventory);Render("smoke-compare-error.png",1440,900);
        ConfirmAction("Remove bag","Items must fit within the remaining capacity.","Remove",()=>{});
        Render("smoke-shared-confirm.png",1440,900);CloseTradePrompt();
        ClosePanel("Inventory");
        OpenPanel("Character");var characterData=panelData["Character"];ShowEquippedItem(characterData,characterData.Rows("equipment").First(),"main_hand");Render("smoke-equipped-item.png",1440,900);RenderClassList(characterData);Render("smoke-class-list.png",1440,900);CheckProfessionRows(characterData,Render);ClosePanel("Character");
        OpenPanel("Talents");var talents=panelData["Talents"];TalentDetails("Talents",talents,talents.Rows("trees").First().Rows("nodes").First(),0);Render("smoke-talent-detail.png",1440,900);ClosePanel("Talents");
        OpenPanel("Abilities");var abilityData=DemoData.HunterAbilities;panelData["Abilities"]=abilityData;RenderSkills("Abilities",abilityData,1);Render("smoke-hunter-abilities.png",1440,900);
        var hunterUi=Descendants(panelHosts["Abilities"]).OfType<TextBlock>().Select(t=>t.Text).ToArray();if(!hunterUi.Contains("Combat 1")||!hunterUi.Contains("Combat • 15 Focus")||!hunterUi.Contains("Sign")||!hunterUi.Contains("Loose"))throw new InvalidOperationException("Hunter list or bar lost Android bindings.");
        var hunterImages=Descendants(panelHosts["Abilities"]).OfType<Image>().Where(x=>x.Source!=null).ToArray();if(hunterImages.Length<16)throw new InvalidOperationException("Hunter abilities or action bar icons were omitted.");
        RenderSkills("Abilities",abilityData,2);Render("smoke-hunter-loadout.png",1440,900);
        AbilityDetails("Abilities",abilityData,abilityData.Rows("abilities").First(a=>a.Str("id")=="hunter_read_the_sign"),0);Render("smoke-ability-detail.png",1440,900);
        if(!Descendants(panelHosts["Abilities"]).OfType<TextBlock>().Any(t=>t.Text.Contains("Current effective class stats")))throw new InvalidOperationException("Ability details omitted Android value basis.");ClosePanel("Abilities");
        ClosePanel("NPC");
        OpenPanel("Inventory"); Render("smoke-inventory.png", 1440, 900);
        var supplies=panelData["Inventory"].DeepClone();
        var supplyItems=new JsonArray();
        string[] supplyKeys=["snow","frame","scarf","hat","heart"];
        for(int i=0;i<supplyKeys.Length;i++){
            var key=supplyKeys[i];
            supplyItems.Add(new JsonObject{
                ["itemDefinitionId"]=i==0?"frostlight_packed_snow":"frostlight_"+key,
                ["name"]=GuildStar.Parts[i],["containerSlot"]=i,["quantity"]=i==0?12:2,
                ["category"]="materials",["itemType"]="crafting_material",["iconKey"]="inventory.frostlight."+key});
        }
        supplies["entries"]=supplyItems;
        RenderInventory(supplies);Render("smoke-snowman-inventory.png",1440,900);
        RenderInventory(panelData["Inventory"]);
        var dragInventory=panelData["Inventory"];var dragItem=dragInventory.Rows("entries").First();int beforeGhost=root.Children.Count;
        // Use the exact production icon and overlay at two known positions.
        // Input hit-testing must remain identical over the ghost's footprint.
        var firstPoint=new Point(760,470);var firstTop=DragGhost.PositionFor(firstPoint,new Size(1440,900));var hitPoint=firstTop+new Vector(20,20);var underneath=root.InputHitTest(hitPoint);
        using(var ghost=new DragGhost(root,CreateDragIcon(new ItemDrag(dragInventory,dragItem)),false)){
            ghost.MoveTo(firstPoint);Render("smoke-item-drag.png",1440,900);
            if(ghost.Visual.IsHitTestVisible||!ReferenceEquals(underneath,root.InputHitTest(hitPoint)))throw new InvalidOperationException("Item drag shadow intercepted mouse input.");
            ghost.MoveTo(new Point(1435,895));Render("smoke-item-drag-edge.png",1440,900);
            if(ghost.Visual.Visibility!=Visibility.Visible)throw new InvalidOperationException("Item drag shadow vanished at viewport edge.");
            ghost.MoveTo(new Point(-1,-1));if(ghost.Visual.Visibility!=Visibility.Hidden)throw new InvalidOperationException("Item drag shadow remained visible outside viewport.");
        }
        if(root.Children.Count!=beforeGhost)throw new InvalidOperationException("Item drag shadow remained after cleanup.");
        OpenPanel("Inventory"); OpenPanel("Character"); root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout(); foreach(var avatar in VisualAvatars(root))await avatar.PrimeAsync(); await Task.Delay(100); Render("smoke-character.png",1440,900);
        var emptyKit=DemoData.For("Character").DeepClone();
        emptyKit["equipment"]=new JsonArray();
        RenderCharacter(emptyKit);
        root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
        foreach(var avatar in VisualAvatars(root))await avatar.PrimeAsync();
        await Task.Delay(100);
        Render("smoke-character-empty.png",1440,900);
        if(!VisualAvatars(panelHosts["Character"]).Any(a=>a.HasFrame))
            throw new InvalidOperationException("Empty gear must still show the avatar.");
        RenderCharacter(panelData["Character"]);
        await StudioFixtures(async name=>{
            root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
            foreach(var avatar in VisualAvatars(root))await avatar.PrimeAsync();
            Render("smoke-"+name+".png",1440,900);
        });
        OpenPanel("Character"); OpenPanel("Talents"); Render("smoke-talents.png",1440,900); OpenPanel("Talents"); OpenPanel("Abilities"); Render("smoke-abilities.png",1440,900); OpenPanel("Abilities"); OpenPanel("Settings"); Render("smoke-settings.png",1440,900);RenderSettings(true);Render("smoke-sounds.png",1440,900);if(Descendants(panelHosts["Settings"]).OfType<Slider>().Count()!=5)throw new InvalidOperationException("Missing audio channels."); OpenPanel("Settings"); OpenPanel("Quests");
        Render("smoke-quests.png", 1440, 900);
        IEnumerable<DependencyObject> Descendants(DependencyObject item)
        {
            yield return item;
            foreach (var child in LogicalTreeHelper.GetChildren(item).OfType<DependencyObject>())
                foreach (var node in Descendants(child)) yield return node;
        }
        var checkbox = Descendants(questBody!).OfType<CheckBox>().First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Track Gathering materials");
        checkbox.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, checkbox));
        if (quests?.Tracked.Count != 2) throw new InvalidOperationException("Preview quest checkbox did not update tracked list.");
        var row = Descendants(questBody!).OfType<Button>().First(b => Equals(b.Tag, "quest.open.1"));
        row.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, row));
        if (!Descendants(questBody!).OfType<TextBlock>().Any(t => t.Text.Contains("Healing Tonic"))) throw new InvalidOperationException("Quest reward details did not render.");
        Render("smoke-quest-detail.png", 1440, 900);
        Render("smoke-compact.png", 1024, 640);
        ClosePanel("Quests");root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));LayoutHud();
        partyState=JsonNode.Parse("""{"party":{"partyId":"demo","canInvite":true,"canLeave":true,"canDisband":true,"maximumMembers":5,"members":[{"characterId":"preview-visitor","displayName":"Fellow adventurer","role":"leader","level":12,"currentClassId":"warrior","currentHealth":65,"maximumHealth":100,"resourceKey":"mana","currentResource":80,"maximumResource":100,"effectiveAppearance":{"hairStyle":7,"topStyle":9}}]},"incomingInvites":[],"outgoingInvites":[]}""");
        RenderPartyHud();OpenSocial("Party roster");root.UpdateLayout();foreach(var avatar in VisualAvatars(panelHosts["Social"]))await avatar.PrimeAsync();Render("smoke-social-party.png",1440,900);
        if(!Descendants(panelHosts["Social"]).OfType<TextBlock>().Any(t=>t.Text.Contains("Fellow adventurer")))throw new InvalidOperationException("Shared party member did not render.");
        RenderSocial("Invitations");Render("smoke-social-invites.png",1440,900);RenderSocial("Friends");Render("smoke-social-friends.png",1440,900);ClosePanel("Social");
        CheckMultiplayerScreens(Render,Descendants);
        await CheckNotices(Render);
        await CheckBuffs(Render,Descendants);
        await CheckSlimeBloom(Render,Descendants);
        await CheckBones(Render,Descendants);
        await CheckProcedural(Render,Descendants);
        await CheckBosses(Render);
        OpenPreviewCombat();root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
        foreach(var avatar in VisualAvatars(combatOverlay!))await avatar.PrimeAsync();await Task.Delay(400);Render("smoke-combat.png",1440,900);
        var priorFight=combatSnapshot!;
        var petFocus=priorFight.DeepClone();
        var focusBird=petFocus.Rows("participants").First(p=>p.Str("participantId")=="bird");
        focusBird["focusTargetParticipantId"]="local";
        var focusCast=petFocus.Rows("actions").First();
        focusCast["targetParticipantId"]="wolf";
        focusCast["committedAt"]=DateTimeOffset.UtcNow.ToString("O");
        focusCast["resolvesAt"]=DateTimeOffset.UtcNow.AddSeconds(12).ToString("O");
        combatSnapshot=petFocus; // Keep the periodic HUD refresh on the same fixture.
        combatView!.Update(petFocus,"bird","","",true,false);
        root.UpdateLayout();
        var focusSprite=Descendants(combatView).OfType<CreatureBattleSprite>().Single(x=>Equals(x.Tag,"focus.pet.wolf"));
        for(int attempt=0;attempt<40&&!focusSprite.HasFrame;attempt++){
            await Task.Delay(50);
            var probe=new System.Windows.Media.Imaging.RenderTargetBitmap(40,40,96,96,PixelFormats.Pbgra32);
            probe.Render(focusSprite);
        }
        if(!focusSprite.HasFrame||focusSprite.ActualWidth<26)throw new InvalidOperationException("Pet cast portrait has no visible frame.");
        Render("smoke-combat-pet-focus.png",1440,900);
        if(!Descendants(combatView).OfType<TextBlock>().Any(t=>t.Text=="Wolf"&&
            t.TranslatePoint(new Point(t.ActualWidth/2,t.ActualHeight/2),focusSprite) is {Y: <0 and >-24} relative&&
            Math.Abs(relative.X-focusSprite.ActualWidth/2)<6))
            throw new InvalidOperationException("Pet target caption is outside the focus row.");
        focusCast["status"]="resolved";focusBird["focusTargetParticipantId"]="wolf";
        combatView.Update(petFocus,"bird","","",true,false);
        if(!Descendants(combatView).Contains(focusSprite))throw new InvalidOperationException("Pet aggro did not retain the portrait.");
        focusBird["focusTargetParticipantId"]="local";
        combatView.Update(petFocus,"bird","","",true,false);
        if(Descendants(combatView).Contains(focusSprite))throw new InvalidOperationException("Stale pet focus after a switch.");
        combatSnapshot=priorFight;RefreshCombatPresentation();
        await ReplayFeedbackAsync(Render,()=>Descendants(combatOverlay!).OfType<Button>().Any(b=>b.IsEnabled&&Equals(b.Content,"RELEASE TO THE VEIL")));
        foreach(var avatar in VisualAvatars(combatOverlay!))await avatar.PrimeAsync();
        if(combatSnapshot==null||!CombatOwnsInput||!VisualAvatars(combatOverlay!).Any(a=>a.HasFrame))throw new InvalidOperationException("Combat animation or modal input did not initialize.");
        var keyLabels=Descendants(combatOverlay!).OfType<Border>().Where(b=>Equals(b.Tag,"combat.hotkey")).Select(b=>(b.Child as TextBlock)?.Text).ToArray();
        if(!keyLabels.SequenceEqual(new[]{"1","2","3","4","5","6","7"}))throw new InvalidOperationException("Combat shortcut labels are missing, out of order or include Retreat.");
        combatView!.TogglePetCommands(CombatApi.PetCommands(combatSnapshot,CombatApi.Player(combatSnapshot,MyCharacterId),combatLearned));Render("smoke-combat-pet-commands.png",1440,900);combatView.ClosePetCommands();
        combatView.ShowBag(CombatBag.Items(DemoData.For("Inventory")),_=>throw new InvalidOperationException("Unexpected consumable use"));Render("smoke-combat-bag.png",1440,900);if(!Descendants(combatOverlay!).OfType<TextBlock>().Any(t=>t.Text=="CONSUMABLES"))throw new InvalidOperationException("Combat Bag did not render.");combatView.CloseBag();
        combatView!.ConfirmRetreat(()=>throw new InvalidOperationException("Unexpected retreat"));Render("smoke-combat-retreat.png",1440,900);combatView.ConfirmRetreat(()=>{});
        combatSnapshot["status"]="victory";combatSnapshot["stateVersion"]=2;CombatTick();Render("smoke-combat-result.png",1440,900);
        await StopCombatAsync();if(CombatOwnsInput)throw new InvalidOperationException("Combat input did not return to world.");
        levelUp!.Enqueue(LevelUpNotice.Awards(new JsonObject{["classId"]="hunter",["previousLevel"]=12,["newLevel"]=13,["progressionPointsAwarded"]=1}),()=>{});
        await Task.Delay(1150);Render("smoke-level-up.png",1440,900);levelUp.Stop();
        combatDefinitions=CombatParityTests.BardDefinitions;combatLoadout=CombatParityTests.BardLoadout;combatLearned=CombatParityTests.BardBook;var bard=CombatParityTests.BardFight(DateTimeOffset.UtcNow);var bardPlayer=CombatApi.Player(bard,"local-char")!;bardPlayer["characterId"]=MyCharacterId;bardPlayer["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone();bard.Rows("participants").Last()["visualAssetKey"]=DemoData.CombatHunterSession.Rows("participants").First(p=>p.Str("team")=="enemies").Str("visualAssetKey");ShowCombat(bard);root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();foreach(var avatar in VisualAvatars(combatOverlay!))await avatar.PrimeAsync();await Task.Delay(400);Render("smoke-bard.png",1440,900);
        var rootNote=Descendants(combatOverlay!).OfType<Button>().First(b=>Equals(b.Tag,"bard_root_note"));
        if(rootNote.ToolTip!=null||Descendants(rootNote).OfType<FrameworkElement>().Any(e=>e.ToolTip!=null)||string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetHelpText(rootNote)))throw new InvalidOperationException("Bard hover tooltip or missing accessible details");
        if(!Descendants(combatOverlay!).OfType<Button>().Any(b=>Equals(b.Content,"PHRASES")))throw new InvalidOperationException("Bard phrasebook control missing.");combatView!.TogglePhrasebook();Render("smoke-bard-phrasebook.png",1440,900);
        if(!Descendants(combatOverlay!).OfType<TextBlock>().Any(t=>t.Text=="Song A"))throw new InvalidOperationException("Bard loaded phrasebook did not render.");await StopCombatAsync();
        OpenPanel("Abilities");var bardSkills=CombatParityTests.BardBook;bardSkills["className"]="Bard";bardSkills["loadout"]=CombatParityTests.BardLoadout;RenderSkills("Abilities",bardSkills,1);Render("smoke-bard-abilities.png",1440,900);if(!Descendants(panelHosts["Abilities"]).OfType<Button>().Any(b=>Equals(b.Tag,"skill.phrases")))throw new InvalidOperationException("Abilities omitted the Bard phrasebook control.");ShowSkillPhrasebook("Abilities",bardSkills,0);Render("smoke-bard-skill-phrasebook.png",1440,900);if(!Descendants(panelHosts["Abilities"]).OfType<TextBlock>().Any(t=>t.Text=="Song A"))throw new InvalidOperationException("Abilities phrasebook omitted server phrase.");ClosePanel("Abilities");
        await CheckRoomScreen(Render,VisualAvatars);
        await CheckFinder(Render,VisualAvatars,Descendants);
        await CheckArena(Render);
        await CheckTestDungeon(Render,VisualAvatars,Descendants);
        await ExitWorldAsync();
    }
}














