using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    internal static void CheckSocialContracts(Action<bool,string> check){
        var recipient=new TellAddress("Morgan","thread","person","ABCD2345");
        var tell=ChatPost.Parse("/tell \"Morgan Stone\" Hello there","global",null,null);
        check(tell.Channel=="tell"&&tell.Text=="Hello there"&&tell.Target!.Body().Str("targetExactName")=="Morgan Stone","quoted tell uses exact name");
        check(ChatPost.Parse("/w abcd2345 hi","local",null,null).Target!.Body().Str("targetSocialCode")=="ABCD2345","whisper by social code");
        var reply=ChatPost.Parse("/r good morning","local",null,recipient).Target!.Body();
        check(reply.Str("conversationId")=="thread"&&reply.Count(x=>x.Value!=null)==1,"reply addresses a single conversation");
        check(ChatPost.Parse("/s hello","tell",recipient,null).Target==null,"explicit say clears private recipient");
        bool Rejects(string text){
            try{ChatPost.Parse(text,"local",null,null);return false;}catch(InvalidOperationException){return true;}
        }
        check(Rejects("/r hi")&&Rejects("/tell \"half name")&&Rejects("/bad command"),"invalid tell or command never falls through to public chat");
        check(Rejects(new string('a',281))&&Rejects("a\nb\nc\nd\ne")&&!Rejects(string.Concat(Enumerable.Repeat("\U0001F600",280))),"chat enforces four lines and 280 Unicode code points");
        check(ChatProtocol.Available(JsonNode.Parse("""{"localAvailable":true,"globalAvailable":true,"guildAvailable":true}"""),true).SequenceEqual(["party","local","guild","regional"]),"global opt-in and membership gates");
        var caps=JsonNode.Parse("""{"capabilities":{"tellAvailable":true,"localAvailable":false,"regionalAvailable":false}}""");
        check(ChatProtocol.Available(caps,false).SequenceEqual(["tell"]),"nested chat capabilities override defaults");
        var accepted=JsonNode.Parse("""{"message":{"messageId":"m"},"conversation":{"conversationId":"c"}}""")!;
        check(ChatProtocol.Accepted(accepted,"tell")==accepted&&ChatProtocol.Accepted(new JsonObject{["result"]=accepted},"tell")==accepted,"flat and wrapped tell confirmations");
        var privacy=PrivacyBody(JsonNode.Parse("""{"revision":8,"partyInvitePolicy":"nobody"}""")!);
        check(privacy.Count==11&&privacy.Bool("clientBadWordFilterEnabled")&&privacy.Str("partyInvitePolicy")=="nobody"&&privacy.At("revision")==null,"privacy preserves policies with Android defaults and omits server metadata");
        check(GuildRequest("motd").Method==HttpMethod.Put&&GuildRequest("perks/active").Method==HttpMethod.Put&&GuildRequest("invites/i/accept").Path=="/api/game/guild/invites/i/accept","guild write routes");
        var session=JsonNode.Parse("""{"sessionId":"visit","anchorLatitude":48,"anchorLongitude":-123,"currentLatitude":48,"currentLongitude":-123,"maximumRadiusMeters":50,"stateVersion":9000000000,"movementSequence":41}""")!;
        var start=PartyTravel.Point(session,"anchor");var move=PartyTravel.Move(session,start.Offset(0,6),-90)!;
        check(move.Str("expectedStateVersion")=="9000000000"&&move.Int("movementSequence")==42&&move.Int("facingDegrees")==270&&Math.Abs(start.Distance(new(move.Num("latitude"),move.Num("longitude")))-1.2)<.01,"tether move is versioned, sequenced and capped to 1.2 metres");
        check(PartyTravel.Move(session,start.Offset(52,0),0)==null&&PartyTravel.Move(session,start,0)==null,"no out-of-radius or redundant tether writes");
        session["status"]="ended";
        check(!PartyTravel.Active(session)&&PartyTravel.Move(session,start.Offset(1,0),0)==null,"closed tether cannot send a movement update");
        var raid=JsonNode.Parse("""
            {"participants":[{"participantId":"outside","participantKind":"character","characterId":"other","raidGroupId":"b"},
            {"participantId":"boss","team":"enemies","focusTargetParticipantId":"outside"},
            {"participantId":"viewer","participantKind":"character","characterId":"me","raidGroupId":"a"},
            {"participantId":"pet","ownerParticipantId":"viewer"},{"participantId":"foreign","ownerParticipantId":"outside"},
            {"participantId":"helper","participantKind":"party_assistant","raidGroupId":"a"}]}
            """)!;
        var scoped=CombatApi.Scope(raid,"me");
        check(scoped.Rows("participants").Select(p=>p.Str("participantId")).SequenceEqual(["boss","viewer","pet","helper"])&&raid.Rows("participants").Count()==6,"raid filters players and pets before laying out party slots");
        check(CombatApi.Focus(scoped,scoped.Rows("participants").First()).Str("participantId")=="outside","cross-group boss focus remains visible without becoming selectable");
        check(CombatApi.Focus(JsonNode.Parse("""{"participants":[{"participantId":"a"},{"participantId":"b"}],"attention":[{"enemyParticipantId":"boss","targetParticipantId":"a","score":1},{"enemyParticipantId":"boss","targetParticipantId":"b","score":11}]}""")!,new JsonObject{["participantId"]="boss"}).Str("participantId")=="b","enemy focus falls back to highest attention");
        check(CombatApi.TerminalError("combat_session_closed")&&!CombatApi.TerminalError("timeout"),"encounter closure and temporary connection loss take different paths");
    }

    private sealed partial class ChatSession
    {
        internal void CheckChat(Action<string,int,int> render){
            Changed();
            var oldGuild=owner.guildState;
            try{
                var info=new JsonObject{["guildId"]="watch",["motd"]="  Meet at the village after sunset.  ",["revision"]=1};
                owner.guildState=new JsonObject{["guild"]=info};
                int Messages()=>history.Values.Count(m=>m.Channel=="guild"&&m.Id.StartsWith("guild-motd:"));
                void Expect(int count,string why){if(Messages()!=count)throw new InvalidOperationException("Guild MOTD "+why);}
                Changed();info["revision"]=2;Changed();Changed();Expect(1,"repeated on refresh");
                render("smoke-guild-motd.png",1440,900);
                string Transcript()=>string.Join(" / ",lines.Children.OfType<TextBlock>().Select(x=>new System.Windows.Documents.TextRange(x.ContentStart,x.ContentEnd).Text));
                if(!Transcript().Contains("[Guild] MOTD: Meet at the village after sunset."))
                    throw new InvalidOperationException("Guild MOTD missing from login chat: "+Transcript()+" (live="+Live+", latest="+latest.Text+")");
                shown.Remove("guild");RenderLines();
                if(Transcript().Contains("MOTD:"))throw new InvalidOperationException("Guild filter");
                shown.Add("guild");info["motd"]="  ";Changed();Expect(1,"blank");
                info["revision"]=3;info["motd"]="Meet at the Tavern.";Changed();Changed();Expect(2,"update");
                info["guildId"]="fox";Changed();Expect(1,"guild switch");
                owner.guildState=null;Changed();Expect(0,"leave");
                owner.guildState=info.Parent;Changed();Expect(1,"rejoin");
            }finally{owner.guildState=oldGuild;Changed();}
            var message=new JsonObject{["messageId"]="say1",["senderCharacterId"]=owner.MyCharacterId,["senderDisplayName"]="Preview",["channel"]="local",["text"]="Ready to go?",["bubbleEligible"]=true};
            Receive("ChatMessageReceived",message);Receive("ChatMessageReceived",message);
            Receive("TellMessageReceived",JsonNode.Parse("""{"messageId":"tell1","conversationId":"dm","senderCharacterId":"preview-visitor","senderDisplayName":"Fellow adventurer","text":"Meet you there."}""")!);
            if(history.Count(x=>x.Key.Item2=="say1")!=1||reply?.Conversation!="dm")throw new InvalidOperationException("Chat duplicate or reply routing.");
            render("smoke-chat.png",1440,900);
            Channels(false);
            var menu=(Border)channelPicker.Child;channelPicker.Child=null;
            menu.HorizontalAlignment=HorizontalAlignment.Center;menu.VerticalAlignment=VerticalAlignment.Center;
            owner.root.Children.Add(menu);Panel.SetZIndex(menu,1600);render("smoke-channel-menu.png",1440,900);
            owner.root.Children.Remove(menu);
            Filter();render("smoke-chat-filter.png",1440,900);
            var filters=TutorialParts(prompt).OfType<CheckBox>().ToArray();
            var prior=shown.ToHashSet();
            void FilterButton(string caption)=>TutorialParts(prompt).OfType<Button>().First(b=>Equals(b.Content,caption))
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            FilterButton("Only");
            if(filters.Count(b=>b.IsChecked==true && !Equals(b.Content,"Show timestamps"))!=1)
                throw new InvalidOperationException("Only should select one chat channel");
            render("smoke-chat-filter-only.png",1440,900);
            FilterButton("Show all");
            if(filters.Any(b=>b.IsChecked!=true && !Equals(b.Content,"Show timestamps")) || !shown.SetEquals(prior))
                throw new InvalidOperationException("Chat filter draft leaked or failed to select all");
            ClosePrompt();
            full=true;Resize();render("smoke-chat-full.png",1440,900);full=false;Resize();
            Select("tell");target=reply;input.Text="private draft";party="";available=[];Changed();
            if(channel!="tell")throw new InvalidOperationException("Party change redirected a private draft.");
            input.Clear();target=reply=null;Select("local");history.Clear();RenderLines();
        }
    }

    private void CheckMultiplayerScreens(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        void Capture(string name)=>render("smoke-"+name+".png",1440,900);
        var member=partyState.At("party").Rows("members").First();
        var oldSocial=socialState;var oldSheet=sheet;
        chat!.CheckChat(render);
        socialState=JsonNode.Parse("""{"self":{"socialCode":"ABCD2345"},"settings":{"globalChatEnabled":false,"clientBadWordFilterEnabled":true,"friendRequestPolicy":"everyone","directMessagePolicy":"friends_only"},"notifications":[{"notificationId":"friend-incoming","notificationType":"friend_request_received","entityId":"q","isRead":false}],"incomingRequests":[{"requestId":"q","identity":{"displayName":"Morgan","socialCode":"ABCD3456"}}]}""");
        UpdateSocialNotice();Capture("social-notice");
        if(displayedNotice?.Id!="friend:q")throw new InvalidOperationException("Friend request notice missing.");
        ClearSocialNotice();dismissedNotices.Add("friend:q");
        tetherState=JsonNode.Parse("""{"targets":[{"characterId":"preview-visitor","canTeleport":true}]}""");
        if(!CanVisitMember(member))throw new InvalidOperationException("Valid party teleport blocked.");
        OpenPanel("Settings");RenderSettings(privacy:true);Capture("privacy");
        var privacySwitches=descendants(panelHosts["Settings"]).OfType<CheckBox>().ToArray();
        foreach(var toggle in privacySwitches){
            toggle.IsChecked=toggle.IsChecked!=true;
            toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }
        Capture("privacy-draft");
        if(socialState.At("settings").Bool("globalChatEnabled") || !socialState.At("settings").Bool("clientBadWordFilterEnabled"))
            throw new InvalidOperationException("Privacy switch applied before save");
        RenderSettings(privacy:true);
        var restored=descendants(panelHosts["Settings"]).OfType<CheckBox>().ToArray();
        if(restored.Single(x=>Equals(x.Content,"Global chat")).IsChecked!=false ||
           restored.Single(x=>Equals(x.Content,"Language filter")).IsChecked!=true)
            throw new InvalidOperationException("Discarded privacy changes were retained");
        ClosePanel("Settings");
        OpenSocial("Party roster");RenderMember(member);Capture("party-travel");
        var original=movement!;var start=map!.Position;
        var visit=JsonNode.Parse("""{"sessionId":"active","anchorCharacterId":"preview-visitor","anchorDisplayName":"Fellow adventurer","anchorLatitude":48,"anchorLongitude":-123,"currentLatitude":48,"currentLongitude":-123,"stateVersion":7,"status":"active"}""")!;
        BindTether(visit);
        if(movement==original||map.Position!=new GeoPoint(48,-123)||CanVisitMember(member))throw new InvalidOperationException("Party travel isolation failed.");
        var stale=visit.DeepClone();stale["stateVersion"]=6;stale["currentLatitude"]=49;
        BindTether(stale);
        if(map.Position.Latitude!=48)throw new InvalidOperationException("Old tether position accepted.");
        EndTether(new JsonObject());
        if(movement!=original||map.Position!=start||tether!=null)throw new InvalidOperationException("Party travel failed to restore outdoor position.");
        RenderSocial("Friend requests");Capture("requests");
        RenderSocial("Safety");Capture("safety");RenderFindPlayer();Capture("find-player");
        ShowPlayer(member,null);Capture("player-actions");Report();Capture("report");ClosePanel("Social");CheckExpansionScreens(Capture,descendants);
        var ghost=new WorldActor("Morgan",map!.Position,"player","other",Ghost:true);
        sheet=JsonNode.Parse("""{"currentClass":{"classId":"priest"},"vitals":{"classResource":{"current":79}}}""");
        if(RemoteActions(ghost).Single(a=>a.Id=="priest_revive").Enabled)throw new InvalidOperationException("Insufficient mana allowed revival.");
        sheet!["vitals"]!["classResource"]!["current"]=80;
        if(!RemoteActions(ghost).Single(a=>a.Id=="priest_revive").Enabled||RemoteActions(ghost with{Ghost=false}).Any(a=>a.Id=="priest_revive"))throw new InvalidOperationException("Revival target policy.");
        sheet=oldSheet;
        guildState=JsonNode.Parse("""{"capabilities":{"canCreate":true},"incomingInvites":[{"guildName":"The Watch","guildTag":"WATCH","inviteId":"123","inviterDisplayName":"Morgan"}]}""");
        OpenGuild();Capture("guild-join");RenderGuild("Create guild");Capture("guild-create");
        guildState=JsonNode.Parse("""
            {"guild":{"guildId":"guild","name":"The Watch","tag":"WATCH","motd":"Meet at the village after sunset.","memberCount":2,"maximumMembers":50,
            "progression":{"level":3,"activePerkSlots":1,"perks":[{"name":"Adventuring","activeSlot":1,"valuePercent":5,"description":"Experience bonus","isUnlocked":true}]},
            "members":[{"characterId":"preview","displayName":"Preview adventurer","role":"owner","level":12,"currentClassId":"warrior","connectionState":"online"},
            {"characterId":"preview-visitor","displayName":"Morgan","role":"member","currentClassId":"priest","level":15,"connectionState":"online"}]},
            "capabilities":{"canEditMotd":true,"canManagePerks":true,"canInvite":true,"canInitiateDisband":true}}
            """);
        foreach(string tab in new[]{"overview","roster","perks","management","message"}){RenderGuild("Guild "+tab);
            if(tab=="roster"){
                root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();
                var icons=descendants(panelHosts["Guild"]).OfType<FrameworkElement>().Where(i=>i.Tag?.ToString()?.Contains("memberArt")==true).SelectMany(descendants).OfType<Image>().ToArray();
                if(icons.Length!=2||icons.Any(i=>i.Source==null)||guildState.At("guild").Rows("members").Any(m=>!icons.Any(i=>i.Source==ClassArt(GuildDoc,m))))
                    throw new InvalidOperationException("Guild member rows must show the Android class artwork.");
            }
            Capture("guild-"+tab);}
        var localOwner=guildState.At("guild").Rows("members").First();
        localOwner["connectionState"]="offline";
        localOwner["characterId"]=MyCharacterId;
        RenderGuild("Guild member",localOwner);Capture("guild-owner-hall");
        if(!descendants(panelHosts["Guild"]).OfType<TextBlock>().Any(t=>t.Text.EndsWith("Online")))
            throw new InvalidOperationException("Active owner shown offline in Guild member.");
        RenderGuild("Guild member",guildState.At("guild").Rows("members").Last());Capture("guild-member");
        ClosePanel("Guild");guildState=tetherState=null;socialState=oldSocial;dismissedNotices.Clear();
    }
}
