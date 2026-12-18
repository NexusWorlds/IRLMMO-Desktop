using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task CheckGearAliases(Action<string,int,int> render,bool home)
    {
        if(home!=(indoor?.Cottage==true))throw new InvalidOperationException("Gear icon fixture in wrong location.");
        const string armor="equipment.crafted.leatherworking.bard.primal_hide.";
        const string jewelry="equipment.crafted.blacksmithing.jewelry.graveiron.";
        var slots=new (int Index,string Slot,string Name,string Key,string Art)[]{
            (0,"head","Primal Hide Grand Finale Hood",armor+"head","icon_bs_dark_knight_copper_head"),
            (2,"chest","Primal Hide Grand Finale Chest",armor+"chest","icon_bs_dark_knight_copper_chest"),
            (3,"hands","Primal Hide Grand Finale Gloves",armor+"hands","icon_bs_dark_knight_copper_hands"),
            (4,"legs","Primal Hide Grand Finale Legs",armor+"legs","icon_bs_dark_knight_copper_legs"),
            (5,"feet","Primal Hide Grand Finale Boots",armor+"feet","icon_bs_dark_knight_copper_feet"),
            (7,"neck","Graveiron Melee Necklace",jewelry+"melee_necklace","icon_bs_inventory_material_rare_dreadglass_shard"),
            (11,"ring_1","Graveiron Offensive Ring",jewelry+"offensive_ring","icon_bs_inventory_material_epic_hollowheart_crystal"),
            (12,"ring_2","Graveiron Defensive Ring",jewelry+"defensive_ring","icon_bs_jewelry_copper_offensive_ring")
        };
        var data=DemoData.Character.DeepClone();
        data["currentClass"]=new JsonObject{["className"]="Bard",["classId"]="bard",["level"]=50};
        var gear=new JsonArray();data["equipment"]=gear;
        foreach(var entry in slots){
            var item=new JsonObject{["name"]=entry.Name,["iconKey"]=entry.Key,["category"]=entry.Index<6?"equipment":"jewelry"};
            gear.Add(new JsonObject{["slotKey"]=entry.Slot,["item"]=item});
        }
        OpenPanel("Character");
        try{
            RenderCharacter(data);
            LayoutMerc();
            var tiles=new Dictionary<string,ImageSource>();
            IEnumerable<DependencyObject> Tree(DependencyObject node){
                yield return node;
                for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                    foreach(var child in Tree(VisualTreeHelper.GetChild(node,i)))yield return child;
            }
            foreach(var node in Tree(panelHosts["Character"]).ToArray()){
                if(node is AnimatedAvatar avatar)await avatar.PrimeAsync();
                if(node is FrameworkElement {Tag:string tag}&&tag.StartsWith("sheet.slotIcon.")&&
                    VisualTreeHelper.GetChild(node,1) is Image {Source:{} image})tiles[tag]=image;
            }
            static byte[] Pixels(ImageSource? source){
                if(source is not BitmapSource bitmap)throw new InvalidOperationException("Undecodable gear alias.");
                var rgba=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
                var pixels=new byte[rgba.PixelWidth*rgba.PixelHeight*4];rgba.CopyPixels(pixels,rgba.PixelWidth*4,0);
                return pixels;
            }
            foreach(var entry in slots){
                var expected=Pixels(catalog.Art(entry.Art));
                if(!tiles.TryGetValue("sheet.slotIcon."+entry.Index,out var image)||!Pixels(image).SequenceEqual(expected)||
                    !Pixels(ItemArt("Inventory",new JsonObject{["iconKey"]=entry.Key})).SequenceEqual(expected))
                    throw new InvalidOperationException("Gear tile differs from Android "+entry.Slot+" in "+(home?"housing":"world"));
            }
            if(tiles.ContainsKey("sheet.slotIcon.10"))throw new InvalidOperationException("Empty off hand has artwork.");
            render(home?"smoke-icons-home.png":"smoke-icons-world.png",1440,900);
        }finally{ClosePanel("Character");}
    }
}
