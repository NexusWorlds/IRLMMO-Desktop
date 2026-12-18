using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using Microsoft.AspNetCore.SignalR.Client;

namespace IRLMMO.Desktop;

internal sealed class FurnitureDraft(JsonNode item,JsonNode? placement,Point start,long revision)
{
    internal readonly JsonNode Item=item;
    internal readonly JsonNode? Original=placement;
    internal readonly long Revision=revision;
    internal Point Position=Snap(start);
    internal int Angle=placement.Int("rotationDegrees");
    internal static Point Snap(Point p)=>new(Math.Round(Math.Round(p.X)/5)*5,Math.Round(Math.Round(p.Y)/5)*5);
    internal bool CanRemove=>Original!=null&&!Item.Bool("isPermanentFixture")&&Item.Bool("canReturnToInventory");
    internal Rect Footprint{
        get{
            double theta=Angle*Math.PI/180,c=Math.Abs(Math.Cos(theta)),s=Math.Abs(Math.Sin(theta));
            double w=Item.Num("footprintWidthCm"),h=Item.Num("footprintDepthCm");
            double x=(w*c+h*s)/2,y=(w*s+h*c)/2;
            return new Rect(new Point(Math.Floor(Position.X-x),Math.Floor(Position.Y-y)),new Point(Math.Ceiling(Position.X+x),Math.Ceiling(Position.Y+y)));
        }
    }
    internal (string Method,JsonObject Command) Request(IndoorMovement local,string token,bool remove){
        var cmd=new JsonObject{
            ["instanceId"]=local.Id,["leaseToken"]=token,["clientActionId"]=Guid.NewGuid().ToString(),
            ["furnishingId"]=Item.Str("furnishingId"),["expectedLayoutRevision"]=Revision,["expectedFurnishingRowVersion"]=Item.Long("rowVersion"),
            ["expectedPlacementId"]=Original?.Str("placementId"),["expectedPlacementRowVersion"]=Original?.Long("rowVersion")
        };
        if(remove){
            if(!CanRemove)throw new InvalidOperationException("This fixture must remain in the house.");
            cmd["placementId"]=Original.Str("placementId");return ("RemoveFurnishing",cmd);
        }
        cmd["floorId"]=local.Floor;cmd["roomId"]=local.Floor=="ground"?"main":"yard";cmd["zoneKey"]=local.Zone;
        cmd["positionXCm"]=(int)Position.X;cmd["positionYCm"]=(int)Position.Y;cmd["rotationDegrees"]=Angle;cmd["expectedZoneRevision"]=local.Revision;
        return (Original==null?"PlaceFurnishing":IndoorMovement.Position(Original)==Position?"RotateFurnishing":"MoveFurnishing",cmd);
    }
}

internal sealed partial class IndoorScene
{
    internal IEnumerable<Rect> EditRegions=>regions;
    internal static JsonNode? DecorArt(JsonNode n)=>homeArt.At(n.Str("itemDefinitionId"))??homeArt.At("item.home.fixture."+n.Str("fixtureKind"));
    internal string? Reject(FurnitureDraft d,JsonNode? snapshot){
        if(d.Revision!=snapshot.Long("layoutRevision"))return "Layout changed. Select the furnishing again.";
        var eligibility=d.Item.Str("placementEligibility").Trim().ToLowerInvariant();
        if(eligibility is not ("" or "indoor_or_outdoor")&&eligibility!=(Zone=="front_yard"?"outdoor":"indoor"))return "For "+eligibility+" use only.";
        var b=d.Footprint;
        if(b.Width<=0||b.Height<=0||!PlacementArea.Contains(b)||!regions.Any(r=>r.Contains(b)))return "Outside the placement area.";
        bool Overlaps(Rect r)=>r.Left<b.Right&&r.Right>b.Left&&r.Top<b.Bottom&&r.Bottom>b.Top;
        foreach(var (name,r) in Clearances){
            if(!Overlaps(r)||name=="mailbox"&&d.Item.Str("fixtureKind")=="mailbox"||name=="storage"&&d.Item.Str("fixtureKind")=="shared_storage_chest")continue;
            return "Keep the "+name+" clear.";
        }
        static bool Rug(JsonNode? item)=>item.Str("itemDefinitionId").Contains("rug",StringComparison.OrdinalIgnoreCase);
        if(!Rug(d.Item))foreach(var row in snapshot.Rows("placements")){
            if(!row.Bool("isMaterialized")||row.Str("placementState")!="active"||row.Str("zoneKey")!=Zone||row.Str("floorId")!=Floor||
               row.Str("furnishingId")==d.Item.Str("furnishingId"))continue;
            var item=snapshot.Rows("furnishings").FirstOrDefault(x=>x.Str("furnishingId")==row.Str("furnishingId"));
            if(item!=null&&!Rug(item)&&Overlaps(new FurnitureDraft(item,row,IndoorMovement.Position(row),d.Revision).Footprint))return "Overlaps "+item.Str("displayName")+".";
        }
        return null;
    }
}

internal sealed partial class IndoorView
{
    internal string? Lease;
    internal bool Editing=>Lease!=null;
    internal Point? EditCenter;
    internal FurnitureDraft? Draft;
    Point dragOrigin,dragStart;
    bool pan,dragged;
    internal Action? Dropped;
    internal void EndDrag(){
        if(!pan&&dragged&&Draft!=null)Dropped?.Invoke();
        dragged=false;
    }
    internal string EditCaption=>Draft==null?"Edit Mode   Drag furniture or use Home":Draft.Item.Str("displayName")+"   "+Draft.Angle+"°   "+(Scene?.Reject(Draft,Furnishings)??"Home to save");
    internal void ClearEdit(){Lease=null;pending=null;Draft=null;EditCenter=null;ReleaseMouseCapture();InvalidateVisual();}
    internal JsonNode? Placement(JsonNode item)=>Furnishings.Rows("placements").FirstOrDefault(p=>p.Str("furnishingId")==item.Str("furnishingId")&&p.Bool("isMaterialized")&&p.Str("placementState")=="active");
    internal Point DefaultPosition(JsonNode item)=>item.Str("fixtureKind") switch{
        "shared_storage_chest"=>new(Local.PlanKey==IndoorScene.Expanded?-1090:-470,0),
        "mailbox"=>Local.PlanKey==IndoorScene.Expanded?new(-970,-400):new(-485,-200),
        _=>Scene!.Spawn+new Vector(150,150)
    };
    internal void SelectFurniture(JsonNode item){
        var row=Placement(item);
        var p=row==null?DefaultPosition(item):IndoorMovement.Position(row);
        Draft=new(item,row,p,Furnishings.Long("layoutRevision"));EditCenter=p;InvalidateVisual();
    }
    FurnitureDraft? pending;
    internal Action? PickUp;
    internal Func<bool>? EditLocked;
    internal void ApplyLayout(JsonNode snapshot){
        Furnishings=snapshot;Scene?.Furnish(snapshot);
        if(pending!=null&&snapshot.Long("layoutRevision")>pending.Revision){
            var previous=pending;pending=null;
            if(Draft==previous){
                var item=snapshot.Rows("furnishings").FirstOrDefault(n=>n.Str("furnishingId")==previous.Item.Str("furnishingId"));
                Draft=item!=null&&Placement(item) is {} row&&row.Str("zoneKey")==Local.Zone?
                    new(item,row,IndoorMovement.Position(row),snapshot.Long("layoutRevision")):null;
            }
        }
        InvalidateVisual();
    }
    internal void Saved(FurnitureDraft d,bool remove){
        if(Draft!=d)return;
        if(remove)Draft=null;
        else {pending=d;if(Furnishings!=null)ApplyLayout(Furnishings);}
        InvalidateVisual();
    }
    internal (Rect Art,Rect Left,Rect Right,Rect Pick) EditBounds(FurnitureDraft d,IndoorScene.Projection camera){
        var art=IndoorScene.DecorArt(d.Item);var p=camera.Screen(d.Position);
        double w=art.Num("width",d.Item.Num("footprintWidthCm"))*camera.Scale,h=art.Num("depth",d.Item.Num("footprintDepthCm"))*camera.Scale;
        var rect=new Rect(p.X-w/2,p.Y-h/2,w,h);
        var rotated=new RotateTransform(-d.Angle,p.X,p.Y).TransformBounds(rect);
        double dx=Math.Max(30,rotated.Width/2)+33;
        return (rect,new(p.X-dx-21,p.Y-21,42,42),new(p.X+dx-21,p.Y-21,42,42),
            d.CanRemove?new(p.X-42,p.Y+Math.Max(28,rotated.Height/2)+12,84,34):Rect.Empty);
    }
    internal void EditPress(Point p){
        if(!Editing||Scene==null||EditLocked?.Invoke()==true)return;
        var camera=Scene.CameraAt(EditCenter??Local.DisplayLocation,ActualWidth,ActualHeight);
        var world=camera.Center+new Vector(p.X-ActualWidth/2,ActualHeight/2-p.Y)/camera.Scale;
        bool Hit(Point center,double w,double h)=>Math.Abs(center.X-world.X)<=Math.Max(28/camera.Scale,w/2)&&Math.Abs(center.Y-world.Y)<=Math.Max(28/camera.Scale,h/2);
        if(Draft is {} d){
            var buttons=EditBounds(d,camera);
            if(buttons.Pick.Contains(p)){PickUp?.Invoke();return;}
            if(buttons.Left.Contains(p)||buttons.Right.Contains(p)){
                RotateDraft(buttons.Left.Contains(p)?-15:15);
                if(Scene.Reject(d,Furnishings)==null)Dropped?.Invoke();
                return;
            }
        }
        if(Draft==null||!Hit(Draft.Position,Draft.Footprint.Width,Draft.Footprint.Height)){
            var hit=Scene.Furniture.Where(f=>f.Id!=Draft?.Item.Str("furnishingId")&&Hit(f.Anchor,f.Width,f.Height)).MinBy(f=>(f.Anchor-world).LengthSquared);
            var item=Furnishings.Rows("furnishings").FirstOrDefault(n=>n.Str("furnishingId")==hit?.Id);
            if(item!=null)SelectFurniture(item);else Draft=null;
        }
        EditCenter=camera.Center;dragged=false;pan=Draft==null;dragStart=p;dragOrigin=Draft?.Position??camera.Center;
        CaptureMouse();InvalidateVisual();
    }
    void EditDrag(Point p){
        if(Scene==null)return;
        var delta=new Vector(p.X-dragStart.X,dragStart.Y-p.Y)/Scene.Camera;
        if(!dragged&&(p-dragStart).Length<8)return;
        dragged=true;
        if(pan)EditCenter=Scene.CameraAt(dragOrigin-delta,ActualWidth,ActualHeight).Center;
        else if(Draft!=null)Draft.Position=FurnitureDraft.Snap(dragOrigin+delta);
        InvalidateVisual();
    }
    internal void RotateDraft(int step){if(Draft!=null){Draft.Angle=(Draft.Angle+step+360)%360;InvalidateVisual();}}
    static void DrawPlacementGrid(DrawingContext dc,IndoorScene scene,IndoorScene.Projection camera){
        var minor=new Pen(new SolidColorBrush(Color.FromArgb(52,244,222,176)),1);
        var major=new Pen(new SolidColorBrush(Color.FromArgb(105,244,222,176)),1);
        foreach(var r in scene.EditRegions){
            for(double x=Math.Ceiling(r.Left/50)*50;x<=r.Right;x+=50)dc.DrawLine(x%100==0?major:minor,camera.Screen(new(x,r.Top)),camera.Screen(new(x,r.Bottom)));
            for(double y=Math.Ceiling(r.Top/50)*50;y<=r.Bottom;y+=50)dc.DrawLine(y%100==0?major:minor,camera.Screen(new(r.Left,y)),camera.Screen(new(r.Right,y)));
        }
    }
    void DrawDecoration(DrawingContext dc,IndoorScene scene,IndoorScene.Projection camera){
        if(Draft is not {} d)return;
        var (rect,left,right,pick)=EditBounds(d,camera);
        var p=camera.Screen(d.Position);bool valid=scene.Reject(d,Furnishings)==null;
        dc.PushTransform(new RotateTransform(-d.Angle,p.X,p.Y));
        if(catalog.Art(IndoorScene.DecorArt(d.Item).Str("key")) is {} img)dc.DrawImage(img,rect);
        dc.DrawRoundedRectangle(null,new Pen(new SolidColorBrush(valid?Color.FromArgb(235,110,214,132):Color.FromArgb(235,231,91,78)),3),rect,6,6);
        dc.Pop();
        void Arrow(Rect r,string glyph){
            var center=new Point(r.X+21,r.Y+21);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(238,37,47,43)),new Pen(new SolidColorBrush(valid?Color.FromRgb(115,221,145):Color.FromRgb(234,102,90)),2),center,21,21);
            RoomText(dc,glyph,center.X,center.Y+7,22,Brushes.White);
        }
        Arrow(left,"\u21b6");Arrow(right,"\u21b7");
        if(!pick.IsEmpty){
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(242,37,47,43)),new Pen(new SolidColorBrush(Color.FromRgb(238,196,98)),2),pick,9,9);
            RoomText(dc,"Pick Up",p.X,pick.Y+21,12,Brushes.White);
        }
    }
}

public sealed partial class MainWindow
{
    long renewEditAt;
    async Task RefreshPlacementInventory(IndoorView view,CancellationToken ct){
        try{
            var root=await api!.GetAsync(HomeApi+"/furnishings?instanceId="+Uri.EscapeDataString(view.Local.Id),ct);
            var snapshot=root.At("furnishings") as JsonObject??root;
            if(view==indoor&&view.Editing&&snapshot.Str("homeId")==view.Home&&snapshot.Str("instanceId")==view.Local.Id&&snapshot.Long("layoutRevision")>=view.Furnishings.Long("layoutRevision")){
                view.ApplyLayout(snapshot);
                if(homeHub is {} hub)_=RequestRoom(view,hub,"RequestServices",ct);
            }
        }catch{if(!ct.IsCancellationRequested)RefreshFurniture(view);}
    }
    internal static JsonNode? FromBackpack(IndoorView view,JsonNode item){
        if(!view.Owner||!view.Editing||!CanMoveItem(item)||item.Int("quantity")<=item.Int("reservedQuantity")||item.Str("inventoryItemId")=="")return null;
        return view.Furnishings.Rows("furnishings").FirstOrDefault(n=>n.Bool("isInventoryBacked")&&!n.Bool("isPermanentFixture")&&
            n.Str("inventoryItemId").Equals(item.Str("inventoryItemId"),StringComparison.OrdinalIgnoreCase)&&view.Placement(n)==null);
    }
    void WireDecoration(IndoorView view){
        view.AllowDrop=true;
        JsonNode? Match(DragEventArgs e)=>!housingBusy&&view==indoor&&view.Editing&&e.Data.GetDataPresent("IRLMMO.Inventory",false)&&
            e.Data.GetData("IRLMMO.Inventory",false) is ItemDrag d&&d.Data==panelData.GetValueOrDefault("Inventory")?FromBackpack(view,d.Item):null;
        view.DragOver+=(_,e)=>{e.Handled=true;e.Effects=Match(e)==null?DragDropEffects.None:DragDropEffects.Move;};
        view.Drop+=(_,e)=>{
            e.Handled=true;e.Effects=DragDropEffects.None;
            if(Match(e) is not {} item||view.Scene==null)return;
            var p=e.GetPosition(view);var camera=view.Scene.CameraAt(view.EditCenter??view.Local.DisplayLocation,view.ActualWidth,view.ActualHeight);
            view.SelectFurniture(item);view.EditCenter=camera.Center;
            view.Draft!.Position=FurnitureDraft.Snap(camera.Center+new Vector(p.X-view.ActualWidth/2,view.ActualHeight/2-p.Y)/camera.Scale);
            ClosePanel("Inventory");e.Effects=DragDropEffects.Move;
            ShowInteractionNotice("Adjust the placement, then press Enter to save.");
        };
        view.PickUp=()=>_=SaveDecoration(view,true);
        view.EditLocked=()=>housingBusy;
        view.Dropped=()=>{
            if(view.Draft is not {} d||view.Scene==null||housingBusy||preview)return;
            if(view.Scene.Reject(d,view.Furnishings) is {} reason){
                if(d.Original!=null){d.Position=IndoorMovement.Position(d.Original);d.Angle=d.Original.Int("rotationDegrees");}
                ShowInteractionNotice(reason);return;
            }
            if(d.Original==null||d.Position!=IndoorMovement.Position(d.Original)||d.Angle!=d.Original.Int("rotationDegrees"))_=SaveDecoration(view);
        };
    }
    bool HandleEditKey(IndoorView view,Key key,bool repeat){
        if(housingBusy)return false;
        if(key==Key.Escape){
            if(!repeat){if(view.Draft!=null)view.Draft=null;else _=FinishDecoration(view);}
            return true;
        }
        if(view.Draft is not {} d)return false;
        switch(key){
            case Key.Enter:if(!repeat)_=SaveDecoration(view);break;
            case Key.R:view.RotateDraft(15);break;
            case Key.Up:d.Position+=new Vector(0,25);break;
            case Key.Down:d.Position+=new Vector(0,-25);break;
            case Key.Left:d.Position+=new Vector(-25,0);break;
            case Key.Right:d.Position+=new Vector(25,0);break;
            default:return false;
        }
        view.InvalidateVisual();return true;
    }
    static long Renewal(JsonNode lease)=>Environment.TickCount64+Math.Max(5L,lease.Int("renewEverySeconds",20))*1000;
    void RefreshFurniture(IndoorView view){
        if(homeHub is not {} hub||worldLifetime==null||indoor!=view)return;
        foreach(string name in new[]{"RequestFurnishings","RequestServices"})_=RequestRoom(view,hub,name,worldLifetime.Token);
    }
    async Task BeginDecoration(IndoorView view,bool staged=false){
        if(!view.Owner||view!=indoor||view.Editing||!view.Ready||changingFloor||changingRoom||housingBusy||worldLifetime==null)return;
        var ct=worldLifetime.Token;var hub=homeHub;
        if(view.Furnishings==null){RefreshFurniture(view);ShowInteractionNotice("Waiting for furnishings.");return;}
        housingBusy=true;held.Clear();
        try{
            if(preview)view.Lease="preview";
            else{
                if(hub==null)return;
                var lease=await hub.InvokeAsync<JsonNode>("BeginEdit",view.Local.Id,ct);
                if(ct.IsCancellationRequested||homeHub!=hub||view!=indoor)return;
                if(lease.Str("leaseToken")=="")throw new InvalidOperationException();
                view.Lease=lease.Str("leaseToken");renewEditAt=Renewal(lease);
            }
            ClosePanel("Housing");view.EditCenter=view.Local.DisplayLocation;
            if(staged)FurnitureList(view,true);
            else ShowInteractionNotice("Drag to move and save. Wheel rotates. Enter saves. Home opens tools.");
        }catch{if(!ct.IsCancellationRequested)ShowInteractionNotice("Cannot start editing. Check that no other session is editing.");}
        finally{if(!ct.IsCancellationRequested)housingBusy=false;}
    }
    async Task RenewDecoration(IndoorView view,HubConnection hub,CancellationToken ct){
        var token=view.Lease;renewEditAt=long.MaxValue;
        try{
            var lease=await hub.InvokeAsync<JsonNode>("RenewEdit",view.Local.Id,token,ct);
            if(homeHub!=hub||view.Lease!=token)return;
            if(lease.Str("leaseToken")=="")throw new InvalidOperationException();
            view.Lease=lease.Str("leaseToken");renewEditAt=Renewal(lease);
        }catch{if(homeHub==hub&&view.Lease==token){ResetHousing();ShowInteractionNotice("Editing ended. Could not renew access.");RefreshFurniture(view);}}
    }
    async Task FinishDecoration(IndoorView view){
        if(view!=indoor||housingBusy||!view.Editing)return;
        var token=view.Lease;ResetHousing();
        if(preview||homeHub is not {} hub||worldLifetime==null)return;
        try{await hub.InvokeAsync("EndEdit",view.Local.Id,token,worldLifetime.Token);}
        catch{if(homeHub==hub)ReconnectRoom(view,hub);}
    }
    (string,string,Action)[] DecorationMenu(IndoorView view){
        List<(string,string,Action)> rows=[];
        if(view.Draft is {} d){
            rows.Add(("Save "+d.Item.Str("displayName"),"hud_gui_home",()=>_=SaveDecoration(view)));
            rows.Add(("Rotate 15°","hud_gui_location",()=>view.RotateDraft(15)));
            rows.Add(("Fine adjustment","hud_gui_location",()=>{
                var list=new StackPanel();
                foreach(var (name,x,y) in new[]{("Up",0,25),("Down",0,-25),("Left",-25,0),("Right",25,0)})
                    HomeRow(list,name,()=>{d.Position+=new Vector(x,y);view.InvalidateVisual();});
                HomeRow(list,"Rotate left",()=>view.RotateDraft(-15));HomeRow(list,"Rotate right",()=>view.RotateDraft(15));
                HousingPanel("ui250","Adjust "+d.Item.Str("displayName"),list);
            }));
            if(d.CanRemove)rows.Add(("Pick Up","hud_gui_home",()=>_=SaveDecoration(view,true)));
            if(d.Item.Bool("isPermanentFixture"))rows.Add(("Reset fixture","hud_gui_home",()=>{d.Position=view.DefaultPosition(d.Item);d.Angle=0;view.InvalidateVisual();}));
            rows.Add(("Cancel selection","hud_gui_location",()=>{view.Draft=null;view.InvalidateVisual();}));
        }
        if(Staged(view).Any())rows.Add(("Housing Move Storage","hud_gui_inventory",()=>FurnitureList(view,true)));
        rows.Add(("Furnishings","hud_gui_home",()=>FurnitureList(view)));
        rows.Add(("Finish Editing","hud_gui_location",()=>{if(view.Draft!=null)HomeConfirm("Finish Editing","Discard the current selection?","Finish",()=>_=FinishDecoration(view));else _=FinishDecoration(view);}));
        return rows.ToArray();
    }
    static IEnumerable<JsonNode> Staged(IndoorView view)=>view.Furnishings.Rows("furnishings").Where(i=>i.Bool("isInventoryBacked")&&!i.Bool("isPermanentFixture")&&i.Str("containerScope")=="home_staging"&&view.Placement(i)==null);
    void FurnitureList(IndoorView view,bool staged=false){
        var rows=new StackPanel();
        if(staged&&!view.Editing)HomeRow(rows,"Start Editing",()=>_=BeginDecoration(view,true),true);
        foreach(var item in (staged?Staged(view):view.Furnishings.Rows("furnishings")).OrderBy(i=>i.Str("displayName"))){
            var p=view.Placement(item);
            if(!view.Owner&&p==null)continue;
            var title=item.Str("displayName")+"   "+(p==null?item.Str("containerScope").Replace('_',' '):view.Rooms.GetValueOrDefault(p.Str("zoneKey"))?.Name);
            if(!view.Editing||p!=null&&p.Str("zoneKey")!=view.Local.Zone){HomeText(rows,title);continue;}
            var button=Button(title,()=>{view.SelectFurniture(item);ClosePanel("Housing");});
            var icon=new Image{Source=catalog.Art(IndoorScene.DecorArt(item).Str("key")),Width=44,Height=44};
            var strip=Stack(icon,Label(title,13,cream));strip.Orientation=Orientation.Horizontal;button.Content=strip;rows.Children.Add(button);
        }
        if(rows.Children.Count==0)HomeText(rows,"No furnishings here.");
        HousingPanel(staged?"ui278":"ui250",staged?"Housing Move Storage":"Furnishings",rows);
    }
    async Task SaveDecoration(IndoorView view,bool remove=false){
        if(view!=indoor||housingBusy||worldLifetime==null||!view.Editing||view.Draft is not {} d||view.Scene==null)return;
        if(!remove&&view.Scene.Reject(d,view.Furnishings) is {} error){ShowInteractionNotice(error);return;}
        if(remove&&!d.CanRemove)return;
        if(preview){ShowInteractionNotice("Local preview does not save furniture.");return;}
        var hub=homeHub;if(hub==null)return;
        var ct=worldLifetime.Token;housingBusy=true;
        try{
            var (method,cmd)=d.Request(view.Local,view.Lease!,remove);
            await hub.InvokeAsync<JsonNode>(method,cmd,ct);
            if(homeHub!=hub)return;
            view.Saved(d,remove);ClosePanel("Inventory");ClosePanel("Housing");ShowInteractionNotice(remove?"Returned to inventory.":"Furnishing saved.");
        }catch{if(homeHub==hub)ShowInteractionNotice("Change could not be confirmed. Check placement and inventory space, then reselect.");}
        finally{if(!ct.IsCancellationRequested){housingBusy=false;if(homeHub==hub)RefreshFurniture(view);}}
    }
}
