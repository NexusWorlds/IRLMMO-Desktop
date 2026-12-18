using System.Windows;
using System.Windows.Controls;

namespace IRLMMO.Desktop;

internal sealed partial class CombatView
{
    internal Func<int,(bool Enabled,double Left,double Total,bool Queued)>? Practice;
    internal Func<string,string>? PracticeHelp;
    readonly Dictionary<string,FrameworkElement> practiceNodes=[];
    void RememberPractice(SharedUi ui){
        foreach(var (key,value) in ui.Elements)practiceNodes[key]=value;
    }
    internal FrameworkElement? PracticeTarget(string key,int slot=-1){
        if(key.StartsWith("slot_")&&int.TryParse(key[5..],out int i))slot=i;
        if(slot is >=0 and <8)return actionButtons[slot];
        return key switch{
            "potion"=>MainWindow.PracticeButtons(bagPanel).FirstOrDefault(b=>b.Content is Grid),
            "command"=>commandTray?.Children.OfType<Button>().FirstOrDefault(),
            "player"=>practiceNodes.GetValueOrDefault("party"),
            "harmony"=>bardStatus?.Children.OfType<Border>().FirstOrDefault(),
            "phrases"=>bardStatus?.Children.OfType<Button>().FirstOrDefault(),
            "retreat"=>actionButtons[7],
            _=>practiceNodes.GetValueOrDefault(key switch{
                "header"=>"header","player_health"=>"partyHp","target_health"=>"enemyHp","resource"=>"partyEnergy",
                "enemy_cast"=>"enemyCast","enemy_focus"=>"focus","incoming" or "warning"=>"announcement","grid"=>"actions",
                "mechanic"=>"engine","companion"=>"partyClassPet","effects"=>"enemyBuff","player_cast"=>"partyCast",
                "feedback"=>"status",_=>""})};
    }
    internal void TrainingHit(bool complete)=>actors.OfType<TrainingDummy>().FirstOrDefault()?.Hit(complete);
    internal void ClosePracticeChoices(){ClosePetCommands();CloseBag();SetAllyTargets([]);}
    internal void ClosePracticeInfo(){CloseInspection();ClosePhrasebook();}
}
