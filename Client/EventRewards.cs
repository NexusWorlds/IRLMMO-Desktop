using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    sealed partial class EventMarkers
    {
        readonly LinkedList<JsonNode> rewards=new();
        readonly HashSet<string> queued=new(StringComparer.OrdinalIgnoreCase);
        bool showingReward,acknowledging,deferred;
        long offerAfter;
        internal Task Acknowledgement {get;private set;}=Task.CompletedTask;
        internal bool RewardVisible=>showingReward;
        internal int Waiting=>rewards.Count;

        void QueueRewards(JsonNode response){
            deferred=false;
            foreach(var r in response.Rows("pendingRewards").OrderBy(r=>
                DateTimeOffset.TryParse(r.Str("rewardGrantedAt"),out var granted)?granted:DateTimeOffset.UnixEpoch)){
                string id=r.Str("participationId");
                if(!Guid.TryParse(id,out var key)||key==Guid.Empty||!queued.Add(id))continue;
                rewards.AddLast(r);
            }
        }

        internal void OfferReward(long now){
            if(rewards.First==null||now<offerAfter||showingReward||acknowledging||deferred||notice!=null||
                !Outdoor||host.CombatOwnsInput||host.InProcedural||map.Spectral||host.tradePrompt!=null||
                host.lanternDialog!=null||host.changingRoom||host.closing)return;
            var reward=rewards.First.Value;
            var title=names.GetValueOrDefault(reward.Str("worldEventInstanceId"));
            string definition=title.Definition??reward.Str("eventDefinitionId");
            string name=title.Name??reward.Str("eventDisplayName");
            bool bone=definition.Equals("world_event.minor.bone_rising.v1",StringComparison.OrdinalIgnoreCase);
            bool slime=string.IsNullOrWhiteSpace(definition)||definition.Equals("world_event.minor.slime_bloom.v1",StringComparison.OrdinalIgnoreCase);
            int phase=reward.Int("phaseNumber",1);
            const string doc="Windows.editor.json";
            var frame=host.catalog.Node(doc,"ui262")!.DeepClone();
            SharedUi Scope()=>new(host.catalog,doc,"Phone",frame.Str("when"));
            var ui=Scope();
            var values=ui.Values;
            values["ui.status"]=string.IsNullOrWhiteSpace(name)?bone?"THE BONE RISING":slime?"SLIME BLOOM":"WORLD EVENT":name.ToUpperInvariant();
            values["ui.section"]=phase switch{
                1=>bone?"THE RESTLESS DEAD — CLEARED":slime?"THE BLOOM BEGINS — CLEARED":"PHASE 1 — CLEARED",
                2=>bone?"THE GRAVES — BROKEN":slime?"THE BLOOM SPREADS — CLEARED":"PHASE 2 — CLEARED",
                _=>bone?"BONE WARDEN DEFEATED":slime?"BLOOMHEART DEFEATED":"FINAL PHASE — CLEARED"
            };
            long xp=reward.Long("classExperienceAwarded"),bonus=reward.Long("bonusExperienceAwarded"),gold=reward.Long("goldAwarded");
            if(xp>0)values["ui.xp"]=$"+{xp} Class XP"+(bonus>0&&bonus<=xp?$" (+{bonus:N0} bonus XP)":"");
            else ui.Hidden.Add("ui.xp");
            if(gold>0)values["ui.gold"]=$"Gold  +{gold}";else ui.Hidden.Add("ui.gold");
            int before=reward.Int("previousLevel",1),after=reward.Int("newLevel",1);
            if(after>before)values["ui.level"]=$"Level {before} → {after}";else ui.Hidden.Add("ui.level");
            values["ui.primary"]=phase>=3?"RETURN TO WORLD":"CONTINUE";

            var list=frame.Rows("children").Single(p=>p.Str("binding")=="ui.list");
            var rows=list.At("children")!.AsArray();
            JsonNode Part(string role)=>list.Rows("children").Single(p=>p.Str("binding")=="ui."+role);
            var loot=Part("loot");var delivery=Part("delivery");
            int index=rows.IndexOf(loot);rows.Remove(loot);rows.Remove(delivery);
            foreach(var item in reward.Rows("loot")){
                var row=loot.DeepClone();var scope=Scope();
                scope.Values["ui.item"]=item.Str("displayName");
                scope.Values["ui.amount"]="×"+Math.Max(1,item.Int("quantity",1));
                var tile=row.Rows("children").Single(p=>p.Str("binding")=="ui.icon");
                // WorldEventRewardModal passes crafting_material and the default common quality.
                var material=new JsonObject{["category"]="crafting_material",["itemType"]="crafting_material",
                    ["itemDefinitionId"]=item.Str("itemDefinitionId"),["iconKey"]=item.Str("iconKey")};
                tile["stroke"]=ItemFrameColor(material);tile["line"]=2;tile["radius"]=9;tile["fill"]="#191F1B";
                var art=host.catalog.Graphic(host.PanelDocument("Inventory"),item.Str("iconKey"));
                var fallback=host.catalog.Art("icon_inventory_fallback_material");
                bool generic=art==null||art==fallback;
                var image=new Image{Source=art??fallback,Margin=new Thickness(generic?3:0),
                    Stretch=generic?Stretch.Uniform:Stretch.UniformToFill};
                System.Windows.Automation.AutomationProperties.SetName(image,item.Str("displayName"));
                scope.Controls["ui.icon"]=image;
                rows.Insert(index++,row);ui.RowScopes[row]=scope;
                if(item.Str("delivery").Equals("mail",StringComparison.OrdinalIgnoreCase)){
                    var mail=delivery.DeepClone();rows.Insert(index++,mail);ui.RowScopes[mail]=scope;
                    scope.Values["ui.delivery"]="Sent to Mail because your inventory was full.";
                }
            }
            bool accepted=false;
            ui.Actions["ui.close"]=()=>{if(showingReward&&reward==rewards.First?.Value)host.CloseTradePrompt();};
            ui.Actions["ui.primary"]=()=>{
                if(accepted||!showingReward||!Current||reward!=rewards.First?.Value)return;
                accepted=true;host.CloseTradePrompt();
                Acknowledgement=Acknowledge(reward);
            };
            host.held.Clear();map.ClearSelection();host.CloseHudMenu();
            host.ShowPrompt(ui,frame);showingReward=true;
            host.promptDismissed=()=>{showingReward=false;deferred=!accepted;};
        }

        async Task Acknowledge(JsonNode reward){
            var id=reward.Str("participationId");
            acknowledging=true;
            try{
                await api.PostAsync("/api/game/world-events/rewards/"+Uri.EscapeDataString(id)+"/acknowledge",ct:token);
                if(!Current)return;
                rewards.RemoveFirst();
                // Receipts report already granted rewards. Never apply a local XP, item or gold delta.
                var awards=LevelUpNotice.Awards(reward).ToArray();
                if(awards.Length!=0){
                    map.ClearSelection();
                    host.levelUp?.Enqueue(awards,()=>host.audio.WorldEffect("level_up"));
                    offerAfter=Environment.TickCount64+3500;
                }
                if(!host.preview)_=RefreshAward();
            }catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(Exception){
                if(!Current)return;
                queued.Remove(id);rewards.RemoveFirst();
                host.ShowInteractionNotice("Could not confirm this receipt. Unconfirmed rewards will appear again.");
            }finally{acknowledging=false;}
            OfferReward(Environment.TickCount64);
        }

        async Task RefreshAward(){
            try{
                await Task.Delay(180,token);
                if(!Current)return;
                host.nextVitalsRead=0;
                await Task.WhenAll(host.RefreshAfterRewardAsync(host.worldGeneration,token),
                    host.RefreshGoldAsync(true),host.RefreshQuestsAsync(true));
            }catch(OperationCanceledException){}
        }
    }
}
