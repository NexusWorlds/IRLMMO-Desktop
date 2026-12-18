using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// Native input binding for the existing account.field.password / newPassword /
// confirmation editor nodes. The eye is part of the platform input control.
internal sealed class PasswordField : Border
{
    private readonly PasswordBox masked;
    private readonly TextBox visible;
    private readonly Button eye;
    private readonly Brush ink;
    public bool IsRevealed { get; private set; }
    public string Password => IsRevealed ? visible.Text : masked.Password;

    public PasswordField(JsonNode? design, string label)
    {
        Tag = design.Str("id");
        Background = UiCatalog.Brush(design, "fill", "#0B1526");
        BorderBrush = UiCatalog.Brush(design, "stroke", "#586E84");
        BorderThickness = new Thickness(Math.Max(1, design.Num("line", 1)));
        CornerRadius = new CornerRadius(Math.Clamp(design.Num("radius", 9), 0, 24));
        ink = UiCatalog.Brush(design, "ink", "#F4E7CD");
        MinHeight = Math.Max(36, design.Num("h", 51));
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
        masked = new PasswordBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 4, 8), VerticalContentAlignment = VerticalAlignment.Center };
        visible = new TextBox { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(10, 8, 4, 8), VerticalContentAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, IsUndoEnabled = false };
        AutomationProperties.SetName(masked, label);
        AutomationProperties.SetName(visible, label);
        grid.Children.Add(masked);
        grid.Children.Add(visible);
        var hint = new TextBlock { Text = label, Foreground = ink, FontSize=design.Num("font",15), Margin = new Thickness(14,0,4,0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible=false };
        grid.Children.Add(hint);
        void UpdateHint() => hint.Visibility = masked.Password.Length==0 && visible.Text.Length==0 ? Visibility.Visible : Visibility.Collapsed;
        masked.PasswordChanged += (_,_)=>UpdateHint(); visible.TextChanged += (_,_)=>UpdateHint();
        eye = new Button { Padding = new Thickness(6), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Margin = new Thickness(2), VerticalAlignment = VerticalAlignment.Stretch };
        eye.Click += (_, _) => SetRevealed(!IsRevealed);
        Grid.SetColumn(eye, 1); grid.Children.Add(eye);
        Child = grid;
        UpdateEye();
        Unloaded += (_, _) => Conceal();
    }

    private void UpdateEye()
    {
        var geometry = Geometry.Parse(IsRevealed
            ? "M 2,12 Q 12,1 22,12 Q 12,23 2,12 Z M 12,8 A 4,4 0 1 0 12,16 A 4,4 0 1 0 12,8 M 3,3 L 21,21"
            : "M 2,12 Q 12,1 22,12 Q 12,23 2,12 Z M 12,8 A 4,4 0 1 0 12,16 A 4,4 0 1 0 12,8");
        eye.Content = new System.Windows.Shapes.Path { Data = geometry, Stroke = ink, StrokeThickness = 1.8, Width = 23, Height = 23, Stretch = Stretch.Uniform, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        var action = IsRevealed ? "Hide password" : "Show password";
        eye.ToolTip = action;
        AutomationProperties.SetName(eye, action);
    }

    private void SetRevealed(bool reveal, bool focus = true)
    {
        if (reveal == IsRevealed) return;
        if (reveal)
        {
            visible.Text = masked.Password;
            masked.Clear(); masked.Visibility = Visibility.Collapsed; visible.Visibility = Visibility.Visible;
            if (focus) { visible.Focus(); visible.CaretIndex = visible.Text.Length; }
        }
        else
        {
            masked.Password = visible.Text;
            visible.Clear(); visible.Visibility = Visibility.Collapsed; masked.Visibility = Visibility.Visible;
            if (focus) masked.Focus();
        }
        IsRevealed = reveal;
        UpdateEye();
    }

    public void Conceal() => SetRevealed(false, false);
    public void Clear() { masked.Clear(); visible.Clear(); Conceal(); }
}
