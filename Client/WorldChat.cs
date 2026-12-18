using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private ChatSession? chat;
    private sealed partial class ChatSession(MainWindow owner,CancellationToken ct)
    {
        private HubConnection? hub;
        private JsonNode? caps,threads;
        private readonly Dictionary<(string,string),ChatLine> history=[];
        private string channel="local",party="",guild="",presentedMotd="";
        private string[] available=[];
        private TellAddress? target,reply;
        private bool loading,connecting,sending,userSelected,dirty=true;
        private long nextRead,nextConnect,nextExpiry;
        private bool Live=>!ct.IsCancellationRequested&&owner.chat==this;
        private GameApi Api=>owner.api!;
        internal IEnumerable<JsonNode> Conversations=>threads.Rows("conversations").Where(c=>!Hidden(c.Str("counterpartCharacterId")));
        internal int Unread=>threads.Int("totalUnreadCount");
        private string Clean(string s)=>ChatProtocol.Filter(s,owner.socialState.At("settings").Bool("clientBadWordFilterEnabled",true));
        private bool Hidden(string id)=>id!=""&&(owner.socialState.Rows("blocks").Any(i=>i.Str("characterId")==id)||
            owner.socialState.Rows("mutes").Any(i=>i.At("identity").Str("characterId")==id));
        internal void Stop(){channelPicker.IsOpen=false;ClosePrompt();owner.root.Children.Remove(frame);if(hub!=null)_=hub.DisposeAsync();}
        internal void Reload()=>dirty=true;
        internal void Changed(){
            string nextParty=owner.partyState.At("party").Str("partyId"),nextGuild=owner.guildState.At("guild").Str("guildId");
            if(nextParty!=party||nextGuild!=guild){
                if(channel=="party"&&nextParty!=party||channel=="guild"&&nextGuild!=guild)input.Clear();
                foreach(var k in history.Keys.Where(k=>k.Item1=="party"&&nextParty!=party||k.Item1=="guild"&&nextGuild!=guild).ToArray())history.Remove(k);
                if(nextGuild!=guild)presentedMotd="";
                party=nextParty;guild=nextGuild;dirty=true;
            }
            // WorldGroupController.applyGuildSnapshot posts this locally in Guild.
            // A revision alone (roster, perks, etc.) must not repeat the message.
            var snapshot=owner.guildState.At("guild");
            string motd=snapshot.Str("motd").Trim();
            if(guild!=""&&motd!=""&&motd!=presentedMotd){
                int hash=motd.Aggregate(0,(h,c)=>unchecked(h*31+c));
                string id=$"guild-motd:{guild}:{snapshot.Str("revision")}:{hash}";
                history.TryAdd(("guild",id),new("guild",id,"","","MOTD: "+motd,DateTimeOffset.UtcNow,null,"",false,false));
            }
            presentedMotd=motd;
            UpdateChannels();RenderLines();
        }
        void UpdateChannels(){
            var keys=ChatProtocol.Available(caps,party.Length>0);
            if(owner.preview&&owner.indoor is {Tavern:true}&&!keys.Contains("tavern"))keys=[..keys,"tavern"];
            if(channel!="tell"&&input.Text.Length==0&&!available.Contains("party")&&keys.Contains("party"))channel="party";
            else if(!available.Contains("guild")&&keys.Contains("guild")&&!userSelected&&channel=="local"&&input.Text.Length==0)channel="guild";
            else if(input.Text.Length==0&&!keys.Contains(channel)&&!(channel=="tell"&&target!=null))channel=keys.FirstOrDefault()??"local";
            available=keys;UpdateLabel();
        }
        internal void Tick(){
            if(!Live)return;
            long now=Environment.TickCount64;
            if(now>=nextExpiry){
                nextExpiry=now+1000;
                var expired=history.Where(x=>x.Value.Expiry<=DateTimeOffset.UtcNow).Select(x=>x.Key).ToArray();
                foreach(var k in expired)history.Remove(k);
                if(expired.Length>0)RenderLines();
            }
            if(owner.preview)return;
            if(!connecting&&(hub==null||hub.State==HubConnectionState.Disconnected)&&now>=nextConnect)_=Connect();
            if(!loading&&(dirty||now>=nextRead))_=Read();
        }
        private async Task Connect(){
            connecting=true;nextConnect=Environment.TickCount64+15000;
            try{
                if(hub!=null)await hub.DisposeAsync();
                if(!Live)return;
                var connection=await ChatProtocol.Connect(Api,(key,n)=>owner.Dispatcher.BeginInvoke(new Action(()=>{if(Live)Receive(key,n);})),ct);
                if(!Live){await connection.DisposeAsync();return;}
                hub=connection;dirty=true;
                if(owner.indoor!=null)await connection.InvokeAsync("SetSubscriptions",(object)(!owner.indoor.Tavern?new[]{"local"}:new[]{"local","tavern"}),ct);
            }catch(OperationCanceledException){}catch(Exception){if(Live)nextRead=0;}finally{connecting=false;}
        }
        internal void Receive(string key,JsonNode n){
            switch(key){
                case "PartyStateChanged":owner.nextSocialRefresh=DateTime.MinValue;owner.RequestPartySync();dirty=true;return;
                case "PartyMessageReceived":if(party.Length>0&&n.Str("partyId")==party)Add(n,"party");break;
                case "ChatMessageReceived":Add(n,n.Str("channel"),n.Bool("bubbleEligible"));break;
                case "TellMessageReceived":
                    Add(n,"tell");dirty=true;
                    if(!n.Bool("isFromViewer")&&n.Str("senderCharacterId")!=owner.MyCharacterId&&!Hidden(n.Str("senderCharacterId"))){
                        reply=new(n.Str("senderDisplayName"),n.Str("conversationId"),n.Str("senderCharacterId"));
                        if(channel=="tell"&&target?.Conversation==reply.Conversation&&!collapsed&&shown.Contains("tell")&&owner.IsActive&&!owner.CombatOwnsInput)_=MarkRead(reply.Conversation!);
                    }
                    break;
                default:dirty=true;return;
            }
            RenderLines();
        }
        void Add(JsonNode n,string key,bool bubble=false){
            if(!ChatProtocol.Channels.ContainsKey(key)||key=="guild"&&guild==""||key=="party"&&party=="")return;
            var m=ChatLine.Read(n,key);var id=(key,m.Id);
            if(m.Id==""||Hidden(m.Sender)||m.Expiry<=DateTimeOffset.UtcNow)return;
            if(history.TryGetValue(id,out var old)&&old.Removed&&!m.Removed)return;
            bool fresh=!history.ContainsKey(id);history[id]=m;
            if(bubble&&fresh&&key=="local"&&!m.Removed&&m.Sender!="")owner.indoor?.Chatter?.PlayerSpoke(m.At);
            if(shown.Contains(key)&&bubble&&fresh&&key=="local"&&!m.Removed&&m.Sender!="")owner.map?.Say(m.Sender==owner.MyCharacterId?"":m.Sender,Clean(m.Text),owner.indoor!=null);
            if(history.Count>600)foreach(var row in history.OrderBy(p=>p.Value.At).Take(100).ToArray())history.Remove(row.Key);
        }
        private async Task Read(){
            loading=true;dirty=false;var partyId=party;var guildId=guild;
            try{
                var next=await Api.GetAsync("/api/game/chat/capabilities",ct);
                if(!Live)return;
                caps=next.At("capabilities")??next;UpdateChannels();
                async Task Load(string key){
                    string path=key switch{"party"=>"/api/game/party/chat?limit=100","tell"=>"/api/game/chat/tell/conversations?limit=100",_=>"/api/game/chat/history?channel="+key+"&limit=100"};
                    try{
                        var data=await Api.GetAsync(path,ct);
                        if(!Live||key=="party"&&partyId!=party||key=="guild"&&guildId!=guild)return;
                        if(key=="tell"){
                            threads=data;lastRender="";
                            foreach(var t in Conversations)if(t.At("lastMessage") is {} last)Add(last,"tell");
                            if(owner.socialScene=="Private messages"&&owner.panels.ContainsKey("Social"))owner.RenderSocial("Private messages");
                        }else foreach(var n in data.Rows("messages"))Add(n,key);
                    }catch(OperationCanceledException){}catch(Exception){if(Live)nextRead=Environment.TickCount64+6000;}
                }
                nextRead=Environment.TickCount64+(owner.indoor!=null?4000:hub?.State==HubConnectionState.Connected?45000:6000);
                await Task.WhenAll(available.Select(Load));
                if(Live)RenderLines();
            }catch(OperationCanceledException){}catch(Exception){nextRead=Environment.TickCount64+8000;}
            finally{loading=false;}
        }
        internal void Tell(TellAddress address){
            if(sending)return;
            target=address;Select("tell");
            var thread=Conversations.FirstOrDefault(x=>x.Str("conversationId")==address.Conversation||!string.IsNullOrEmpty(address.Character)&&x.Str("counterpartCharacterId")==address.Character);
            if(thread!=null)target=TellAddress.From(thread);
            UpdateLabel();if(!string.IsNullOrEmpty(target.Conversation)&&!owner.preview)_=OpenThread(target.Conversation);
            BeginTyping();
        }
        async Task OpenThread(string id){
            try{
                var result=await Api.GetAsync("/api/game/chat/tell/conversations/"+Uri.EscapeDataString(id)+"/history?limit=100",ct);
                if(!Live||target?.Conversation!=id||channel!="tell")return;
                foreach(var n in result.Rows("messages"))Add(n,"tell");
                RenderLines();if(!collapsed&&shown.Contains("tell"))await MarkRead(id);
            }catch(OperationCanceledException){}catch(Exception ex){if(Live)Status(ex.Message);}
        }
        async Task MarkRead(string id){
            if(id.Length==0||owner.preview)return;
            try{await Api.PostAsync("/api/game/chat/tell/conversations/"+Uri.EscapeDataString(id)+"/read",ct:ct);dirty=true;}
            catch(OperationCanceledException){}catch(Exception ex){if(Live)Status(ex.Message);}
        }
        internal void Status(string text){
            Add(new JsonObject{["messageId"]=Guid.NewGuid().ToString(),["text"]=text},"system");RenderLines();
        }
        async Task Send(){
            if(sending||!Live||input.Text.Trim()=="")return;
            if(owner.preview){Status("Local preview. No message sent.");return;}
            try{
                var post=ChatPost.Parse(input.Text,channel,target,reply);
                if(post.Channel=="tell"&&Hidden(post.Target?.Character??""))throw new InvalidOperationException("This player is blocked or muted.");
                if(!available.Contains(post.Channel))throw new InvalidOperationException(ChatProtocol.Channels[post.Channel].Title+" is unavailable here.");
                sending=true;input.IsReadOnly=true;
                var sentParty=party;var sentGuild=guild;
                var response=await post.Send(Api,ct);
                if(!Live||post.Channel=="party"&&party!=sentParty||post.Channel=="guild"&&guild!=sentGuild)return;
                var result=ChatProtocol.Accepted(response,post.Channel);var accepted=result.At("message")!;
                Add(accepted,post.Channel,post.Channel=="local");
                if(post.Channel=="tell"){
                    target=result.At("conversation") is {} t?TellAddress.From(t):post.Target;Select("tell");dirty=true;
                }
                input.Clear();RenderLines();UpdateLabel();if(input.IsKeyboardFocused)owner.Focus();
            }catch(OperationCanceledException){}catch(Exception ex){if(Live){Status(ex.Message);owner.ShowInteractionNotice(ex.Message);}}
            finally{sending=false;input.IsReadOnly=false;}
        }
    }
}
