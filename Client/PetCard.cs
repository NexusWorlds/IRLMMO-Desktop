using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;

namespace IRLMMO.Desktop;

internal sealed partial class IndoorView
{
    internal Point? PetPoint {get;private set;}
}

internal sealed partial class WorldMap
{
    internal static PetVisual? SheetPet(JsonNode? data){
        var pet=data.At("activeClassPet");
        string source=pet.Str("sourceClassId");
        return source==""||source.Equals(data.At("currentClass").Str("classId"),StringComparison.OrdinalIgnoreCase)
            ?PetVisual.Parse(pet,true):null;
    }
    internal long MagicUntil;
    internal bool PetDown;
    internal Action? PetClicked;
    internal Point? PetPoint=>ActiveClassPet is {} pet&&FindActor("class_pet",localActorId+":"+pet.Id) is {} actor
        ?ActorScreenPoint(actor)-new Vector(0,22):null;
    internal WorldActor PresentPet(WorldActor actor,bool local)=>PetDown&&local&&actor.Kind=="class_pet"
        ?actor with {PetDown=true,Moving=false,Name="Down - "+actor.Name}:actor;
    internal sealed class PetImage(WorldMap owner,string key):FrameworkElement
    {
        internal bool Drawn {get;private set;}
        protected override void OnRender(DrawingContext dc){
            Drawn=owner.creatures.DrawBattle(dc,key,new Rect(RenderSize),true);
        }
    }
}

public sealed partial class MainWindow
{
    PetHealth petHealth=new();
    FrameworkElement? petCard;
    PetVisual? cardPet;
    (int Current,int Max)? cardVitals;
    bool PetDown=>map!=null&&petHealth.For(map.ActiveClassPet)?.Current==0;
    Point? CompanionAnchor()=>indoor!=null?indoor.PetPoint:map?.PetPoint;
    void PlacePetCard(){
        if(petCard!=null&&DesktopHudFrame(catalog,"hud_pet",root.ActualWidth,root.ActualHeight) is {} b)
            { System.Windows.Controls.Canvas.SetLeft(petCard,b.X);System.Windows.Controls.Canvas.SetTop(petCard,b.Y); }
    }
    void RefreshPetCard(){
        if(map==null||hud==null)return;
        var pet=map.Spectral?null:map.ActiveClassPet;
        if(FieldPolicy.Same(pet,WorldMap.SheetPet(sheet)))petHealth.Update(pet,sheet,false);
        var life=petHealth.For(pet);
        map.PetDown=life?.Current==0;
        if(pet==cardPet&&life==cardVitals)return;
        cardPet=pet;cardVitals=life;
        if(petCard!=null){hud.Children.Remove(petCard);petCard=null;}
        if(pet!=null&&life is {} hp&&DesktopHudFrame(catalog,"hud_pet",root.ActualWidth,root.ActualHeight) is {} box){
            var ui=new SharedUi(catalog,"WorldHud.editor.json",UiCatalog.Band(root.ActualWidth,root.ActualHeight));
            var image=new WorldMap.PetImage(map,pet.AssetKey);
            ui.Factories["hud_pet_portrait"]=(_,_)=>image;
            ui.Values["hud_pet_name"]=pet.Name;
            ui.Values["hud_pet_healthText"]=hp.Current==0?"Downed":$"{hp.Current:N0} / {hp.Max:N0}";
            ui.Meters["hud_pet_health"]=(double)hp.Current/hp.Max;
            petCard=ui.Render("hud_pet",box.Width,box.Height);
            petCard.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;OpenPetCommands();};
            hud.Children.Add(petCard);
            _=PrimePortrait(map,pet.AssetKey,image);
        }
        LayoutHud();
        static async Task PrimePortrait(WorldMap source,string key,FrameworkElement frame){
            try{if(await source.PrimePet(key))frame.InvalidateVisual();}
            catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.Message);}
        }
    }
}
