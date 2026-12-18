using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class HeroFlow
    {
        HeroAppearance model=new(null);
        string name="";
        bool hair;
        int classIndex;
        JsonNode[] classes=[];
        AvatarMotion clip=new("Idle");
        AnimatedAvatar? actor;
        ScrollViewer? scroll;

        void Editor(bool identity=false){
            if(!Current)return;
            var frame=Node(Creating?(hair?"ui179":"ui141"):(hair?"ui99":"ui66"));
            var ui=Skin(frame);
            var list=frame.Rows("children").Single(n=>n.Str("binding")=="ui.list");
            var rows=new List<JsonNode>();
            var updates=new List<Action>();
            double position=scroll?.VerticalOffset??0;
            void Tab(bool next){
                if(hair==next)return;
                hair=next;Editor();
            }
            if(!Creating)ui.Values["ui.heading"]="Customize "+hero.Str("name");
            ui.Actions["ui.close"]=Back;
            ui.Actions["ui.face"]=()=>Tab(false);ui.Actions["ui.hair"]=()=>Tab(true);
            var animations=new[]{"Idle","Walk","Run","Attack_Magic","Idle2"};
            for(int i=0;i<animations.Length;i++){
                var animation=animations[i];
                ui.Actions["ui.anim"+i]=()=>clip=new AvatarMotion(animation,Guid.NewGuid().ToString("N"),animation!="Attack_Magic");
            }
            ui.Factories["ui.preview"]=(w,h)=>{
                var stage=new Grid{ClipToBounds=true};
                stage.Children.Add(new Image{Source=host.catalog.Art("character_backdrop_dungeon_placeholder"),Stretch=Stretch.UniformToFill});
                var shade=new LinearGradientBrush{StartPoint=new Point(.5,0),EndPoint=new Point(.5,1)};
                shade.GradientStops.Add(new(Color.FromArgb(112,5,9,14),0));
                shade.GradientStops.Add(new(Color.FromArgb(46,5,9,14),.5));
                shade.GradientStops.Add(new(Color.FromArgb(176,4,8,13),1));
                stage.Children.Add(new Border{Background=shade});
                actor??=new AnimatedAvatar(model.Data,"sheet",motion:()=>clip);
                if(actor.Parent is Panel previous)previous.Children.Remove(actor);
                stage.Children.Add(actor);
                return stage;
            };
            void Icon(string key,string art,string caption,Action action){
                var icon=new Button{Content=new Image{Source=host.catalog.Art(art),Stretch=Stretch.Uniform,Margin=new Thickness(5)},ToolTip=caption};
                AutomationProperties.SetName(icon,caption);
                icon.Click+=(_,_)=>action();
                ui.Controls[key]=icon;
            }
            Icon("ui.random","avatar_randomize","Randomize appearance",()=>{
                model.Randomize();foreach(var update in updates)update();
            });
            if(!Creating)Icon("ui.save","avatar_save","Save appearance",Commit);

            var labels=new List<TextBlock>();
            if(Creating){
                var input=new TextBox{Text=name,Foreground=Brushes.White,CaretBrush=Brushes.White,Name="HeroName"};
                const string instructions="3-24 characters. Letters, numbers, spaces, hyphens and apostrophes are allowed.";
                ui.Controls["ui.input"]=input;
                ui.Values["ui.nameHelp"]=instructions;
                var helpId=list.Rows("children").Single(n=>n.Str("binding")=="ui.nameHelp").Str("id");
                TextBlock Hint()=>((Grid)ui.Elements[helpId]).Children.OfType<TextBlock>().Single();
                Brush? normal=null;
                input.TextChanged+=(_,_)=>{
                    name=input.Text;
                    if(normal==null)return;
                    var help=Hint();help.Text=instructions;help.ToolTip=instructions;help.Foreground=normal;normal=null;
                };
                ui.Actions["ui.createHero"]=()=>{
                    if(name.Trim().Length>=3){Commit();return;}
                    var help=Hint();normal??=help.Foreground;
                    help.Text="Enter at least 3 characters.";help.ToolTip=help.Text;
                    help.Foreground=UiCatalog.Brush(null,"","#FFB4A4");
                    input.Focus();help.BringIntoView();
                };
                ui.Values["ui.createHero"]="Create and Select Adventurer";
            }
            void RefreshClasses(){
                for(int i=0;i<classes.Length;i++){
                    var item=classes[i];var label=labels[i];
                    label.Text=(i==classIndex?"◉   ":"○   ")+item.Str("name")+"\n"+item.Str("description");
                    label.Foreground=i==classIndex?UiCatalog.Brush(null,"","#84E1CF"):Brushes.White;
                    label.FontWeight=i==classIndex?FontWeights.Bold:FontWeights.Normal;
                    label.ToolTip=null;
                    AutomationProperties.SetName((Button)label.Parent,label.Text);
                }
            }
            void ClassRow(JsonNode prototype,int index){
                var n=prototype.DeepClone();
                var scope=Skin(frame);
                var label=SharedUi.Text(n,"");
                var choice=new Button{Content=label};
                choice.Click+=(_,_)=>{classIndex=index;RefreshClasses();};
                labels.Add(label);
                scope.Values["ui.startingClass"]="◉   "+classes[index].Str("name")+"\n"+classes[index].Str("description");
                scope.Controls["ui.startingClass"]=choice;
                ui.RowScopes[n]=scope;rows.Add(n);
            }
            void OptionRow(JsonNode row,HeroAppearance.Option option){
                var scope=Skin(frame);
                var node=row.Rows("children").Single(n=>n.Str("binding")=="ui.optionValue");
                var value=SharedUi.Text(node,"");
                value.ToolTip=null;
                var surface=new Border{Child=value};
                value.VerticalAlignment=VerticalAlignment.Center;
                void Update(){
                    value.Text=model.Caption(option);
                    if(option.Colors==null)return;
                    string hex=model.Data.Str(option.Key);
                    surface.Background=UiCatalog.Brush(null,"",hex);
                    value.Foreground=UiCatalog.Brush(null,"",HeroAppearance.Ink(hex));
                }
                updates.Add(Update);Update();
                scope.Controls["ui.optionValue"]=surface;
                scope.Actions["ui.less"]=()=>{model.Step(option,-1);Update();};
                scope.Actions["ui.more"]=()=>{model.Step(option,1);Update();};
                ui.RowScopes[row]=scope;rows.Add(row);
            }
            foreach(var row in list.Rows("children")){
                var binding=row.Str("binding");
                if(binding=="ui.startingClass"){
                    for(int i=0;i<classes.Length;i++)ClassRow(row,i);
                    RefreshClasses();
                }else if(binding.StartsWith("ui.option")&&int.TryParse(binding["ui.option".Length..],out int index))
                    OptionRow(row,HeroAppearance.Options(hair)[index]);
                else rows.Add(row);
            }
            ui.Collections["ui.list"]=()=>rows;
            Present(ui,frame);
            scroll=ui.PageScroll;
            if(identity&&Creating)scroll?.ScrollToVerticalOffset(Canvas.GetTop(ui.Elements[hair?"ui170Body":"ui132Body"]));
            else if(position>0)scroll?.ScrollToVerticalOffset(position);
        }
    }
}
