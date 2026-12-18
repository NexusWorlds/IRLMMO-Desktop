using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace IRLMMO.Desktop;

// Visual-only desktop equivalent of Android's drag shadow. The normal WPF
// drag payload/effects still own the transaction; the overlay never takes input.
internal sealed class DragGhost : IDisposable
{
    internal const double IconSize=52;
    private readonly Grid root;
    private readonly Canvas overlay;
    private readonly FrameworkElement icon;
    private readonly DispatcherTimer timer;
    private bool disposed;
    [StructLayout(LayoutKind.Sequential)] private struct ScreenPoint { public int X,Y; }
    [DllImport("user32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool GetCursorPos(out ScreenPoint point);

    internal DragGhost(Grid root,FrameworkElement icon,bool trackCursor=true)
    {
        this.root=root;this.icon=icon;
        icon.Width=IconSize;icon.Height=IconSize;icon.IsHitTestVisible=false;
        overlay=new Canvas { IsHitTestVisible=false,Focusable=false,ClipToBounds=true,Opacity=.92 };
        overlay.Children.Add(icon);Panel.SetZIndex(overlay,int.MaxValue);root.Children.Add(overlay);
        timer=new DispatcherTimer(DispatcherPriority.Render,root.Dispatcher){Interval=TimeSpan.FromMilliseconds(16)};
        timer.Tick+=OnTick;
        if(trackCursor){FollowPointer();timer.Start();}
    }
    internal FrameworkElement Visual=>overlay;
    private void OnTick(object? sender,EventArgs e)=>FollowPointer();
    internal static Point PositionFor(Point pointer,Size viewport)
    {
        // Keep the system drop cursor visible, including at the right/bottom edges.
        const double offset=14;
        double x=pointer.X+offset,y=pointer.Y+offset;
        if(x+IconSize>viewport.Width)x=pointer.X-offset-IconSize;
        if(y+IconSize>viewport.Height)y=pointer.Y-offset-IconSize;
        return new Point(Math.Clamp(x,0,Math.Max(0,viewport.Width-IconSize)),Math.Clamp(y,0,Math.Max(0,viewport.Height-IconSize)));
    }
    internal void MoveTo(Point pointer)
    {
        if(disposed)return;
        var viewport=new Size(root.ActualWidth,root.ActualHeight);
        overlay.Visibility=pointer.X>=0&&pointer.Y>=0&&pointer.X<=viewport.Width&&pointer.Y<=viewport.Height?Visibility.Visible:Visibility.Hidden;
        var location=PositionFor(pointer,viewport);Canvas.SetLeft(icon,location.X);Canvas.SetTop(icon,location.Y);
    }
    internal void FollowPointer()
    {
        if(disposed||PresentationSource.FromVisual(root)==null)return;
        if(GetCursorPos(out var screen))MoveTo(root.PointFromScreen(new Point(screen.X,screen.Y)));
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;timer.Stop();timer.Tick-=OnTick;root.Children.Remove(overlay);overlay.Children.Clear();
    }
}
