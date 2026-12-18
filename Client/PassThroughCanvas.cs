using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IRLMMO.Desktop;

// A HUD canvas is an overlay, not an invisible full-screen input surface.
// WPF still hit-tests descendant buttons, cards and draggable windows first.
internal sealed class PassThroughCanvas : Canvas
{
    protected override HitTestResult? HitTestCore(PointHitTestParameters p)=>null;
}
