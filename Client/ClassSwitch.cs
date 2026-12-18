using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

internal sealed class SwitchJournal(GameApi client,string character,string? testPath)
{
    static string Hash(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s.ToLowerInvariant())));
    readonly string file=Path.Combine(testPath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "IRLMMO.Desktop","ClassSwitch"),Hash(client.BaseUri+"\n"+client.UserId+"\n"+character)+".action");
    internal string? Pending(string target){
        if(!File.Exists(file))return null;
        var record=File.ReadAllLines(file);
        return record.Length==2&&record[0]==Hash(target)&&Guid.TryParse(record[1],out var id)?id.ToString():null;
    }
    internal string Acquire(string target){
        if(Pending(target) is {} existing)return existing;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string action=Guid.NewGuid().ToString(),tmp=file+"."+action;
        try{
            File.WriteAllLines(tmp,[Hash(target),action]);
            File.Move(tmp,file,true);
        }finally{File.Delete(tmp);}
        return action;
    }
    internal void Clear(string target,string? id=null){
        if(Pending(target) is {} saved&&(id==null||saved==id))File.Delete(file);
    }
}

public sealed partial class MainWindow
{
    const string ClassGear="Each class remembers its gear. Switching restores eligible items and sends replaced gear to your placed "+
        "Wardrobe, Weapons Rack or Jewelry Stand, even away from home. If a fixture is missing or full, "+
        "gear goes to your bags. If it won't fit, the switch stops. Your health percentage and cosmetic pet stay the same. "+
        "Switching does not unlock or create a class pet.";
    string? switchTestDirectory;
    bool loadingClasses;
    string ActiveClassKey=>sheet.At("currentClass").Str("classId").Trim().ToLowerInvariant();
    SwitchJournal? Journal()=>api is {SignedIn:true} client&&MyCharacterId!=""&&(!client.IsOfflineFixture||switchTestDirectory!=null)
        ?new(client,MyCharacterId,switchTestDirectory):null;
    void ReconcileSwitch(JsonNode data){
        if(data.Str("characterId")!=MyCharacterId||data.At("currentClass").Str("classId")=="")return;
        try{Journal()?.Clear(data.At("currentClass").Str("classId"));}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){System.Diagnostics.Debug.WriteLine(ex.Message);}
    }
    void OpenClasses(){
        if(sheet!=null&&sheet.Rows("classes").Any())RenderClasses(sheet);
        else _=LoadClasses();
    }
    async Task LoadClasses(){
        if(loadingClasses||gameplayBusy||worldLifetime==null||!panels.TryGetValue("Classes",out var frame))return;
        loadingClasses=true;
        int gen=worldGeneration;
        bool Current()=>gen==worldGeneration&&panels.GetValueOrDefault("Classes")==frame;
        try{
            RenderClasses(null,"Loading class progression...");
            var data=preview?DemoData.Character:await LoadCharacterDataAsync(worldLifetime.Token,false);
            if(!Current())return;
            if(!preview&&data.Str("characterId")!=MyCharacterId)throw new InvalidDataException("The selected character changed.");
            ApplyClassSheet(data);RenderClasses(data);
        }catch(Exception ex){if(Current())RenderClasses(null,ex.Message);}
        finally{loadingClasses=false;}
    }
    void RenderClasses(JsonNode? data,string notice=""){
        if(!panels.ContainsKey("Classes"))return;
        var ui=PanelUi("Classes","Change class");
        var list=catalog.Node("Adventurers.editor.json","ui197")!.Rows("children").ToDictionary(n=>n.Str("binding"));
        var rows=new List<JsonNode>{list["ui.current"]};
        var current=data.At("currentClass");
        ui.Values["ui.current"]=notice!=""?notice:$"Current class: {current.Str("className")}  \u2022  Level {current.Int("level")}";
        ui.Actions["ui.close"]=()=>ClosePanel("Classes");
        bool IsCurrent(JsonNode c)=>c.Bool("isCurrentClass")||c.Str("classId")==current.Str("classId");
        foreach(var item in data.Rows("classes").OrderByDescending(IsCurrent).ThenBy(i=>i.Str("className"),StringComparer.Ordinal)){
            bool active=IsCurrent(item),available=!active&&item.Bool("canSwitch");
            var row=list[active?"ui.activeClass":available?"ui.availableClass":"ui.restrictedClass"].DeepClone();
            var scope=PanelUi("Classes","Change class");
            string title=item.Str("className"),role=item.Str("role").Replace('_',' ');
            if(role.Length>0)role=char.ToUpperInvariant(role[0])+role[1..];
            scope.Values["ui.className"]=$"{title}  \u2022  Level {item.Int("level")}";
            scope.Values["ui.classInfo"]=$"{role}  \u2022  {item.Long("experience")} EXP  \u2022  {item.Int("unspentProgressionPoints")} unspent points";
            scope.Values["ui.switch"]=active?"Current class":available?"Switch to "+title:item.Str("switchRestrictionMessage","Class switch unavailable.");
            if(available){
                scope.Actions["ui.switch"]=()=>ClassPrompt("ui646","Switch to "+title+"?",ClassGear,()=>_=ChangeClass(data!,item,true));
                if(gameplayBusy||indoor?.Editing==true)scope.Disabled.Add("ui.switch");
            }
            foreach(var child in row.Rows("children")){
                var text=SharedUi.Text(child,scope.Values[child.Str("binding")]);
                text.Measure(new Size(PhoneW-84,double.PositiveInfinity));
                double extra=Math.Max(0,Math.Ceiling(text.DesiredSize.Height)+6-child.Num("h"));
                if(extra<=0)continue;
                foreach(var sibling in row.Rows("children").Where(s=>s.Num("y")>child.Num("y")))sibling["y"]=sibling.Num("y")+extra;
                child["h"]=child.Num("h")+extra;row["h"]=row.Num("h")+extra;
            }
            rows.Add(row);ui.RowScopes[row]=scope;
        }
        if(data!=null)rows.Add(list["ui.restriction"]);
        rows.Add(list["ui.refresh"]);ui.Actions["ui.refresh"]=()=>_=LoadClasses();
        ui.Collections["ui.list"]=()=>rows;
        ShowSharedPanel("Classes",ui,"ui198");
        if(data.Rows("classes").Skip(1).Any())ModalLesson("Classes","class_change","first_class_menu");
    }
    void ClassPrompt(string id,string title,string message,Action? accept=null){
        if(tradePrompt!=null||CombatOwnsInput||sessionOverlay!=null)return;
        const string doc="AccountPrompts.editor.json";
        var frame=catalog.Node(doc,id)!.DeepClone();
        var ui=new SharedUi(catalog,doc,"Phone",frame.Str("when"));
        ui.Values["ui.title"]=title;ui.Values["ui.message"]=message;
        ui.Actions["ui.positive"]=()=>{CloseTradePrompt();accept?.Invoke();};
        if(accept!=null)ui.Actions["ui.negative"]=CloseTradePrompt;
        double shift=0,w=ui.Box(frame,PhoneW,PhoneH)!.Value.Width;
        foreach(var child in frame.Rows("children")){
            child["y"]=child.Num("y")+shift;
            if(!ui.Values.TryGetValue(child.Str("binding"),out var value))continue;
            var text=SharedUi.Text(child,value);
            text.Measure(new Size(w+child.Num("w"),double.PositiveInfinity));
            double extra=Math.Max(0,Math.Ceiling(text.DesiredSize.Height)+10-child.Num("h"));
            child["h"]=child.Num("h")+extra;shift+=extra;
        }
        frame["h"]=frame.Num("h")+shift;ShowPrompt(ui,frame);
    }
    void ApplyClassSheet(JsonNode data){
        bool changed=ActiveClassKey!=data.At("currentClass").Str("classId");
        var previousPet=map?.ActiveClassPet;
        if(changed){
            ResetFieldActions();CloseHudMenu(false);lastActors=lastVillageRoster=lastQuestRefresh=DateTime.MinValue;
            nextVitalsRead=0;
            if(map!=null)map.ActiveClassPet=null;
        }
        sheet=data;ReconcileSwitch(data);
        if(map!=null){
            map.ApplyPetSheet(data);
            if((changed||!Equals(previousPet,map.ActiveClassPet))&&indoor!=null&&homeHub!=null&&worldLifetime!=null)
                _=RequestRoom(indoor,homeHub,"RequestOccupancy",worldLifetime.Token);
            map.Appearance=SpineAvatar.SheetAppearance(data,character);
            indoor?.ApplyAppearance(map.Appearance);map.InvalidateVisual();
        }
        if(data.At("activeEffects")!=null)BindEffects(data);
        RefreshPlayerHud();
        if(changed)LayoutHud();
    }
    async Task ChangeClass(JsonNode from,JsonNode target,bool direct){
        if(gameplayBusy||housingBusy||loadingClasses||fieldBusy||worldLifetime==null||CombatOwnsInput||indoor?.Editing==true||!target.Bool("canSwitch"))return;
        if(preview){ShowInteractionNotice("Class changes require a connected character.");return;}
        if(api is not {SignedIn:true} client||Journal() is not {} journal||from.Str("characterId")!=MyCharacterId)return;
        string key=target.Str("classId"),owner=MyCharacterId,session=client.SessionId;
        if(key==""||key==ActiveClassKey)return;
        int gen=worldGeneration;var ct=worldLifetime.Token;
        bool Current()=>worldGeneration==gen&&api==client&&client.SignedIn&&session==client.SessionId&&MyCharacterId==owner&&!ct.IsCancellationRequested;
        string? action=null,problem=null;
        bool confirmed=false,success=false;
        gameplayBusy=true;
        try{
            if(direct)RenderClasses(from,"Switching to "+target.Str("className")+"...");
            action=journal.Acquire(key);
            var request=GameplayActions.SwitchClass(target,action);
            var result=await client.SendAsync(request.Method,request.Path,request.Body,ct:ct,acceptedStatus:HttpStatusCode.Conflict);
            if(!Current())return;
            if(result.Str("error")=="class_switch_action_conflict")throw new ApiException(HttpStatusCode.Conflict,result.Str("error"),result.Str("message","Class request conflict."));
            var op=result.At("operation");var data=result.At("characterSheet");
            if(data==null||data.Str("characterId")!=owner||op.Str("clientActionId")!=action||op.Str("targetClassId")!=key||op.Str("resultCode")=="")
                throw new InvalidDataException("The switch response could not be confirmed.");
            success=op.Str("resultCode") is "class_switch_completed" or "class_switch_already_current";
            if(success&&data.At("currentClass").Str("classId")!=key)throw new InvalidDataException("The class and sheet disagree.");
            confirmed=true;
            journal.Clear(key,action);
            ApplyClassSheet(data);
            if(success){
                ClosePanel("Classes");ClosePanel("Character");
                if(!op.Bool("isReplay"))PlayGameplayCue(request,result);
                ShowInteractionNotice(op.Str("message","Class changed."));
            }else problem=op.Str("message","Class not changed.")+(op.Bool("isReplay")?" The saved request was replayed safely.":"");
        }catch(Exception ex){
            if(!Current())return;
            bool invalid=ex is ApiException e&&(e.Status==HttpStatusCode.BadRequest||e.Code=="class_switch_action_conflict");
            if(invalid&&action!=null){
                try{journal.Clear(key,action);}catch(Exception io) when(io is IOException or UnauthorizedAccessException){System.Diagnostics.Debug.WriteLine(io.Message);}
            }
            problem=ex is ApiException or InvalidDataException?ex.Message:
                action==null?"Windows could not save the retry ID. No switch was sent.":"The server response could not be confirmed.";
            if(!invalid&&action!=null)problem+=" Select "+target.Str("className")+" again to reuse the saved request.";
        }finally{
            if(Current()){
                try{
                    await RefreshGameplayAsync(gen,ct,null,switchOwner:owner);
                    if(Current()&&sheet!=null){
                        if(!confirmed&&ActiveClassKey==key){
                            success=true;problem=null;
                            ClosePanel("Classes");ClosePanel("Character");
                            ShowInteractionNotice("Refresh confirmed "+target.Str("className")+" is active.");
                        }
                        if(indoor!=null)await RefreshClassStorage(indoor);
                    }
                }catch(Exception){
                    if(Current()){
                        foreach(var name in new[]{"Character","Inventory","Talents","Abilities","Housing"})ClosePanel(name);
                        problem=(problem??"")+" Refresh failed. Reopen Change Class and refresh before retrying.";
                    }
                }
            }
            if(gen==worldGeneration)gameplayBusy=false;
        }
        if(!Current())return;
        if(!success){
            if(direct)RenderClasses(sheet);else if(panelData.TryGetValue("Character",out var latest))RenderClassList(latest);
        }
        if(problem!=null)ClassPrompt(confirmed&&!success?"ui623":"ui743",confirmed&&!success?"Class not changed":success?"Refresh unavailable":"Switch result unconfirmed",problem);
    }
}
