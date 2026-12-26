using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

internal sealed partial class CreatureSprites
{
    internal JsonNode[] GalleryEntries=>definitions.Values.ToArray();
}

public sealed partial class MainWindow
{
    sealed class GalleryActor:FrameworkElement
    {
        readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(33)};
        internal readonly CreatureSprites Sprites;
        string key="",animation="idle";
        long started;
        bool loop;
        internal bool Right;
        internal bool Drawn;
        internal GalleryActor(){
            Sprites=new(InvalidateVisual);
            timer.Tick+=(_,_)=>InvalidateVisual();
            Loaded+=(_,_)=>timer.Start();
            Unloaded+=(_,_)=>timer.Stop();
        }
        internal void Play(JsonNode definition,string clip){
            key=definition.Str("visualAssetKey");animation=clip;
            loop=definition.At("animations").At(clip).Bool("loop");
            started=Environment.TickCount64;Drawn=false;InvalidateVisual();
        }
        internal async Task Prime(){
            await Sprites.PrimeIdleAsync(key);
            await Sprites.PrimeAsync(key,animation);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc){
            if(key=="")return;
            var elapsed=Environment.TickCount64-started;
            if(loop)elapsed%=Sprites.BattleDuration(key,animation);
            Drawn=Sprites.DrawBattle(dc,key,new Rect(RenderSize),Right,animation,elapsed);
        }
    }

    void ShowGallery(Action back){
        const string doc="Gallery.editor.json";
        var actor=new GalleryActor();
        var assets=actor.Sprites.GalleryEntries;
        if(assets.Length==0){actor.Sprites.Dispose();return;}
        string LabelFor(string name)=>name switch{
            "hit"=>"Hit reaction","dead"=>"Death","emote"=>"Busking / emote",
            _=>char.ToUpperInvariant(name[0])+name[1..]
        };
        static string Kind(JsonNode n)=>n.Str("actorKind")=="companion"?"Pet":n.Str("avatarCategory")=="boss"?"Boss":"Enemy";
        void Show(int index,int clip=0){
            var selected=assets[index];
            var names=selected.At("animations")!.AsObject().Select(p=>p.Key).ToArray();
            string frame=Kind(selected)=="Pet"?"ui224":"ui211";
            var node=catalog.Node(doc,frame)!;
            var ui=new SharedUi(catalog,doc,"Phone",node.Str("when"));
            ComboBox Picker(string role,string[] items,int position){
                var box=new ComboBox{Tag="ui."+role,ItemsSource=items,SelectedIndex=position,VerticalContentAlignment=VerticalAlignment.Center,
                    Background=UiCatalog.Brush(null,"","#E0E8ED"),Foreground=Brushes.Black,MaxDropDownHeight=360};
                ScrollViewer.SetVerticalScrollBarVisibility(box,ScrollBarVisibility.Hidden);
                ScrollViewer.SetHorizontalScrollBarVisibility(box,ScrollBarVisibility.Hidden);
                ui.Controls["ui."+role]=box;
                return box;
            }
            var creatures=Picker("creature",assets.Select(n=>Kind(n)+" - "+n.Str("displayName")).ToArray(),index);
            var animations=Picker("animation",names.Select(LabelFor).ToArray(),clip);
            creatures.SelectionChanged+=(_,_)=>{if(creatures.SelectedIndex>=0&&creatures.SelectedIndex!=index)Show(creatures.SelectedIndex);};
            void Replay(){if(animations.SelectedIndex>=0)actor.Play(selected,names[animations.SelectedIndex]);}
            animations.SelectionChanged+=(_,_)=>Replay();
            ui.Actions["ui.close"]=()=>{actor.Sprites.Dispose();back();};
            ui.Actions["ui.previous"]=()=>Show((index+assets.Length-1)%assets.Length);
            ui.Actions["ui.next"]=()=>Show((index+1)%assets.Length);
            ui.Actions["ui.replay"]=Replay;
            ui.Actions["ui.facing"]=()=>{
                actor.Right=!actor.Right;
                ui.Elements.Values.OfType<Button>().Single(b=>Equals(b.Tag,"ui.facing")).Content=actor.Right?"Face Left":"Face Right";
                actor.InvalidateVisual();
            };
            ui.Values["ui.facing"]=actor.Right?"Face Left":"Face Right";
            var details=new List<string>{selected.Str("displayName"),"Visual key: "+selected.Str("visualAssetKey"),
                "Actor kind: "+selected.Str("actorKind"),"Renderer: "+selected.Str("renderer").Replace('_',' ')};
            if(selected.At("spine") is {} spine)details.Add("Spine export: "+spine.Str("version"));
            details.Add("Animations: "+string.Join(", ",names.Select(LabelFor)));
            ui.Values["ui.details"]=string.Join("\n",details);
            var box=ui.Box(node,PhoneW,PhoneH)!.Value;
            var list=node.Rows("children").Single(n=>n.Str("binding")=="ui.list");
            var bounds=ui.Box(list,box.Width,box.Height)!.Value;
            ui.SheetHeight(list,bounds.Width,bounds.Height);
            AccountBackground();
            Detach(actor);
            ui.Controls["ui.actor"]=actor;
            MountAccountPage(ui.Render(frame,box.Width,box.Height));
            Replay();
        }
        Show(0);
    }
}
