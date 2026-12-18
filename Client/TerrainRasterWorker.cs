using System.Collections.Concurrent;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// WPF's vector rasterizer runs on a dedicated STA, never on the keyboard/UI
// dispatcher. Only frozen bitmaps are published to the UI. One outstanding
// request per map prevents fast pans from building an obsolete job backlog.
internal sealed class TerrainRasterWorker : IDisposable
{
    readonly BlockingCollection<(Func<BitmapSource> render,TaskCompletionSource<BitmapSource> promise)> work = new(1);
    readonly Thread thread;
    public TerrainRasterWorker()
    {
        thread=new Thread(Run){IsBackground=true,Name="IRLMMO terrain rasterizer"};
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
    }
    void Run()
    {
        foreach(var item in work.GetConsumingEnumerable())
            try { item.promise.TrySetResult(item.render()); }
            catch(Exception ex){item.promise.TrySetException(ex);}
    }
    public Task<BitmapSource> RenderAsync(Func<BitmapSource> render)
    {
        var promise=new TaskCompletionSource<BitmapSource>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!work.TryAdd((render,promise)))promise.TrySetException(new InvalidOperationException("Terrain queue full"));
        return promise.Task;
    }
    public void Dispose(){work.CompleteAdding();}
}
