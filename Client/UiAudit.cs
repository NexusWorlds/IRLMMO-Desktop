using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// Only the offline smoke run enables this. Do not log player data, item text or field values.
internal static class UiAudit
{
    sealed record Source(string Doc,string Id,string Kind);
    static ConditionalWeakTable<DependencyObject,Source>? visual;
    static readonly HashSet<Source> lookups=[];
    static readonly List<object> captures=[];
    static readonly object gate=new();
    static readonly HashSet<string> checkedButtons=[];
    static readonly HashSet<string> wrongInk=[];
    static readonly Dictionary<string,int> switches=new();
    static readonly Dictionary<string,HashSet<string>> bindings=new();
    internal static void Start(){
        visual=new();lookups.Clear();captures.Clear();checkedButtons.Clear();wrongInk.Clear();bindings.Clear();switches.Clear();
    }
    internal static void Mark(DependencyObject element,string file,JsonNode node,string kind){
        visual?.AddOrUpdate(element,new(file,node.Str("id"),kind));
    }
    internal static void Unmark(DependencyObject element)=>visual?.Remove(element);
    internal static JsonNode? Lookup(string file,string id,JsonNode? node){
        if(visual!=null)lock(gate)lookups.Add(new(file,id,node==null?"missing":"lookup"));
        return node;
    }
    internal static void Snapshot(DependencyObject root,string name){
        var sources=visual;if(sources==null)return;
        int switchCount=0;
        var nodes=new HashSet<Source>();var native=new Dictionary<string,int>();
        void Visit(DependencyObject element,Source? parent,bool insideControl,Button? caption=null){
            if(element is UIElement e&&(e.Visibility!=Visibility.Visible||e.Opacity==0))return;
            if(element is System.Windows.Controls.Primitives.ScrollBar { ActualWidth: >0, ActualHeight: >0 } bar)
                throw new InvalidOperationException($"Visible {bar.Orientation} scrollbar in {name} under {parent?.Id}");
            if(element is CheckBox box){
                if(box.Template?.FindName("SwitchTrack",box) is not Border track ||
                    box.Template.FindName("SwitchThumb",box) is not System.Windows.Shapes.Ellipse thumb ||
                    box.ActualWidth<42 || box.ActualHeight<30 || track.ActualWidth<32 ||
                    thumb.ActualWidth<18 || thumb.HorizontalAlignment!=(box.IsChecked==true?HorizontalAlignment.Right:HorizontalAlignment.Left))
                    throw new InvalidOperationException($"Missing, clipped or reversed switch in {name} under {parent?.Id}");
                switchCount++;
            }
            if(sources.TryGetValue(element,out var source)){
                nodes.Add(source);parent=source;insideControl=false;caption=null;
                if(element is Button {Content:string} button)caption=button;
            }else if(!insideControl&&element is Button or TextBox or PasswordBox or Slider or CheckBox or TextBlock or Image){
                string key=(parent==null?"native":parent.Doc+"/"+parent.Id)+" / "+element.GetType().Name;
                native[key]=native.GetValueOrDefault(key)+1;
            }
            if(caption!=null&&element is TextBlock text&&parent!=null&&caption.Foreground is SolidColorBrush expected&&text.Foreground is SolidColorBrush actual){
                var key=parent.Doc+"/"+parent.Id;
                checkedButtons.Add(key);
                if(expected.Color!=actual.Color)wrongInk.Add(key);
            }
            bool control=insideControl||element is Button or TextBox or PasswordBox or CheckBox or Slider;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(element);i++)Visit(VisualTreeHelper.GetChild(element,i),parent,control,caption);
        }
        Visit(root,null,false);
        captures.Add(new{name,nodes,native,switchCount});
        var scene=Path.GetFileNameWithoutExtension(name).Replace("smoke-","");
        switches[scene]=Math.Max(switches.GetValueOrDefault(scene),switchCount);
        if(!bindings.TryGetValue(scene,out var hits))bindings[scene]=hits=[];
        foreach(var source in nodes)hits.Add(source.Doc+"/"+source.Id.Split(".runtime.")[0]+" "+source.Kind);
    }
    internal static void Finish(Action<bool,string> check){
        lock(gate){
            visual=null;
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory,"ui-audit.json"),JsonSerializer.Serialize(new{captures,lookups,checkedButtons,wrongInk}));
            check(checkedButtons.Contains("Windows.editor.json/ui16Body")&&wrongInk.Count==0,"Rendered button captions inherit editor ink "+string.Join(", ",wrongInk.Take(6)));
            check(!lookups.Any(s=>s.Kind=="missing"),"No missing runtime editor node lookups");
            var contract=JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"UiContract.json")))!;
            foreach(var (scene,count) in contract["switches"]!.AsObject())
                check(switches.GetValueOrDefault(scene)==count!.GetValue<int>(),"Rendered switch count for "+scene);
            var required=contract["scenes"]!.AsObject();
            foreach(var (scene,entries) in required){
                if(!bindings.TryGetValue(scene,out var hits))throw new InvalidOperationException("Missing screen "+scene);
                var lost=entries!.AsArray().Select(e=>e!.ToString()).Where(k=>!hits.Contains(k)).ToList();
                check(lost.Count==0,"Required UI bindings for "+scene+" "+string.Join(", ",lost.Take(6)));
            }
            check(bindings.Keys.All(required.ContainsKey),"All rendered screens have a reviewed UI contract");
        }
    }
}
