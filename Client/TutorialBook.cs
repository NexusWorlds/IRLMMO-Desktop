using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

// Mirrors TutorialBook. Content can select cues and layout, never a gameplay command.
internal sealed class TutorialBook
{
    readonly JsonNode[] entries;
    internal TutorialBook(JsonNode data){
        if(data.Str("format")!="irlmmo.tutorials"||data.Int("version")!=1||data.At("tutorials") is not JsonArray)
            throw new InvalidDataException("Unsupported tutorial book.");
        entries=data.Rows("tutorials").ToArray();
        var ids=new HashSet<string>();
        foreach(var entry in entries)
            if(string.IsNullOrWhiteSpace(entry.Str("id"))||!ids.Add(entry.Str("id"))||entry.At("frames") is not JsonArray)
                throw new InvalidDataException("Invalid tutorial "+entry.Str("id"));
    }
    IEnumerable<JsonNode> For(string screen,string trigger)=>entries.Where(e=>e.Bool("enabled",true)&&
        e.Str("screen")==screen&&e.Str("event")==trigger);
    internal IEnumerable<JsonNode> Lessons(string screen,IEnumerable<string> events)=>
        events.SelectMany(trigger=>For(screen,trigger)).Where(e=>e.Str("classId","*")=="*"&&e.Str("mode","*")=="*"&&
        e.Int("step",-1)<0&&e.Str("move")==""&&ReadPages(e).Any());
    internal static IEnumerable<JsonNode> ReadPages(JsonNode lesson)=>lesson.Rows("frames").Where(f=>!f.Bool("action")&&f.Str("condition")=="");
    internal JsonNode[] Combat(string trigger,JsonNode state,string move,Func<string,bool> matches){
        var selected=For("combat_training",trigger).Where(e=>
            (e.Str("classId","*")=="*"||e.Str("classId")==state.Str("classId"))&&
            (e.Str("mode","*")=="*"||e.Str("mode")==state.Str("mode"))&&
            (e.Int("step",-1)<0||e.Int("step")==state.Int("step"))&&
            (e.Str("move")==""||e.Str("move")==move)).ToArray();
        if(selected.LastOrDefault(e=>e.Bool("replaceMatching")) is {} replacement)selected=[replacement];
        var frames=selected.SelectMany(e=>e.Rows("frames")).Where(f=>matches(f.Str("condition"))).ToArray();
        var pages=frames.Where(f=>!f.Bool("action")).ToList();
        if(trigger is "required_action" or "ally_target" or "companion_target" or "tonic_target"){
            var fallback=trigger switch{
                "ally_target"=>"Tap the highlighted ally to use {moveName}.",
                "companion_target"=>"Tap Focus Target.","tonic_target"=>"{potionDrink}",_=>"{actionInstruction}"};
            pages.Add(frames.LastOrDefault(f=>f.Bool("action"))??new JsonObject{
                ["target"]="interaction",["action"]=true,["title"]="{mentor} \u00b7 {moveName}",["text"]=fallback});
        }
        return pages.ToArray();
    }
    internal static Rect? Box(JsonNode? box,double width,double height){
        if(box==null)return null;
        var x=box.Num("x",-1);var y=box.Num("y",-1);var w=box.Num("w");var h=box.Num("h");
        return x<0||y<0||w<=0||h<=0||x+w>1.0001||y+h>1.0001?null:new Rect(x*width,y*height,w*width,h*height);
    }
    internal static Rect Place(double width,double height,double w,double h,Rect? target){
        const double gap=16,margin=6;
        w=Math.Clamp(w,1,width);h=Math.Clamp(h,1,height);
        var x=(width-w)/2;
        if(target is not {} b)return new(x,(height-h)/2,w,h);
        var above=Math.Max(0,b.Top-gap-margin);var below=Math.Max(0,height-margin-b.Bottom-gap);
        var up=above>=h&&(below<h||b.Top>=height/2)||below<h&&above>=below;
        var room=up?above:below;
        if(room>=Math.Min(h,margin+gap*5))h=Math.Min(room,h);
        return new(x,Math.Clamp(up?b.Top-gap-h:b.Bottom+gap,0,height-h),w,h);
    }
}

internal sealed class LessonHistory(string folder)
{
    string current="";
    HashSet<string> completed=[];
    readonly HashSet<string> suppressed=[];
    string FileName=>Path.Combine(folder,Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(current))+".json");
    internal void Select(string id){
        suppressed.Clear();
        if(current==id.ToLowerInvariant())return;
        current=id.ToLowerInvariant();completed=[];
        try{if(File.Exists(FileName))completed=JsonSerializer.Deserialize<HashSet<string>>(File.ReadAllText(FileName))??[];}
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException){}
    }
    internal bool Eligible(string id)=>current!=""&&!completed.Contains(id)&&!suppressed.Contains(id);
    internal void Interrupt(string id)=>suppressed.Add(id);
    internal bool Complete(string id){completed.Add(id);return Save();}
    internal bool Reset(){suppressed.Clear();completed.Clear();return Save();}
    bool Save(){
        if(current=="")return false;
        try{
            Directory.CreateDirectory(folder);
            var temp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllText(temp,JsonSerializer.Serialize(completed));File.Move(temp,FileName,true);
            return true;
        }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){return false;}
    }
}
