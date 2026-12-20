using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal static class DungeonGateArt
{
    private static BitmapSource Load(string name){
        using var data=typeof(DungeonGateArt).Assembly.GetManifestResourceStream(name)!;
        var frame=BitmapFrame.Create(data,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        frame.Freeze();return frame;
    }
    private static readonly BitmapSource sheet=Load("dungeon_gates.png"),detail=Load("dungeon_details.png");
    private static readonly Dictionary<int,BitmapSource> tiles=[];
    internal static BitmapSource Tile(int index){
        if(tiles.TryGetValue(index,out var tile))return tile;
        int half=sheet.PixelWidth/2;
        var rect=index switch{
            4=>new Int32Rect(128,64,64,128),
            5=>new Int32Rect(384,960,64,64),
            6=>new Int32Rect(0,928,64,96),
            _=>new Int32Rect(index%2*half+3,index/2*half+3,half-6,half-6)
        };
        tile=new CroppedBitmap(index>=4?detail:sheet,rect);tile.Freeze();tiles[index]=tile;return tile;
    }
    internal static int Style(string? style)=>style switch{"Portcullis"=>1,"Rock"=>2,"Trapdoor"=>3,"Secret"=>4,_=>0};
    // Stone doorway jambs on the dungeon sheet. The wall supplies the lintel and posts.
    internal static int Opening(int index,Func<int,int,int,string?> asset)=>Fit(index,asset).Facing;
    internal static (int Facing,int Row) Fit(int index,Func<int,int,int,string?> asset,bool autoAlign=true)
    {
        if(index is <0 or >2)return (-1,0);
        bool Pair(int first,int cap,int dy)
        {
            var left=asset(-1,0,first);
            return left!=null && left==asset(1,0,first+2) ||
                asset(0,0,first+1) is {} center && center==asset(0,dy,cap);
        }
        if(Pair(167,152,-1))return (0,0);
        if(Pair(215,232,1))return (2,0);
        // Some gates block the inner threshold. Fit the leaf to the next row
        // only for a complete south opening on that very same atlas.
        if(autoAlign && asset(0,0,200) is {Length:>0} id && asset(0,1,216)==id && asset(0,2,232)==id)
            return (2,1);
        return (-1,0);
    }

    // Project the leaf once per material. Coordinates are in the 64 px wall tile:
    // 88 px under the lintel, narrowing to 65 px at the threshold.
    private static readonly Dictionary<int,BitmapSource> panels=[];
    private static BitmapSource Panel(int index)
    {
        if(panels.TryGetValue(index,out var panel))return panel;
        var crop=index switch{
            1=>new Int32Rect(736,198,410,412),
            2=>new Int32Rect(109,829,407,410),
            _=>new Int32Rect(109,198,410,420)
        };
        var source=new FormatConvertedBitmap(new CroppedBitmap(sheet,crop),PixelFormats.Pbgra32,null,0);
        int stride=crop.Width*4;
        var pixels=new byte[stride*crop.Height];
        source.CopyPixels(pixels,stride,0);
        const int w=88*6,h=64*6;
        var result=new byte[w*h*4];
        for(int y=0;y<h;y++){
            double v=(y+.5)/h, span=88-23*v;
            int row=(int)(v*65/span*crop.Height)*stride;
            for(int x=0;x<w;x++){
                double u=(x+.5-w*.5)/(6*span)+.5;
                if(u<0||u>=1)continue;
                int src=row+(int)(u*crop.Width)*4,dst=(y*w+x)*4;
                double light=.56+.44*Math.Min(1,Math.Min(u,1-u)*18);
                for(int c=0;c<3;c++)result[dst+c]=(byte)(light*pixels[src+c]);
                result[dst+3]=pixels[src+3];
            }
        }
        panel=BitmapSource.Create(w,h,96,96,PixelFormats.Pbgra32,null,result,w*4);
        panel.Freeze();panels[index]=panel;return panel;
    }

    private static readonly StreamGeometry aperture=MakeAperture();
    private static StreamGeometry MakeAperture()
    {
        var g=new StreamGeometry();
        using(var ctx=g.Open()){
            ctx.BeginFigure(new(-12,0),true,true);
            ctx.PolyLineTo([new(76,0),new(64.5,64),new(-.5,64)],true,false);
        }
        g.Freeze();return g;
    }
    private static readonly LinearGradientBrush shade=new(new GradientStopCollection{
        new(Color.FromArgb(165,19,12,25),0),new(Color.FromArgb(0,19,12,25),.19),
        new(Color.FromArgb(0,19,12,25),.89),new(Color.FromArgb(120,19,12,25),1)
    },90);

    private static void Inset(DrawingContext dc,Rect bounds,int index,int opening,int transition,double amount)
    {
        dc.PushTransform(new TranslateTransform(bounds.X,bounds.Y));
        dc.PushTransform(new ScaleTransform(bounds.Width/64,bounds.Height/64));
        dc.PushTransform(new RotateTransform(90*opening,32,32));
        dc.PushClip(aperture);
        double dx=transition switch{3=>-88*amount,4=>88*amount,_=>0};
        double dy=transition switch{1=>-64*amount,2=>64*amount,_=>0};
        // As the bars lift, their lower edge must still meet both jambs.
        if(dy<0)dy*=88.0/65;
        double scale=1-23*dy/(88*64);
        dc.DrawImage(Panel(index),new Rect(32-44*scale+dx,dy,88*scale,64*scale));
        dc.DrawRectangle(shade,null,new Rect(-12,0,88,64));
        dc.Pop();dc.Pop();dc.Pop();dc.Pop();
    }
    internal static void Paint(DrawingContext dc,Rect bounds,int index,int facing,int transition,double amount,int opening=-1){
        if(opening>=0 && index is >=0 and <=2){
            if(amount<1)Inset(dc,bounds,index,opening,transition,amount);
            return;
        }
        double side=bounds.Width;
        dc.PushTransform(new RotateTransform(90*facing,bounds.X+side/2,bounds.Y+side/2));
        dc.PushClip(new RectangleGeometry(bounds));
        if(index==5)dc.DrawImage(Tile(6),bounds);
        if(amount<1){
            var r=bounds;
            r.Offset(transition switch{3=>-amount*side,4=>amount*side,_=>0},transition switch{1=>-amount*side,2=>amount*side,_=>0});
            dc.DrawImage(Tile(index),r);
        }
        dc.Pop();dc.Pop();
    }
}
