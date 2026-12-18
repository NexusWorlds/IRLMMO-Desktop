using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private async Task CheckRecoveryScreenAsync(Action<string,int,int> render){
        if(!preview||map==null||radar==null)throw new InvalidOperationException("Recovery tests require a local world.");
        var now=DateTimeOffset.UtcNow;
        var ghost=new JsonObject{["lifeState"]="ghost",["worldState"]="ghost",["serverTimeUtc"]=now.ToString("O")};
        ObserveRecovery(ghost);
        var point=map.Position.Offset(-16,8);
        var k=new JsonObject{["veilkeeperId"]="guide",["latitude"]=point.Latitude,["longitude"]=point.Longitude,
            ["questIndicator"]="quest",["interactionRadiusMeters"]=18};
        var roster=ghost.DeepClone();
        roster["veilkeepers"]=new JsonArray(k);roster["callAvailableAt"]=now.AddMinutes(4).ToString("O");
        ObserveRecovery(roster,true);
        if(!await map.PrepareVeilAsync())throw new InvalidOperationException("Reaper animation failed to load.");
        radar.Actors=map.RadarActors;radar.InvalidateVisual();
        render("smoke-ghost.png",1440,900);
        var actor=map.Keepers.Single();
        if(!map.Spectral||map.SelectActor(map.Actors.First(a=>a.Kind=="npc"))||recovery.Stack.Children.Count!=3)throw new InvalidOperationException("Ghost HUD or interaction lock failed.");
        if(ActorRadialMenu.Actions(actor,map.Position.Offset(80,0)).Any(a=>a.Enabled&&a.Id!="close"))throw new InvalidOperationException("Out-of-range Veilkeeper action enabled.");
        roster["callAvailableAt"]=now.AddSeconds(-1).ToString("O");ObserveRecovery(roster,true);
        if(!recovery.Stack.Children.OfType<Button>().ElementAt(1).IsEnabled)throw new InvalidOperationException("Free call unavailable after expiry.");
        map.PressAt(map.RadialScreenCenter(actor));
        if(!map.HasSelection||!ActorRadialMenu.Actions(actor,map.Position).Any(a=>a.Id=="return_to_life"&&a.Enabled))throw new InvalidOperationException("Veilkeeper selection failed.");
        render("smoke-keeper.png",1440,900);
        map.ClearSelection();
        k["isFallback"]=true;ObserveRecovery(roster,true);
        if(recovery.Stack.Children.Count!=2)throw new InvalidOperationException("A called keeper must hide Call.");
        ShowLantern(actor.Id,new JsonObject{["status"]="offer",["title"]="Veilkeeper's Lantern",["dialogue"]="Bring the materials to bind the flame.",
            ["quantity"]=2,["items"]=new JsonArray(new JsonObject{["itemDefinitionId"]="graveiron_lantern_frame",["displayName"]="Graveiron Lantern Frame",["currentQuantity"]=1,["requiredQuantity"]=1,["satisfied"]=true})});
        render("smoke-lantern.png",1440,900);
        CloseLantern();
        ghost["canSelfRevive"]=true;ghost["lanternShardQuantity"]=2;ObserveRecovery(ghost);
        if(!recovery.Stack.Children.OfType<Button>().Last().IsEnabled)throw new InvalidOperationException("Server-authorized Lantern Shard disabled.");
        ghost["incomingOffer"]=new JsonObject{["offerId"]="offer",["reviverDisplayName"]="Fellow adventurer",["status"]="pending",["canAccept"]=true,["canDecline"]=true,["expiresAt"]=now.AddSeconds(30).ToString("O")};
        ObserveRecovery(ghost);
        render("smoke-revival.png",1440,900);
        if(recovery.Stack.Children.Count!=2||recovery.Notice==null)throw new InvalidOperationException("Missing incoming revival controls.");
        ObserveRecovery(new JsonObject{["lifeState"]="alive",["worldState"]="veil_grace",["serverTimeUtc"]=now.AddSeconds(1).ToString("O"),["veilGraceExpiresAt"]=now.AddSeconds(17).ToString("O")});
        ObserveRecovery(roster,true);
        if(recovery.Notice!=null||map.Spectral||!map.Protected||map.Keepers.Length!=0||recovery.Stack.Children.Count!=1)throw new InvalidOperationException("Stale roster reversed revival.");
        radar.Actors=map.RadarActors;radar.InvalidateVisual();
        await Task.Delay(420);render("smoke-grace.png",1440,900);
        ObserveRecovery(new JsonObject{["lifeState"]="alive",["worldState"]="exploring"});
        worldFeedback?.Stop();
        if(map.Protected||recovery.Stack.Children.Count!=0)throw new InvalidOperationException("Grace failed to expire.");
    }
}
