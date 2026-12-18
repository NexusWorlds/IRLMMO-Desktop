using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckHeroes(Action<string,int,int> render,Func<DependencyObject,IEnumerable<DependencyObject>> descendants){
        static void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException("Adventurers / "+reason);}
        var before=(api,assistantSession,assistantAccess,dungeonStaffSession,character,sheet);
        var fake=new SelfTest.FakeHandler();
        using var client=new GameApi("https://test.invalid",fake,"hero-preview");
        var gate=new TaskCompletionSource<bool>();
        heroTestDirectory=Directory.CreateTempSubdirectory("hero-test-").FullName;
        int limit=2,creates=0,unexpected=0;
        bool noClasses=false;
        string selected="",last="",createdName="",createdClass="";
        var updates=new List<string>();var deletes=new List<(string id,string name,string key)>();
        var people=new List<JsonObject>();
        object Account()=>new{userId="u",currentSessionId="sess",selectedCharacterId=selected,displayName="Preview",emailConfirmed=true};
        object Roster()=>new{userId="u",selectedCharacterId=selected,maximumCharacters=limit,characters=people,
            startingClasses=noClasses?Array.Empty<object>():new object[]{
                new{classId="archer",name="Hunter",description="Ranged damage"},
                new{classId="song",name="Bard",description="Support your party with songs, shields and inspiring anthems."}}};
        static HttpResponseMessage Ok(object value)=>SelfTest.Json(JsonSerializer.Serialize(value));
        JsonObject Person(string id,string name,JsonNode? appearance)=>new(){
            ["name"]=name,["characterId"]=id,["currentClassName"]="Bard",["status"]="active",["level"]=1,["isSelected"]=selected==id,
            ["appearance"]=appearance?.DeepClone(),["effectiveAppearance"]=new JsonObject{["helmetStyle"]=3,["gearRightStyle"]=2,["topStyle"]=18}};
        fake.Handle=async req=>{
            string path=req.RequestUri!.AbsolutePath;
            last=req.Method+" "+path;
            var data=req.Content==null?null:JsonNode.Parse(await req.Content.ReadAsStringAsync());
            switch(last){
                case "POST /api/auth/login":return Ok(new{accessToken="a",refreshToken="r",accessTokenExpiresAt="2099-01-01T00:00:00Z",sessionId="sess",userId="u"});
                case "GET /api/auth/me":return Ok(Account());
                case "GET /api/game/characters":await gate.Task;return Ok(Roster());
                case "POST /api/game/characters":
                    creates++;createdName=data.Str("name");createdClass=data.Str("startingClassId");
                    if(createdName=="Taken")return new HttpResponseMessage(HttpStatusCode.Conflict){Content=new StringContent("""{"error":"duplicate","message":"This name is taken."}""")};
                    selected="one";people.Add(Person("one",createdName,data.At("appearance")));
                    return Ok(new{character=people[0],selectedCharacterId=selected,message="Character created."});
                case "GET /api/game/character-sheet":
                    return Ok(new{characterId=selected,character=new{baseAppearance=people[0]["appearance"],effectiveAppearance=people[0]["effectiveAppearance"]}});
            }
            foreach(var person in people.ToArray()){
                var id=person.Str("characterId");
                if(last=="PUT /api/game/characters/"+id+"/appearance"){
                    updates.Add(id);person["appearance"]=data.At("appearance")!.DeepClone();
                    return Ok(new{character=person,selectedCharacterId=selected,message="Appearance saved."});
                }
                if(last=="DELETE /api/game/characters/"+id){
                    deletes.Add((id,data.Str("confirmationName"),data.Str("clientActionId")));
                    if(deletes.Count==1)throw new HttpRequestException("Response interrupted");
                    people.Remove(person);if(selected==id)selected="";
                    return Ok(new{characterId=id,selectedCharacterId=selected,message="Character deleted."});
                }
            }
            unexpected++;throw new InvalidOperationException(last);
        };
        IEnumerable<T> All<T>()=>descendants(root).OfType<T>();
        IEnumerable<Button> Buttons(string key)=>All<Button>().Where(b=>Equals(b.Tag,key));
        void Layout(){root.Measure(new Size(1440,900));root.Arrange(new Rect(0,0,1440,900));root.UpdateLayout();}
        async Task Ready(){
            for(int i=0;i<300&&heroFlow?.Busy==true;i++)await Task.Delay(10);
            Layout();Check(heroFlow?.Busy!=true,"pending "+last);
        }
        async Task Press(string key,int index=0,bool wait=true){
            Layout();var button=Buttons(key).ElementAtOrDefault(index);
            Check(button?.IsEnabled==true,"missing or disabled "+key+" after "+last+" "+string.Join(" ",All<Button>().Select(x=>x.Tag).Take(15)));
            button!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,button));
            if(wait)await Ready();
        }
        Task Tap(string key,int index=0)=>Press("ui."+key,index);
        async Task Capture(string scene){
            Layout();
            foreach(var avatar in All<AnimatedAvatar>().ToArray()){
                await avatar.PrimeAsync();Check(avatar.HasFrame,"Spine "+scene+" "+SpineAvatar.Error);
            }
            render("smoke-hero-"+scene+".png",1440,900);
        }
        TextBox Field()=>All<TextBox>().Single();
        void Bottom(){All<ScrollViewer>().First().ScrollToEnd();Layout();}
        void Home()=>ShowGameHome(JsonSerializer.SerializeToNode(Account())!,JsonSerializer.SerializeToNode(Roster())!);
        try{
            api=client;await client.LoginAsync("fixture","fixture");
            Home();await Press("account.do.select");await Press("ui.create",wait:false);
            await Capture("loading");gate.SetResult(true);await Ready();
            await Capture("create-face");
            Check(All<Image>().Count(i=>i.Source!=null)>=3,"stage backdrop and random icon");
            await Tap("less",1);await Tap("more",1);await Tap("less",0);
            for(int i=0;i<5;i++)await Tap("anim"+i);
            await Tap("random");await Tap("hair");await Capture("create-hair");
            await Tap("more",2);await Tap("less",2);
            Bottom();await Capture("identity");
            Field().Text="A";await Tap("createHero");Check(creates==0,"short name");
            Check(All<TextBlock>().Any(x=>x.Text=="Enter at least 3 characters.")&&Field().Text=="A","inline validation");
            await Capture("invalid");Field().Text="Taken";await Tap("startingClass",1);await Tap("createHero");
            Check(creates==1&&people.Count==0,"duplicate name");await Capture("error");
            await Tap("retry");Check(Field().Text=="Taken","keep rejected draft");
            Field().Text="  Iona  ";await Tap("face");Check(Field().Text=="  Iona  ","preserve input across tabs");
            Bottom();await Capture("classes");await Tap("createHero");
            Check(createdClass=="song"&&createdName=="Iona"&&creates==2&&Buttons("account.do.enter").Single().IsEnabled,"server class ID, selected home");
            Check(people[0]["appearance"].Int("gearRightStyle")==-1&&people[0]["appearance"].Int("schemaVersion")==2,"base appearance only");
            await Press("account.do.customize");await Capture("edit-face");await Tap("hair");await Capture("edit-hair");
            await Tap("more");await Tap("save");Check(updates.SequenceEqual(new[]{"one"})&&selected=="one","selected appearance");
            await Press("account.do.select");await Tap("create");await Tap("close");Check(creates==2,"cancel creation");
            noClasses=true;await Tap("create");Check(Buttons("ui.retry").Any(),"no starters");
            noClasses=false;await Tap("close");
            people.Add(Person("two","Lyra",new JsonObject{["hairStyle"]=29,["topStyle"]=6,["beardStyle"]=-1,["gearLeftStyle"]=3}));
            Home();await Press("account.do.select");Bottom();await Capture("full");
            Check(!Buttons("ui.create").Single().IsEnabled,"full roster");
            await Tap("customize",1);await Tap("hair");await Tap("more");await Tap("less",2);await Tap("save");
            var a=people[1].At("appearance");
            Check(updates.Last()=="two"&&selected=="one"&&a.Int("hairStyle")==0&&a.Int("beardStyle")==9&&a.Int("topStyle")==6&&a.Int("gearLeftStyle")==-1,"edit other without equipment");
            await Tap("customize");await Tap("random");await Tap("close");Check(updates.Count==2,"cancel edit");
            await Tap("delete",1);await Capture("warning");await Tap("negative");
            await Tap("delete",1);await Tap("positive");
            foreach(string wrong in new[]{"lyra","Lyra ","Lyr"}){Field().Text=wrong;Check(!Buttons("ui.positive").Single().IsEnabled,"exact typed name");}
            await Capture("mismatch");await Tap("negative");Check(deletes.Count==0,"both cancellation stages");
            async Task Delete(int index,string name){
                await Tap("delete",index);await Tap("positive");Field().Text=name;
                if(deletes.Count==0)await Capture("confirm");
                await Tap("positive");
            }
            await Delete(1,"Lyra");Check(Buttons("ui.retry").Any(),"interrupted delete");
            await Tap("retry");Check(deletes.Count==1,"retry only reloads");
            await Delete(1,"Lyra");
            Check(deletes[0]==deletes[1]&&Guid.TryParse(deletes[0].key,out _)&&deletes[0].name=="Lyra"&&selected=="one"&&Buttons("ui.create").Single().IsEnabled,"retry ID, target and slot");
            await Tap("close");character=people[0];sheet=new JsonObject{["characterId"]="one",["character"]=new JsonObject{["baseAppearance"]=new JsonObject{["hairStyle"]=15}}};
            OpenWorldHero();await Ready();await Tap("hair");await Tap("more");await Tap("save");
            Check(heroFlow==null&&tradePrompt==null&&people[0].At("appearance").Int("hairStyle")==16&&sheet.At("character").At("baseAppearance").Int("hairStyle")==16,"in-world refresh");
            await Press("account.do.select");await Delete(0,"Iona");
            Check(people.Count==0&&Buttons("ui.create").Any()&&deletes[2].key!=deletes[1].key&&!Directory.EnumerateFiles(heroTestDirectory).Any(),"archive last character");
            await Tap("close");Check(!Buttons("account.do.enter").Single().IsEnabled&&unexpected==0,"empty home");
        }finally{
            heroFlow?.Close();(api,assistantSession,assistantAccess,dungeonStaffSession,character,sheet)=before;
            if(!Directory.EnumerateFiles(heroTestDirectory).Any())Directory.Delete(heroTestDirectory);
            heroTestDirectory=null;
        }
    }
}
