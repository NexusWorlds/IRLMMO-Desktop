using System.Text.Json.Nodes;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    long nextVitalsRead;
    bool readingVitals;

    // WorldCharacterStateController applies server values only for the selected adventurer.
    internal static bool ApplyVitals(JsonNode sheet,JsonNode response,string characterId)
    {
        if(string.IsNullOrWhiteSpace(characterId)||!response.Str("characterId").Equals(characterId,StringComparison.OrdinalIgnoreCase)
            ||response.At("vitals") is not JsonObject meters)return false;
        if(DateTimeOffset.TryParse(sheet.Str("serverTimeUtc"),out var current)
            &&DateTimeOffset.TryParse(response.Str("serverTimeUtc"),out var incoming)&&incoming<current)return false;
        sheet["vitals"]=meters.DeepClone();
        sheet["activeEffects"]=response.At("activeEffects")?.DeepClone();
        if(response.At("serverTimeUtc")!=null)sheet["serverTimeUtc"]=response.Str("serverTimeUtc");
        return true;
    }

    private async Task RefreshWorldVitalsAsync()
    {
        if(preview||readingVitals||worldLifetime==null||sheet==null||CombatOwnsInput||gameplayBusy||!IsActive||Environment.TickCount64<nextVitalsRead)return;
        readingVitals=true;
        nextVitalsRead=Environment.TickCount64+5000;
        var initial=sheet;
        int generation=worldGeneration;
        var ct=worldLifetime.Token;
        var fight=combatProgress;
        try{
            var result=await api!.GetAsync("/api/game/current-vitals",ct);
            if(generation!=worldGeneration||sheet!=initial||CombatOwnsInput||combatProgress!=fight||gameplayBusy)return;
            var previous=initial.At("vitals");
            var effects=initial.At("activeEffects");
            if(!ApplyVitals(initial,result,MyCharacterId))return;
            BindEffects(result);
            if(!JsonNode.DeepEquals(previous,initial.At("vitals")))RefreshPlayerHud();
            if(!JsonNode.DeepEquals(effects,initial.At("activeEffects"))&&(effects!=null||initial.Rows("activeEffects").Any())){
                var revised=await LoadCharacterDataAsync(ct,panels.ContainsKey("Character"));
                if(generation!=worldGeneration||sheet!=initial||CombatOwnsInput||combatProgress!=fight||gameplayBusy)return;
                if(revised.At("character").Str("characterId",MyCharacterId)!=MyCharacterId)return;
                revised["activeEffects"]=initial.At("activeEffects")?.DeepClone();
                sheet=revised;RefreshPlayerHud();
                if(panels.ContainsKey("Character")){panelData["Character"]=sheet;RenderCharacter(sheet);}
            }
        }catch(OperationCanceledException){}
        catch(Exception ex){System.Diagnostics.Debug.WriteLine("World vitals refresh deferred. "+ex.Message);}
        finally{readingVitals=false;}
    }
}
