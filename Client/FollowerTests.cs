using System.Text.Json.Nodes;
using System.Windows;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    JsonObject FullFormation(string owner){
        var members=new JsonArray();
        foreach(var (role,name) in new[]{("tank","[ai] Garrick Ironvale"),("healer","AI Priest 1"),("dps","AI Mage 1"),("support","AI Bard 1")})
            members.Add(new JsonObject{["characterId"]="fixture-"+role,["displayName"]=name,["memberKind"]="party_assistant",
                ["assistantRoleKey"]=role,["assistantFormationIndex"]=members.Count+1,["assistantSummonerCharacterId"]=owner,
                ["level"]=50,["effectiveAppearance"]=SpineAvatar.PreviewAppearance.DeepClone()});
        return new JsonObject{["members"]=members};
    }

    async Task CheckRoomAlerts(IndoorView room,string name,Action<string,int,int> render){
        var prior=finder;
        var now=DateTimeOffset.UtcNow;
        var data=System.Text.Json.JsonSerializer.SerializeToNode(new{
            activeEvent=new{id=name,boss=new{name="Cinderback"},closesAt=now.AddMinutes(4)},serverTimeUtc=now,canJoin=true
        })!;
        int reads=0;
        using var client=new GameApi("https://test.invalid",new SelfTest.FakeHandler{Handle=request=>{
            if(request.RequestUri!.AbsolutePath=="/api/auth/login")
                return Task.FromResult(SelfTest.Json("""{"accessToken":"mock","refreshToken":"mock","accessTokenExpiresAt":"2099-01-01T00:00:00Z","sessionId":"demo"}"""));
            if(request.RequestUri.AbsolutePath!="/api/game/world-bosses/current")throw new InvalidOperationException("Unexpected travel");
            reads++;
            return Task.FromResult(SelfTest.Json(data.ToJsonString()));
        }},"offline-room-boss");
        await client.LoginAsync("fixture@example.invalid","fixture");
        var session=finder=new(this,client,MyCharacterId,worldLifetime!.Token);
        try{
            async Task Refresh(){session.Notice();await session.Pending;UpdateSocialNotice();}
            await Refresh();
            if(room.Scene!.Dungeon!=null){
                if(reads!=0||session.Invitation!=null)throw new InvalidOperationException("Dungeon boss interruption");
                return;
            }
            if(displayedNotice?.Id!="summon:"+name)throw new InvalidOperationException(name+" missing summon");
            render("smoke-"+name+"-summon.png",1440,900);
            MercButtons(socialPopup!).Single(b=>Equals(b.Tag,"ui.dismiss")).RaiseEvent(
                new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            await Refresh();
            if(displayedNotice!=null||indoor!=room)throw new InvalidOperationException(name+" duplicate summon or unexpected travel");
            data["state"]="confirm";data["readyCheckId"]=name;data["readyCheckEndsAt"]=now.AddSeconds(28);
            await Refresh();
            if(displayedNotice?.Id!="ready:"+name)throw new InvalidOperationException(name+" missing ready check");
            render("smoke-"+name+"-review.png",1440,900);
            data["activeEvent"]=null;
            await Refresh();
            if(displayedNotice!=null)throw new InvalidOperationException(name+" stale notice");
        }finally{
            ClearSocialNotice();bossResponses.Remove("ui517");finder=prior;
        }
    }

    async Task CheckRoomFormation(IndoorView view,string name,Action<string,int,int> render){
        var prior=partyState;
        var cosmetic=map!.ActiveCompanion;var combat=map.ActiveClassPet;
        try{
            map.ActiveCompanion=new("griffin","Griffin","pet.griffin",false);
            map.ActiveClassPet=new("wolf","Wolf","enemy.wolf.gray",true);
            partyState=new JsonObject{["party"]=FullFormation(view.Local.Character)};
            RenderPartyHud();await view.PrimeAsync();view.InvalidateVisual();
            render("smoke-"+name+".png",1440,900);
            await CheckRoomAlerts(view,name,render);
            var feet=view.AssistantFeet.Concat(view.PetFeet.Take(2)).Append(view.Local.DisplayLocation).ToArray();
            var scene=view.Scene!;
            int expected=scene.Dungeon==null?0:4;
            if(view.AssistantFeet.Count()!=expected||feet.Length!=expected+3||!feet.SkipLast(1).All(scene.Allowed)
                ||partyState.At("party").Rows("members").Count()!=4)
                throw new InvalidOperationException(name+" missing or blocked follower "+string.Join(" / ",feet));
            for(int i=0;i<feet.Length;i++)for(int j=0;j<i;j++)
                if((feet[i]-feet[j]).Length*scene.Camera<32)
                    throw new InvalidOperationException(name+" overlapping party "+string.Join(" / ",feet));
        }finally{
            map.ActiveCompanion=cosmetic;map.ActiveClassPet=combat;partyState=prior;RenderPartyHud();view.InvalidateVisual();
        }
    }
}