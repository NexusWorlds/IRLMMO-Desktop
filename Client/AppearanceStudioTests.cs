using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    async Task StudioFixtures(Func<string,Task> capture){
        var look=SpineAvatar.PreviewAppearance.DeepClone();
        look["gearRightStyle"]=1000;look["gearLeftStyle"]=1000;
        var offer=JsonNode.Parse("""
            {"version":1,"characterId":"hero","inventoryItemId":"bottle","revision":"r1","choices":[
             {"id":"a","name":"Ember oil","targetId":"r","targetName":"Giant Candy Cane","operation":"apply","enabled":true,"activeName":"Frost","bonusLabel":"+3 fire damage","durationLabel":"30 min"},
             {"id":"b","name":"Winter oil","targetId":"r","targetName":"Giant Candy Cane","operation":"apply","enabled":true},
             {"id":"c","name":"Ember oil","targetId":"l","targetName":"Christmas Wreath","operation":"apply","enabled":false,"reason":"Requires a main-hand weapon."}]}
            """)!;
        foreach(var row in offer.Rows("choices"))row["effectiveAppearance"]=look.DeepClone();
        var main=offer.Rows("choices").First();
        main["expiresAtUtc"]=DateTimeOffset.UtcNow.AddMinutes(3).ToString("O");
        main["effectiveAppearance"]!["equipmentVisuals"]=JsonNode.Parse("""
            {"gearRightStyle":{"version":2,"style":1000,"color":"#FFFFFF","accent":"#FFFFFF","strength":0,"pulse":0,"periodMs":2000,
            "effect":{"kind":"fire","x":0,"y":0,"size":80,"speed":92,"density":12,"opacity":90,"behind":false,"color":"#FD5328","curve":-24,"coreColor":"#FFDD40",
              "second":{"kind":"sparkles","x":0,"y":10,"size":102,"speed":75,"density":7,"opacity":100,"behind":false,"color":"#FFE491"}}}}
            """);
        var snowfall=JsonNode.Parse("""{"kind":"snow","color":"#B2EFFA","x":0,"y":50,"size":160,"speed":65,"opacity":95,"density":18,"behind":false}""");
        if(StudioGroups(offer,"other","bottle").Length!=0 || StudioGroups(offer,"hero","wrong").Length!=0)
            throw new Exception("Mismatched choice accepted.");
        static IEnumerable<DependencyObject> ChildrenOf(DependencyObject parent){
            for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent);i++){
                var child=System.Windows.Media.VisualTreeHelper.GetChild(parent,i);
                yield return child;
                foreach(var node in ChildrenOf(child))yield return node;
            }
        }
        Button ButtonFor(string tag)=>ChildrenOf(panelHosts["Appearance"]).OfType<Button>().Single(b=>Equals(b.Tag,"ui."+tag));
        void Click(string key)=>ButtonFor(key).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        ShowStudio(null,"hero",null,look);
        if(ButtonFor("apply").IsEnabled)throw new Exception("Missing choices enabled.");
        await capture("studio-empty");Click("close");
        ShowStudio(offer,"hero","bottle",look);
        await capture("studio");Click("apply");
        if(!Equals(ButtonFor("apply").Content,"Confirm apply"))throw new Exception("Missing confirmation.");
        await capture("studio-confirm");Click("next1");
        if(!Equals(ButtonFor("apply").Content,"Apply"))throw new Exception("Confirmation survived selection change.");
        Click("prev1");Click("next0");
        if(ButtonFor("apply").IsEnabled)throw new Exception("Ineligible target enabled.");
        await capture("studio-blocked");Click("prev0");Click("close");
        offer.AsObject().Remove("inventoryItemId");
        main["operation"]="remove";main["effectiveAppearance"]=look.DeepClone();
        ShowStudio(offer,"hero",null,look);
        if(!Equals(ButtonFor("apply").Content,"Remove"))throw new Exception("Missing removal action.");
        await capture("studio-remove");Click("close");
        snowfall!["second"]=JsonNode.Parse("""{"kind":"glow","x":0,"y":-52,"size":135,"speed":100,"density":12,"opacity":82,"behind":true,"color":"#CF66FF","endColor":"#26CFFF","spread":155,"lifetime":115}""");
        main["effectiveAppearance"]!["actorEffect"]=snowfall;
        main["petVisualAssetKey"]="pet.bat";main["operation"]="equip";main["name"]="Winter flurry";main["targetName"]="Bat";
        main.AsObject().Remove("activeName");main.AsObject().Remove("expiresAtUtc");main.AsObject().Remove("durationLabel");main.AsObject().Remove("bonusLabel");
        ShowStudio(offer,"hero",null,look);
        if(!ButtonFor("apply").IsEnabled)throw new Exception("Pet offer disabled.");
        await ChildrenOf(panelHosts["Appearance"]).OfType<GalleryActor>().Single().Prime();
        await capture("studio-pet");Click("close");
    }
}
