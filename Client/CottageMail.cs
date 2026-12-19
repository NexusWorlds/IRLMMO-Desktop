using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    const string MailApi="/api/game/mail";
    static JsonNode MailData(JsonNode root)=>root.At("mail")??root;
    async Task OpenMailbox(IndoorView view,JsonNode service){
        if(view.Editing||!view.CanReach(service))return;
        if(preview){RenderMailFolder(view,PreviewMail(),"inbox");return;}
        await HousingRequest(view,async ct=>{
            var root=await api!.PostAsync(HomeApi+"/services/"+Uri.EscapeDataString(service.Str("anchorId"))+"/interact",new{instanceId=view.Local.Id},ct);
            var interaction=root.At("interaction")??root;
            if(!interaction.Bool("isLive")||interaction.Str("interactionKind")!="open_mailbox")
                return ()=>{ClosePanel("Housing");ShowInteractionNotice(interaction.Str("message","Mailbox unavailable."));};
            return ()=>_=MailFolder(view);
        },()=>_=OpenMailbox(view,service));
    }
    Action? mailRefresh;
    long mailRefreshAt;
    static string MailTime(string value)=>DateTimeOffset.TryParse(value,out var date)?date.ToLocalTime().ToString("MMM d, h:mm tt"):value;
    static string MailSubject(JsonNode m)=>string.IsNullOrWhiteSpace(m.Str("subject"))?"(No subject)":m.Str("subject");
    Task MailFolder(IndoorView view,string folder="inbox"){
        if(preview){RenderMailFolder(view,PreviewMail(),folder);return Task.CompletedTask;}
        return HousingRequest(view,async ct=>{
            var data=MailData(await api!.GetAsync(MailApi+"/messages?folder="+folder+"&limit=50",ct));
            return ()=>RenderMailFolder(view,data,folder);
        },()=>_=MailFolder(view,folder));
    }
    void RenderMailFolder(IndoorView view,JsonNode data,string folder){
        bool inbox=folder=="inbox";
        if(inbox&&!preview)ApplyInbox(data);
        var form=new WindowForm(catalog,"ui242");
        var list=new StackPanel();
        var tabs=form.Bind(new UniformGrid{Columns=2},"tabs");
        foreach(bool first in new[]{true,false}){
            string role=first==inbox?"selectedTab":"tab";
            var tab=form.Action(role,first?"Inbox":"Sent",()=>_=MailFolder(view,first?"inbox":"sent"),false);
            var gap=Math.Max(0,-form.Part(role).Num("w"));
            tab.Margin=new Thickness(first?0:gap,0,first?gap:0,0);tabs.Children.Add(tab);
        }
        tabs.Tag="mail_tabs";list.Children.Add(tabs);
        var messages=data.Rows("messages").ToArray();
        list.Children.Add(form.Text("status",(inbox?data.Int("unreadCount")+" unread":messages.Length+" sent")+" • updates automatically"));
        if(messages.Length==0)list.Children.Add(form.Card(form.Text("detail",inbox?"New player mail, returned attachments, and Gold will appear here automatically.":"Mail you send will appear here.",false)));
        foreach(var m in messages){
            var body=new StackPanel();
            body.Children.Add(form.Text("cardTitle",(inbox&&!m.Bool("isRead")?"● ":"")+SafeName(MailSubject(m)),false));
            body.Children.Add(form.Text("detail",inbox?"From "+SafeName(m.Str("senderName")):"To "+SafeName(m.Str("recipientName")),false));
            var lines=m.Int("unclaimedItemLines");var gold=m.Long("unclaimedGold");
            var info=MailTime(m.Str("sentAt"))+(lines>0?$" • {lines} item line"+(lines==1?"":"s"):"")+(gold>0?$" • {gold} Gold":"")+(m.Str("mailKind")=="return"?" • Return mail":"");
            body.Children.Add(form.Text("detail",info,false));
            if(m.Bool("hasUnclaimedValue"))body.Children.Add(form.Text("status","Unclaimed value",false));
            var card=form.Bind(new Button{Content=body},"card");card.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            card.Padding=new Thickness(12,8,12,8);
            card.Click+=(_,_)=>{if(preview)RenderMail(view,m);else _=MailDetail(view,m.Str("mailId"));};
            card.Tag="mail_message";list.Children.Add(card);
        }
        var compose=form.Action("primary","Compose Mail",()=>_=ComposeMail(view));
        compose.Tag="mail_compose";list.Children.Add(compose);
        list.Children.Add(form.Text("detail","Ordinary mail expires after 30 days. Unclaimed items and Gold return once in non-expiring return mail.",false));
        HousingPanel("ui242",inbox?"HOME MAILBOX":"SENT MAIL",list,form);
        if(inbox)ModalLesson("Housing","mailbox","first_mailbox");
        if(preview)return;
        mailRefreshAt=Environment.TickCount64+15000;
        mailRefresh=async ()=>{
            mailRefreshAt=Environment.TickCount64+15000;
            if(worldLifetime==null||!list.IsLoaded||view!=indoor)return;
            var ct=worldLifetime.Token;
            try{
                var fresh=MailData(await api!.GetAsync(MailApi+"/messages?folder="+folder+"&limit=50",ct));
                if(!ct.IsCancellationRequested&&!housingBusy&&list.IsLoaded&&view==indoor&&!JsonNode.DeepEquals(data,fresh))RenderMailFolder(view,fresh,folder);
            }catch(Exception){ /* Leave the last successful folder visible until the next refresh. */ }
        };
    }
    Task MailDetail(IndoorView view,string id,string? action=null,JsonNode? message=null,string[]? ids=null)=>HousingRequest(view,async ct=>{
        string path=MailApi+"/messages/"+Uri.EscapeDataString(id);
        object Version(JsonNode? m)=>new{clientActionId=Guid.NewGuid(),expectedMailRowVersion=m.Long("rowVersion")};
        if(action!=null){
            var clientActionId=Guid.NewGuid();long expectedMailRowVersion=message.Long("rowVersion");
            object body=Version(message);
            if(action=="claim-items"){
                var bag=await api!.GetAsync(BagApi,ct);
                body=new{clientActionId,expectedMailRowVersion,expectedInventoryRowVersion=GameplayActions.Version(bag.At("grid"),"rowVersion"),attachmentIds=ids};
            }else if(action=="claim-gold"){
                var economy=await api!.GetAsync(HomeApi+"/floor-plans",ct);
                body=new{clientActionId,expectedMailRowVersion,expectedGoldRowVersion=GameplayActions.Version(economy.At("catalogue")??economy,"goldRowVersion")};
            }
            await api!.PostAsync(path+"/"+action,body,ct);
            if(action=="delete")return ()=>_=MailFolder(view,message.Str("folder","inbox"));
            if(!ct.IsCancellationRequested){ClosePanel("Inventory");RefreshFurniture(view);_=RefreshGoldAsync(true);}
        }
        var data=MailData(await api!.GetAsync(path,ct));
        if(data.Str("folder")=="inbox"&&data.At("readAt")==null){
            try{data=MailData(await api.PostAsync(path+"/read",Version(data),ct));}catch(ApiException){ }
        }
        return ()=>RenderMail(view,data);
    },()=>_=MailFolder(view));
    Border MailTile(WindowForm form,int index,JsonNode? item,int count,bool bag=false){
        var tile=form.Bind(new Border{Height=bag?72:82,Margin=new Thickness(3),Padding=new Thickness(2)},"tile"+(index%5),false);
        if(item==null){
            var empty=form.Text("detail","Empty",false);empty.TextAlignment=TextAlignment.Center;
            tile.Child=empty;return tile;
        }
        tile.BorderBrush=UiCatalog.Brush(null,"",ItemFrameColor(item));
        var label=item.Str("itemName",item.Str("name"));
        var body=new StackPanel();
        body.Children.Add(new Image{Source=ItemArt("Inventory",item),Height=bag?35:40});
        var text=form.Text("detail",label+(count>1?" ×"+count:"")+(item.Bool("isClaimed")?" • Claimed":""),false);
        text.TextAlignment=TextAlignment.Center;text.MaxHeight=bag?27:34;body.Children.Add(text);
        tile.Child=body;tile.ToolTip=text.Text;
        return tile;
    }
    void RenderMail(IndoorView view,JsonNode message){
        string id=message.Str("mailId"),folder=message.Str("folder","inbox");
        bool incoming=folder=="inbox";
        var form=new WindowForm(catalog,"ui318");
        var rows=new StackPanel();
        rows.Children.Add(form.Text("status",incoming?"Delivered to your Inbox":"Sent mail"));
        rows.Children.Add(form.Action("secondary",incoming?"‹ Back to Inbox":"‹ Back to Sent",()=>_=MailFolder(view,folder)));
        var body=new StackPanel();
        body.Children.Add(form.Text("cardTitle",SafeName(MailSubject(message)),false));
        void Line(string value)=>body.Children.Add(form.Text("detail",value,false));
        Line("From "+SafeName(message.Str("senderName"))+" • To "+SafeName(message.Str("recipientName")));
        Line(MailTime(message.Str("sentAt")));
        if(message.Str("mailKind")=="return")Line("Returned mail • does not expire");
        if(message.Str("expiresAt")!="")Line("Expires "+MailTime(message.Str("expiresAt")));
        body.Children.Add(form.Text("body",message.Str("body")==""?"(No message text)":SafeName(message.Str("body"))));
        rows.Children.Add(form.Card(body));
        long gold=message.Long("goldAmount",0);
        if(gold>0){
            rows.Children.Add(form.Text("section","Incoming Gold"));
            rows.Children.Add(form.Text("cardTitle",gold+" Gold"+(message.Bool("isGoldClaimed")?" • Claimed":""),false));
            if(incoming&&!message.Bool("isGoldClaimed"))rows.Children.Add(form.Action("primary","Claim Gold",()=>_=MailDetail(view,id,"claim-gold",message)));
        }
        rows.Children.Add(form.Text("section","Items"));
        var grid=form.Bind(new UniformGrid{Columns=3},"grid");
        var lines=message.Rows("attachments").ToArray();
        for(int i=0;i<6;i++){
            var line=lines.FirstOrDefault(x=>x.Int("lineNumber",Array.IndexOf(lines,x)+1)==i+1);
            grid.Children.Add(MailTile(form,i,line,line.Int("quantity")));
        }
        rows.Children.Add(grid);
        var available=lines.Where(l=>!l.Bool("isClaimed")).Select(l=>l.Str("attachmentId")).ToArray();
        if(incoming&&available.Length>0)rows.Children.Add(form.Action("primary","Claim All Items",()=>_=MailDetail(view,id,"claim-items",message,available)));
        if(incoming&&message.Str("mailKind")=="player"&&message.Str("senderCharacterId")!=""&&message.Str("senderSocialCode")!="")
            rows.Children.Add(form.Action("primary","Reply",()=>_=ComposeMail(view,message)));
        if(incoming&&!message.Bool("hasUnclaimedValue")&&available.Length==0&&(gold==0||message.Bool("isGoldClaimed")))
            rows.Children.Add(form.Action("secondary","Delete Mail",()=>HomeConfirm("Delete mail?","This removes the message from your Inbox.","Delete",()=>_=MailDetail(view,id,"delete",message),"ui886")));
        HousingPanel("ui318","OPEN MESSAGE",rows,form);
    }
    static int MailEligible(JsonNode item){
        static string Key(string s)=>s.Trim().ToLowerInvariant().Replace('-','_').Replace(' ','_');
        return item.At("containerSlot")!=null&&Key(item.Str("bindingRule")) is "unbound" or "bind_on_equip"&&
            Key(item.Str("bindingStatus"))=="unbound"&&item.Int("reservedQuantity")==0&&Key(item.Str("itemType"))!="companion"&&
            Key(item.Str("category"))!="companions"?TradeDraft.Eligible(item):0;
    }
    Task ComposeMail(IndoorView view,JsonNode? reply=null){
        if(preview){RenderCompose(view,ExampleBag(),reply);return Task.CompletedTask;}
        return HousingRequest(view,async ct=>{
            var bag=await api!.GetAsync(BagApi,ct);
            return ()=>RenderCompose(view,bag,reply);
        },()=>_=ComposeMail(view,reply));
    }
    void RenderCompose(IndoorView view,JsonNode bag,JsonNode? reply=null){
        var form=new WindowForm(catalog,"ui322");
        var list=new StackPanel();
        var status=form.Text("status","Choose a player by name. The server validates the recipient and postage when you send.",false);
        list.Children.Add(status);list.Children.Add(form.Action("secondary","‹ Back to Inbox",()=>_=MailFolder(view)));
        list.Children.Add(form.Text("ui221Body","Recipient"));
        var query=form.Input(list,"ui222Body","Player name",24,reply.Str("senderName"));
        var results=new StackPanel();list.Children.Add(results);
        string code=reply.Str("senderSocialCode"),character=reply.Str("senderCharacterId");
        int generation=0;
        void Select(string name,string social,string id){
            query.Text=name;generation++;code=social;character=id;
            results.Children.Clear();results.Children.Add(form.Text("section",SafeName(name)+" • #"+social,false));
        }
        if(reply!=null)Select(query.Text,code,character);
        query.TextChanged+=async (_,_)=>{
            int current=++generation;character=code="";results.Children.Clear();
            string term=query.Text.Trim();
            if(term.Length<2||preview||worldLifetime==null)return;
            var ct=worldLifetime.Token;
            bool Active()=>!ct.IsCancellationRequested&&current==generation&&view==indoor&&list.IsLoaded;
            try{
                await Task.Delay(280,ct);if(!Active())return;
                var data=MailData(await api!.GetAsync(MailApi+"/recipients/search?query="+Uri.EscapeDataString(term)+"&limit=12",ct));
                if(!Active())return;
                foreach(var (group,label) in new[]{("friend","Friends"),("guildmate","Guildmates"),("online","Online"),("directory","Player directory")}){
                    var matches=data.Rows("matches").Where(m=>m.Str("matchGroup","directory")==group).ToArray();
                    if(matches.Length==0)continue;
                    results.Children.Add(form.Text("section",label,false));
                    foreach(var m in matches)results.Children.Add(form.Action("secondary",SafeName(m.Str("characterName"))+"   #"+m.Str("socialCode"),
                        ()=>Select(m.Str("characterName"),m.Str("socialCode"),m.Str("characterId"))));
                }
                if(results.Children.Count==0)results.Children.Add(form.Text("body","No matching characters.",false));
            }catch(Exception){if(Active())results.Children.Add(form.Text("body","Recipient search unavailable.",false));}
        };
        list.Children.Add(form.Text("ui223Body","Message"));
        string subject=reply.Str("subject");
        if(reply!=null&&!subject.StartsWith("Re:",StringComparison.OrdinalIgnoreCase))subject="Re: "+subject;
        var title=form.Input(list,"ui224Body","Subject (80 characters)",80,subject);
        var text=form.Input(list,"ui225Body","Message (1,000 characters)",1000,"",true);
        var header=form.Text("ui226Body","");list.Children.Add(header);
        var slots=form.Bind(new UniformGrid{Columns=3},"grid");list.Children.Add(slots);
        var gold=form.Input(list,"input","Gold to attach (optional)",19);
        var actions=new UniformGrid{Columns=2};
        var postage=form.Text("section","",false);
        var selection=new (JsonNode? Item,int Count)[6];
        string? fingerprint=null;Guid actionId=default;
        var send=form.Action("primary","Send",Send);send.Margin=new Thickness(0,8,8,0);
        actions.Children.Add(send);actions.Children.Add(postage);list.Children.Add(actions);
        list.Children.Add(form.Text("section","Your Inventory — drag items into the six mail slots"));
        var inventory=form.Bind(new UniformGrid{Columns=4},"grid");list.Children.Add(inventory);
        list.Children.Add(form.Text("body","Items and Gold move only if the server accepts the send. No extra confirmation window is used.",false));
        var items=bag.Rows("entries").Where(x=>x.At("containerSlot")!=null&&!x.Bool("isEquipped")).ToArray();
        bool CanAdd(JsonNode item)=>MailEligible(item)>0&&!selection.Any(s=>s.Item?.Str("inventoryItemId")==item.Str("inventoryItemId"));
        void Add(JsonNode item,int index){
            if(index<0||selection[index].Item!=null||!CanAdd(item))return;
            int max=MailEligible(item);
            if(max==1){selection[index]=(item,1);Redraw();return;}
            var input=new TextBox{Text="1",Foreground=Brushes.White,MaxLength=9};
            TradeQuestion("ui963",()=>{
                if(!list.IsLoaded||!CanAdd(item))return;
                selection[index]=(item,int.TryParse(input.Text,out int qty)?Math.Clamp(qty,1,max):1);Redraw();
            },item.Str("name"),"Choose 1 to "+max+".",input,"ServicePrompts.editor.json","Set");
        }
        void Redraw(){
            int count=selection.Count(s=>s.Item!=null);
            header.Text=$"Attachments ({count}/6)";postage.Text=$"Postage   {5+count} Gold";
            slots.Children.Clear();inventory.Children.Clear();
            for(int i=0;i<6;i++){
                int index=i;var (item,n)=selection[i];var tile=MailTile(form,i,item,n);
                if(item!=null){
                    tile.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;selection[index]=default;Redraw();};
                    DragSource(tile,"mail.return",new ItemDrag(bag,item));
                }else DropTarget<ItemDrag>(tile,"mail.item",d=>d.Data==bag&&CanAdd(d.Item),d=>Add(d.Item,index));
                slots.Children.Add(tile);
            }
            int capacity=Math.Clamp(Math.Max(bag.At("grid").Int("capacitySlots"),items.Select(x=>x.Int("containerSlot")+1).DefaultIfEmpty(0).Max()),24,2000);
            for(int i=0;i<capacity;i++){
                var item=items.FirstOrDefault(x=>x.Int("containerSlot")==i);
                var tile=MailTile(form,i,item,item.Int("quantity"),true);
                if(item!=null&&CanAdd(item)){
                    tile.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;Add(item,Array.FindIndex(selection,s=>s.Item==null));};
                    DragSource(tile,"mail.item",new ItemDrag(bag,item));
                }else if(item!=null)tile.Opacity=.45;
                inventory.Children.Add(tile);
            }
        }
        DropTarget<ItemDrag>(inventory,"mail.return",d=>d.Data==bag,d=>{
            int index=Array.FindIndex(selection,s=>s.Item==d.Item);
            if(index>=0){selection[index]=default;Redraw();}
        });
        Redraw();HousingPanel("ui322","COMPOSE MAIL",list,form);
        async void Send(){
            if(housingBusy||preview||worldLifetime==null||view!=indoor)return;
            void Error(string message){status.Text=message;status.BringIntoView();}
            if(character==""||code==""){Error("Choose an exact player from the matching name list.");return;}
            if(!long.TryParse(string.IsNullOrWhiteSpace(gold.Text)?"0":gold.Text,out long attachedGold)||attachedGold<0){Error("Enter a valid whole-number Gold amount.");return;}
            var attachments=new JsonArray();
            foreach(var (item,quantity) in selection){
                if(item==null)continue;
                if(quantity<1||quantity>MailEligible(item)){Error("Review your attachments.");return;}
                attachments.Add(new JsonObject{["inventoryItemId"]=item.Str("inventoryItemId"),["quantity"]=quantity,["expectedItemRowVersion"]=item.Long("rowVersion")});
            }
            if(string.IsNullOrWhiteSpace(title.Text)&&string.IsNullOrWhiteSpace(text.Text)&&attachedGold==0&&attachments.Count==0){
                Error("Add a message, item, or Gold before sending.");return;
            }
            var command=new JsonObject{["targetSocialCode"]=code,["expectedTargetCharacterId"]=character,
                ["subject"]=title.Text,["body"]=text.Text,["attachedGold"]=attachedGold,["items"]=attachments};
            var key=command.ToJsonString();
            if(key!=fingerprint){fingerprint=key;actionId=Guid.NewGuid();}
            var ct=worldLifetime.Token;housingBusy=true;list.IsEnabled=false;
            bool Current()=>!ct.IsCancellationRequested&&view==indoor&&list.IsLoaded;
            bool sent=false;
            try{
                var recipient=MailData(await api!.GetAsync(MailApi+"/recipient?socialCode="+Uri.EscapeDataString(code)+"&characterId="+Uri.EscapeDataString(character),ct));
                if(!Current())return;
                if(recipient.Str("characterId")!=character||recipient.Str("socialCode")!=code){Error("Select the recipient again.");return;}
                command["expectedRecipientProfileRevision"]=recipient.Long("profileRevision");
                var quote=MailData(await api.PostAsync(MailApi+"/quote",command,ct));
                if(!Current())return;
                if(quote.Rows("items").FirstOrDefault(x=>!x.Bool("eligible")) is {} denied){Error(denied.Str("eligibilityReason","Check attachments."));return;}
                if(quote.Long("senderGoldBalance")<quote.Long("totalGoldRequired")){Error("Insufficient Gold including postage.");return;}
                command["clientActionId"]=actionId.ToString();
                command["expectedSenderGoldRowVersion"]=GameplayActions.Version(quote,"senderGoldRowVersion");
                command["expectedSenderInventoryRowVersion"]=GameplayActions.Version(quote,"senderInventoryRowVersion");
                await api.PostAsync(MailApi+"/send",command,ct);sent=Current();
            }catch(Exception ex){if(Current())Error(ex is ApiException?ex.Message:"Could not confirm delivery. Check Sent before retrying.");}
            finally{if(!ct.IsCancellationRequested)housingBusy=false;list.IsEnabled=true;}
            if(sent){ClosePanel("Inventory");RefreshFurniture(view);_=RefreshGoldAsync(true);await MailFolder(view,"sent");}
        }
    }
}
