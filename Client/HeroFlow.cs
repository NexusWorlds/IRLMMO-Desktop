using System.IO;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    HeroFlow? heroFlow;
    string? heroTestDirectory;

    void StartHero(JsonNode account,JsonNode roster,JsonNode? target,bool home=false,bool deleting=false){
        if(api is not {SignedIn:true} client||heroFlow!=null||sessionOverlay!=null)return;
        if(target!=null&&(target.Str("characterId")==""||!roster.Rows("characters").Contains(target)))return;
        heroFlow=new HeroFlow(this,client,account,roster,target,home,false);
        if(deleting)heroFlow.Confirm(false);else heroFlow.Load();
    }

    void OpenWorldHero(){
        if(heroFlow!=null||api is not {SignedIn:true} client||character==null||MyCharacterId==""||tradePrompt!=null||CombatOwnsInput)return;
        held.Clear();
        heroFlow=new HeroFlow(this,client,new JsonObject(),new JsonObject(),character,false,true);
        heroFlow.Load();
    }

    sealed partial class HeroFlow(MainWindow host,GameApi client,JsonNode account,JsonNode roster,JsonNode? target,bool home,bool world)
    {
        const string Book="Adventurers.editor.json";
        const string Prompts="AccountPrompts.editor.json";
        readonly string user=client.UserId,session=client.SessionId,id=target.Str("characterId");
        readonly int generation=host.worldGeneration;
        readonly HeroDeletion journal=new(client,client.IsOfflineFixture?host.heroTestDirectory??Path.Combine(Path.GetTempPath(),"IRLMMO-hero-tests"):null);
        JsonNode currentRoster=roster;
        JsonNode? hero=target;
        FrameworkElement? overlay,underlay;
        bool confirmOpen,needsRefresh;
        internal bool Busy {get;private set;}
        bool Current=>host.heroFlow==this&&host.api==client&&!host.closing&&client.SignedIn&&client.UserId==user&&client.SessionId==session&&
            (!world||host.worldGeneration==generation&&host.MyCharacterId==id);
        CancellationToken Token=>world&&host.worldLifetime!=null?host.worldLifetime.Token:host.appLifetime.Token;
        bool Creating=>id=="";
        string PathForHero=>"/api/game/characters/"+Uri.EscapeDataString(id);
        JsonNode Node(string key)=>host.catalog.Node(Book,key)!;
        SharedUi Skin(JsonNode frame)=>new(host.catalog,Book,"Phone",frame.Str("when"));

        void Unmount(){
            if(underlay!=null)underlay.IsEnabled=true;
            underlay=null;
            if(overlay!=null&&host.tradePrompt==overlay){
                host.promptDismissed=null;host.CloseTradePrompt();
            }
            overlay=null;confirmOpen=false;
        }
        internal void Close(){
            if(host.heroFlow!=this)return;
            host.heroFlow=null;Unmount();
        }
        internal void Back(){
            if(!Current||Busy)return;
            bool cancel=confirmOpen;
            if(needsRefresh&&!world){
                Close();client.ClearSession();
                _=host.ShowLoginAsync(notice:"Sign in again to refresh your adventurers.");
                return;
            }
            Close();
            if(world||cancel)return;
            if(home)host.ShowGameHome(account,currentRoster);
            else host.ChooseAdventurer(account,currentRoster);
        }
        void Present(SharedUi ui,JsonNode frame,bool prompt=false){
            Unmount();
            if(prompt||world){
                if(prompt)underlay=host.root.Children.OfType<FrameworkElement>().LastOrDefault();
                if(underlay!=null)underlay.IsEnabled=false;
                host.ShowPrompt(ui,frame);overlay=host.tradePrompt;confirmOpen=prompt;
                host.promptDismissed=Close;
            }else{
                host.AccountBackground();
                var b=ui.Box(frame,PhoneW,PhoneH)!.Value;
                host.MountAccountPage(ui.Build(frame,b.Width,b.Height));
            }
        }
        void State(string title,string message,Action? retry=null){
            var frame=Node(retry==null?"adventurerState0x1":"adventurerState1x1");
            var ui=Skin(frame);
            ui.Values["ui.heading"]=title;ui.Values["ui.message"]=message;
            ui.Actions["ui.close"]=Back;
            if(retry==null)ui.Disabled.Add("ui.close");else ui.Actions["ui.retry"]=retry;
            var row=frame.Rows("children").Single(x=>x.Str("binding")=="ui.list").Rows("children").First();
            var text=SharedUi.Text(row,message);
            text.Measure(new Size(PhoneW-56,double.PositiveInfinity));
            ui.Heights[row.Str("id")]=Math.Max(row.Num("h"),text.DesiredSize.Height+12);
            Present(ui,frame);
        }
        void Request(string title,string message,Func<Task> work,Action retry){
            if(!Current||Busy)return;
            Busy=true;State(title,message);
            _=Execute();
            async Task Execute(){
                try{await work();}
                catch(Exception e){
                    if(!Current)return;
                    string detail=e is ApiException or InvalidDataException?e.Message:"The server response could not be confirmed. Refresh before trying again.";
                    if(needsRefresh&&!world)detail+=" Try again to refresh your characters, or close to return to sign in.";
                    State(title+" unavailable",detail,retry);
                }finally{Busy=false;}
            }
        }
        async Task<JsonNode> Roster(){
            var result=await client.GetAsync("/api/game/characters",Token);
            if(!Current)throw new OperationCanceledException();
            if(result.Str("userId",user)!=user||result.At("characters") is not JsonArray)
                throw new InvalidDataException("The server did not return this account's roster.");
            journal.Reconcile(result);
            return result;
        }
        internal void Load(){
            Request(Creating?"Create adventurer":"Customize character",Creating?"Loading available starting classes.":"Loading character appearance.",async()=>{
                JsonNode? appearance;
                if(world&&host.sheet.At("character").At("baseAppearance") is JsonObject original&&host.sheet.Str("characterId")==id){
                    appearance=original;
                }else{
                    currentRoster=await Roster();
                    if(Creating){
                        var limit=currentRoster.Int("maximumCharacters",3);
                        if(currentRoster.Rows("characters").Count()>=limit)throw new InvalidDataException($"This account already has the maximum of {limit} characters.");
                        classes=currentRoster.Rows("startingClasses").Where(c=>c.Str("classId")!="").ToArray();
                        if(classes.Length==0)throw new InvalidDataException("The server is not currently offering any starting classes.");
                    }else{
                        hero=currentRoster.Rows("characters").FirstOrDefault(c=>c.Str("characterId")==id);
                        if(hero==null||world&&SelectedAdventurer(currentRoster)!=hero)throw new InvalidDataException("This adventurer is no longer available.");
                    }
                    appearance=hero.At("appearance")??hero.At("baseAppearance");
                }
                if(!Current)return;
                model=new HeroAppearance(appearance);Editor();
            },Load);
        }
        async Task Refresh(bool toHome,string message){
            if(world){
                await host.RefreshGameplayAsync(generation,Token,null);
                if(Current){Close();host.chat?.Status(message);}
                return;
            }
            var me=await client.GetAsync("/api/auth/me",Token);
            if(!Current||me.Str("userId",user)!=user||me.Str("currentSessionId",session)!=session)throw new InvalidDataException("The account changed.");
            var latest=await Roster();
            if(!Current)return;
            host.assistantSession=session;host.assistantAccess=AssistantAccess.From(me,session);
            host.dungeonStaffSession=VerifiedDungeonStaff(me,session)?session:"";
            Close();
            if(toHome)host.ShowGameHome(me,latest,message);else host.ChooseAdventurer(me,latest,message);
        }
        void Reload(bool toHome)=>Request("Adventurers","Refreshing your characters.",()=>Refresh(toHome,""),()=>Reload(toHome));

        void Commit(){
            if(!Current||Busy)return;
            string trimmed=name.Trim();
            var appearance=model.Data.DeepClone();
            bool toHome=Creating||home;
            var option=Creating?classes[classIndex]:null;
            Request(Creating?"Creation":"Appearance",Creating?$"Creating {trimmed} as {option.Str("name")}.":$"Saving {hero.Str("name")}'s appearance.",async()=>{
                JsonNode result;
                needsRefresh=true;
                try{
                    result=Creating?await client.PostAsync("/api/game/characters",new{name=trimmed,startingClassId=option.Str("classId"),appearance},Token)
                        :await client.SendAsync(HttpMethod.Put,PathForHero+"/appearance",new{appearance},ct:Token);
                }catch(ApiException ex) when((int)ex.Status is 400 or 409 or 422){
                    needsRefresh=false;
                    if(Current)State(Creating?"Creation unavailable":"Appearance unavailable",ex.Message,()=>Editor(Creating));
                    return;
                }
                if(!Current)return;
                var updated=result.At("character");
                if(updated.Str("characterId")==""||!Creating&&updated.Str("characterId")!=id)
                    throw new InvalidDataException("The character update could not be confirmed. Refresh your characters.");
                if(world)host.character=updated!.DeepClone();
                await Refresh(toHome,result.Str("message","Character updated."));
            },()=>Reload(toHome));
        }

        internal void Confirm(bool final){
            if(Busy||!Current||hero==null||string.IsNullOrWhiteSpace(hero.Str("name")))return;
            var expected=hero.Str("name");
            var frame=host.catalog.Node(Prompts,final?"ui704":"ui619")!.DeepClone();
            var ui=new SharedUi(host.catalog,Prompts,"Phone",frame.Str("when"));
            var input=final?new TextBox{IsUndoEnabled=false,Foreground=Brushes.White,CaretBrush=Brushes.White}:null;
            ui.Values["ui.title"]=final?"Final confirmation":$"Delete {expected}?";
            ui.Values["ui.message"]=final?$"Type {expected} exactly to delete this character from your account. Only staff can restore the archived character.":
                "This removes the character from your account, frees the character slot, and prevents the character from entering the world. Only an Administrator or Owner can restore the archived character later.";
            if(input!=null){ui.Controls["ui.custom"]=input;ui.Values["ui.custom"]=expected;}
            ui.Actions["ui.negative"]=Back;
            ui.Actions["ui.positive"]=()=>{
                if(!Current||Busy)return;
                if(!final){Confirm(true);return;}
                if(input?.Text!=expected)return;
                Request("Characters",$"Deleting {expected}.",async()=>{
                    var action=journal.Acquire(id);
                    needsRefresh=true;
                    var response=await client.SendAsync(HttpMethod.Delete,PathForHero,new{confirmationName=expected,clientActionId=action},ct:Token);
                    if(Current)await Refresh(false,response.Str("message","Character deleted."));
                },()=>Reload(false));
            };
            var bounds=ui.Box(frame,PhoneW,PhoneH)!.Value;
            double shift=0;
            foreach(var child in frame.Rows("children")){
                child["y"]=child.Num("y")+shift;
                string key=child.Str("binding");
                if(key is "ui.title" or "ui.message"){
                    var caption=SharedUi.Text(child,ui.Values[key]);
                    caption.Measure(new Size(bounds.Width+child.Num("w"),double.PositiveInfinity));
                    double extra=Math.Max(0,Math.Ceiling(caption.DesiredSize.Height)+8-child.Num("h"));
                    child["h"]=child.Num("h")+extra;shift+=extra;
                }
            }
            frame["h"]=bounds.Height+shift;Present(ui,frame,true);
            if(input==null)return;
            var button=(Button)ui.Elements["ui703Body"];
            button.IsEnabled=false;button.Foreground=UiCatalog.Brush(null,"","#962823");
            input.TextChanged+=(_,_)=>button.IsEnabled=input.Text==expected;
            input.Focus();
        }
    }
}
