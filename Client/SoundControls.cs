using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private void AddSoundControls(StackPanel list,WindowForm form){
        list.Children.Add(form.Text("section",form.Part("section").Str("text")));
        for(int i=0;i<GameAudio.Labels.Length;i++){
            int channel=i;
            var body=new StackPanel();
            var row=new DockPanel();
            var percent=form.Text("detail",audio.Level(i)+"%",false);
            DockPanel.SetDock(percent,Dock.Right);row.Children.Add(percent);
            row.Children.Add(form.Text("cardTitle",GameAudio.Labels[i],false));body.Children.Add(row);
            var track=form.Part("slider");var played=form.Part("played");
            var slider=form.Bind(new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,
                Value=audio.Level(i),Height=Math.Max(44,track.Num("h")),VerticalContentAlignment=VerticalAlignment.Center,
                Foreground=UiCatalog.Brush(played,"fill","#EDB253"),Background=UiCatalog.Brush(track,"fill","#192B42")},"slider",false);
            System.Windows.Automation.AutomationProperties.SetName(slider,GameAudio.Labels[i]);
            slider.ValueChanged+=(_,_)=>{int value=(int)slider.Value;percent.Text=value+"%";audio.Set(channel,value);};
            body.Children.Add(slider);list.Children.Add(form.Card(body));
        }
        list.Children.Add(form.Text("body",form.Part("body").Str("text")));
    }
    private CombatFeedback? worldFeedback;
    private void PlayGameplayCue(GameplayRequest request,System.Text.Json.Nodes.JsonNode result){
        var path=request.Path;
        if(path.EndsWith("/classes/switch")){
            if(result.At("operation").Str("resultCode",result.Str("resultCode"))!="class_switch_completed"||map==null)return;
            string id=JsonSerializer.SerializeToNode(request.Body).Str("targetClassId");
            var tint=id switch{"warrior"=>"E87044","paladin"=>"FFDC70","hunter"=>"79C961","bard"=>"E8709E","mage"=>"5CADFF","priest"=>"FFE89A",
                "necromancer"=>"A670E0","warlock"=>"C15BD5","chloromancer"=>"5BCA81","dark_knight"=>"B1487E",_=>"74B8FF"};
            worldFeedback?.Show("ASTRAL_RITUAL",SelfAnchor()??map.PlayerEffectPoint,false,tint,180);
            worldFeedback?.Show("BUFF_MAJOR",SelfAnchor()??map.PlayerEffectPoint,false,tint,540);
            audio.WorldEffect("class_switch_warp",180);
        }else if(path.EndsWith("/equipment/equip")){
            var body=JsonSerializer.SerializeToNode(request.Body);
            audio.Play(body.Str("slotKey") switch{
                "main_hand" or "off_hand" or "ranged"=>"EQUIP_WEAPON",
                "neck" or "necklace" or "ring_1" or "ring_2" or "trinket" or "trinket_1" or "trinket_2"=>"EQUIP_JEWELRY",
                _=>"EQUIP_ARMOR"});
        }else if(path.EndsWith("/move")||path.EndsWith("/unequip"))audio.Play("MOVE_ITEM");
        else if(path.EndsWith("/consumables/use")||path.EndsWith("/learn-item"))audio.Play("USE_ITEM");
        else audio.Play("SELECT");
    }
}
