using System.Text.Json.Nodes;
namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    void TacticalFeedback(JsonNode? actor,string id,JsonNode? p){
        var player=CombatApi.Player(snapshot,owner);if(player==null)return;
        string pid=player.Str("participantId");
        bool counter=p.Str("counterReadyFor").Equals(pid,StringComparison.OrdinalIgnoreCase);
        if(!counter&&actor.Str("participantId")!=pid)return;
        int oath=p.Int("paladinOathGained");
        string bonus=counter?"COUNTER READY":
            p.At("counterBonusPercent")!=null?"COUNTER +"+(int)p.Num("counterBonusPercent")+"%":
            p.At("verdictBonusPercent")!=null?"VERDICT +"+(int)p.Num("verdictBonusPercent")+"%":
            p.At("wardBonusPercent")!=null?"WARD +"+(int)p.Num("wardBonusPercent")+"%":
            p.Bool("armourExposed")?"ARMOUR EXPOSED":p.Bool("verdictWardReady")?"WARD EMPOWERED":p.Bool("paladinOathConsumed")?"OATH SPENT":"";
        string label=string.Join(" • ",new[]{bonus,oath>0&&!counter?"+"+oath+" OATH":""}.Where(x=>x!=""));
        if(bonus==""){if(oath>0)feedback.Float(label,"FFDC58",false,player);return;}
        if(actor.Str("participantId")==pid&&actionButtons.FirstOrDefault(b=>Equals(b?.Tag,id))?.Content is System.Windows.Controls.Grid grid){
            var flash=new System.Windows.Controls.Border{BorderBrush=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(113,248,154)),
                BorderThickness=new System.Windows.Thickness(3),CornerRadius=new System.Windows.CornerRadius(10),IsHitTestVisible=false};
            var fade=new System.Windows.Media.Animation.DoubleAnimation(1,0,TimeSpan.FromMilliseconds(500));
            fade.Completed+=(_,_)=>grid.Children.Remove(flash);grid.Children.Add(flash);flash.BeginAnimation(OpacityProperty,fade);
        }
        var source=actor.Str("team")=="enemies"?"paladin_aegis_ward":id;
        feedback.Float(label,"FFFFFF",false,player,icon:catalog.AbilityGraphic(Definition(source).Str("iconKey"),source),rim:"5ADD9D");
    }

    // The server identifies mechanic participants either directly or through
    // battlefield slot keys. Never infer damage or the outcome of a challenge.
    void SyncMechanics(DateTimeOffset now){
        var encounter=snapshot.At("encounterMechanic");if(encounter==null)return;
        string Slot(string key)=>key==""?"":snapshot.At("battlefield").Rows("slots").FirstOrDefault(s=>s.Str("slotKey").Equals(key,StringComparison.OrdinalIgnoreCase)).Str("participantId");
        void Visual(JsonNode source,string role,string pid,double left=0){
            if(!anchors.TryGetValue(pid,out var point)||ById(pid) is not {} p||!CombatApi.Living(p))return;
            var profile=source.At("presentation").Str("presentationProfileKey");
            if(Data.At("mechanics").At(profile).At(role) is {} spec)
                feedback.Show(spec.Str("key"),point,p.Str("team")=="enemies",spec.Str("tint"),key:profile+":"+role+":"+pid,duration:left,persistent:true);
        }
        var resource=encounter.At("managedResource");
        var waves=encounter.Rows("reinforcementWaves").Where(w=>!w.Bool("triggered")&&!w.Bool("cancelled")).ToArray();
        JsonNode? selected=null;double remaining=double.PositiveInfinity;
        foreach(var wave in waves){
            if(wave.At("linkedSiphon") is {} siphon&&siphon.At("startedAt")!=null&&siphon.At("completedAt")==null){
                selected??=wave;
                foreach(var link in siphon.Rows("links").Where(l=>l.At("resolvedAt")==null)){
                    string from=link.Str("sourceParticipantId"),to=link.Str("targetParticipantId");
                    if(anchors.TryGetValue(from,out var a)&&anchors.TryGetValue(to,out var b)&&ById(from) is {} f&&ById(to) is {} t&&CombatApi.Living(f)&&CombatApi.Living(t))
                        feedback.Link(wave.Str("waveKey")+":"+link.Str("linkKey"),a,b,siphon.Int("pulseIntervalMilliseconds"));
                }
            }else if(DateTimeOffset.TryParse(wave.Str("telegraphStartedAt"),out var start)){
                double left=wave.Num("telegraphDelayMilliseconds")-(now-start).TotalMilliseconds;
                if(left>0&&left<remaining){remaining=left;selected=wave;}
            }
        }
        if(resource!=null&&resource.At("completedAt")==null){
            Visual(resource,"trigger",resource.Str("triggerParticipantId"));
            Visual(resource,"target",Slot(resource.Str("reliefTargetSlotKey")));return;
        }
        if(selected==null)return;
        if(!double.IsFinite(remaining))remaining=0;
        Visual(selected,"trigger",selected.Str("triggerParticipantId"),remaining);
        Visual(selected,"assignedParticipant",selected.At("assignedParticipantChallenge").Str("assignedParticipantId"),remaining);
        var targets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var link in selected.At("linkedSiphon").Rows("links").Where(l=>l.At("resolvedAt")==null)){
            targets.Add(link.Str("sourceParticipantId"));targets.Add(link.Str("targetParticipantId"));
        }
        if(selected.Bool("spawnBeforeTelegraph")&&selected.At("survivalFailure")!=null)
            foreach(var spawn in selected.Rows("spawns"))targets.Add(spawn.Str("participantId"));
        foreach(var t in selected.At("concurrentTargetWindow").Rows("targets"))targets.Add(Slot(t.Str("slotKey")));
        targets.Add(Slot(selected.At("forbiddenTargetWindow").Str("targetSlotKey")));
        targets.Add(selected.At("directedFocus").Str("targetParticipantId"));
        var sequence=selected.At("orderedTargetSequence");
        if(sequence.At("stepSlotKeys") is JsonArray steps&&sequence.Int("currentStepIndex") is int i&&i>=0&&i<steps.Count)
            targets.Add(Slot(steps[i]?.ToString()??""));
        foreach(var target in targets)if(target!="")Visual(selected,"target",target,remaining);
    }
}
