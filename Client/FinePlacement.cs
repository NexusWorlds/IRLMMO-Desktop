using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IRLMMO.Placement;

namespace IRLMMO.Desktop;

internal sealed partial class IndoorScene {
    internal static PositionRules Settings(JsonNode item){
        if(item.Bool("isPermanentFixture"))return PositionRules.Fixture;
        string id=item.Str("itemDefinitionId");
        var art=FurnitureArt.Find(id);
        return PositionRules.From(art.At("positioning"),PositionRules.Default(id,item.Str("layerType")=="floor_decoration"||id.Contains("rug"),art.Bool("wall")));
    }
    internal IEnumerable<Support> Tables(FurnitureDraft? active=null){
        foreach(var f in Furniture){
            if(f.Rules.Surface is not {} shelf||f.Shift.Attached)continue;
            var d=active?.Item.Str("furnishingId")==f.Id?active:null;
            var anchor=d?.Position??f.Anchor;
            var center=anchor+(d?.Shift??f.Shift).Delta+new Vector(0,FurnitureArt.Find(f.Asset).Int("liftCm"));
            int angle=d?.Angle??(int)f.Angle;
            double w=f.Width,h=f.Height;
            if(FurnitureArt.Find(f.Asset) is {} row){
                int face=FurnitureArt.Facing(row,angle);
                if(row.Bool("swapAxes")&&face%2==1)(w,h)=(h,w);
                else if(face!=0&&row["art"]![face]!.ToString()!=""&&FurnitureArt.Image(f.Asset,angle) is {} image)
                    w=Math.Min(w*2,h*image.PixelWidth/image.PixelHeight);
            }
            yield return Support.Make(f.Id,anchor,center,w,h,angle,shelf);
        }
    }
    internal Point Positioned(Point anchor,Adjustment shift,FurnitureDraft? active=null)=>
        shift.Attached&&Tables(active).FirstOrDefault(t=>t.Id==shift.ParentFurnishingId) is {} s?s.Resolve(shift):anchor+shift.Delta;
}

internal sealed partial class IndoorView {
    FrameworkElement? finePanel;
    internal SharedUi? FineUi;
    FurnitureDraft? selection;
    internal FurnitureDraft? Draft{
        get=>selection;
        set{
            selection=value;
            if(value!=null&&value.Rules.Mode!="Fixed"&&finePanel==null)BuildFinePanel();
            if(finePanel!=null)finePanel.Visibility=value!=null&&value.Rules.Mode!="Fixed"?Visibility.Visible:Visibility.Collapsed;
        }
    }
    void BuildFinePanel(){
        const string doc="Housing.editor.json";
        if(catalog.Node(doc,"placementNudges")==null)return;
        var ui=FineUi=new SharedUi(catalog,doc,"Phone","Fine placement");
        foreach(var (id,dx,dy) in new[]{("fineLeft",-1,0),("fineUp",0,1),("fineDown",0,-1),("fineRight",1,0),("fineReset",0,0)}){
            var button=new Button{Content=catalog.Node(doc,id).Str("text"),Focusable=false,ToolTip=id=="fineReset"?"Reset position":"Nudge "+id[4..]};
            ui.Controls[id]=button;
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(380)};
            FurnitureDraft? pressed=null;
            void Move()=>Nudge(new Vector(dx,dy));
            timer.Tick+=(_,_)=>{
                if(pressed==null||pressed!=Draft||!button.IsMouseCaptured){timer.Stop();return;}
                Move();timer.Interval=TimeSpan.FromMilliseconds(80);
            };
            button.PreviewMouseLeftButtonDown+=(_,e)=>{
                e.Handled=true;button.CaptureMouse();
                pressed=Draft;Move();
                if(dx!=0||dy!=0){timer.Interval=TimeSpan.FromMilliseconds(380);timer.Start();}
            };
            button.LostMouseCapture+=(_,_)=>{
                timer.Stop();
                if(pressed!=null&&pressed==Draft)Dropped?.Invoke();
                pressed=null;
            };
            button.PreviewMouseLeftButtonUp+=(_,e)=>{e.Handled=true;button.ReleaseMouseCapture();};
            button.Click+=(_,_)=>{Move();Dropped?.Invoke();};
        }
        finePanel=ui.Render("placementNudges",244,54);
        AddVisualChild(finePanel);InvalidateMeasure();
    }
    protected override int VisualChildrenCount=>finePanel==null?0:1;
    protected override Visual GetVisualChild(int index)=>index==0&&finePanel!=null?finePanel:throw new ArgumentOutOfRangeException(nameof(index));
    protected override Size MeasureOverride(Size size){finePanel?.Measure(new Size(244,54));return base.MeasureOverride(size);}
    protected override Size ArrangeOverride(Size size){
        finePanel?.Arrange(new Rect(Math.Max(0,(size.Width-244)/2),Math.Max(0,size.Height-160),244,54));
        return base.ArrangeOverride(size);
    }
    internal Point VisualBase(FurnitureDraft d)=>Scene?.Positioned(d.Position,d.Shift)??d.Position;
    internal void Nudge(Vector direction){
        if(Draft is not {} d||Scene==null||EditLocked?.Invoke()==true||d.Rules.Mode=="Fixed")return;
        int x=Math.Sign(direction.X),y=Math.Sign(direction.Y);
        var start=d.Position;var before=d.Shift;
        var target=VisualBase(d)+new Vector(x,y)*d.Rules.Step;
        if(x==0&&y==0)d.Shift=d.Shift.StepBy(d.Rules,0,0);
        else if(before.Attached&&Scene.Tables().FirstOrDefault(t=>t.Id==before.ParentFurnishingId) is {} table)
            d.Shift=table.Capture(target);
        else if(d.Rules.Mode=="Free")(d.Position,d.Shift)=d.Rules.Drag(target);
        else d.Shift=before.StepBy(d.Rules,x,y);
        if(Scene.Reject(d,Furnishings)!=null){d.Shift=before;d.Position=start;}
        InvalidateVisual();
    }
}
