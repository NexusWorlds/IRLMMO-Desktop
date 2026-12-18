using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

public sealed partial class MainWindow
{
    private Canvas? playerHud;

    private void RefreshPlayerHud()
    {
        RefreshPetCard();
        if (playerHud is not { } surface || surface.ActualWidth <= 0 || surface.ActualHeight <= 0) return;
        surface.Children.Clear();
        var width = surface.ActualWidth; var height = surface.ActualHeight;
        JsonNode? Node(string id) => catalog.Node("WorldHud.editor.json", id);
        void Add(string id, FrameworkElement element) => Place(element, Node(id), surface, width, height);
        TextBlock Text(string id, string value)
        {
            var n = Node(id);
            var t = Label(value, n.Num("font", 11), UiCatalog.Brush(n, "ink", "#FFE2A2"), n.Bool("bold"));
            t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = value; t.Tag = n.Str("binding");
            return t;
        }
        void Meter(string id, JsonNode? vital)
        {
            var n = Node(id); var corner = new CornerRadius(Math.Clamp(n.Num("radius", 4), 0, 12));
            double max = vital.Num("maximum"), current = vital.Num("current");
            var ratio = max > 0 ? Math.Clamp(current / max, 0, 1) : 0;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - ratio, GridUnitType.Star) });
            var fill = new Border { Background = UiCatalog.Brush(n, "ink", "#498C50"), CornerRadius = corner };
            grid.Children.Add(fill);
            var bar = new Border { Background = UiCatalog.Brush(n, "fill", "#532C2B"), CornerRadius = corner, Child = grid, ClipToBounds = true, ToolTip = max > 0 ? $"{current:0} / {max:0}" : "Unavailable", Tag = n.Str("binding") };
            Add(id, bar);
        }
        var portrait = new AnimatedAvatar(preview ? SpineAvatar.PreviewAppearance : SpineAvatar.SheetAppearance(sheet,character), "portrait");
        Add("hud_player_portrait", portrait);
        var currentClass = sheet.At("currentClass");
        var playerName = sheet.At("character").Str("name", character.Str("name", "Adventurer"));
        var className = currentClass.Str("className", character.Str("currentClassName"));
        var level = Math.Max(1,currentClass.Int("level", character.Int("level", 1)));
        Add("hud_player_name", Text("hud_player_name", playerName));
        Add("hud_player_class", Text("hud_player_class", $"{className} · Lv {level}"));
        var health = sheet.At("vitals").At("health"); var resource = sheet.At("vitals").At("classResource");
        Meter("hud_player_health", health);
        var healthText = Text("hud_player_healthText", health.Num("maximum") > 0 ? $"{Math.Clamp(health.Num("current"),0,health.Num("maximum")):N0} / {health.Num("maximum"):N0}" : "- / -");
        healthText.TextAlignment = TextAlignment.Center; healthText.IsHitTestVisible = false;
        Add("hud_player_healthText", healthText);
        Meter("hud_player_resource", resource);
        PortraitEffects(surface);
        if (map != null) { map.Nameplate = playerName; map.InvalidateVisual(); }
    }
}
