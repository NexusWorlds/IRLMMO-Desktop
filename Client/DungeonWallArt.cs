using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

internal sealed partial class WorldMap
{
    sealed partial class StoneTiles
    {
        // Android's directional corner composites occupy different parts of
        // the same family atlas. Rotating the NW composite flips the lighting.
        static readonly int[][] Inner=[[57,58,73,74],[55,56,71,72],[23,24,39,40],[25,26,41,42]];
        static readonly int[][] Outer=[[16,17,32,33],[21,22,37,38],[101,102,117,118],[96,97,112,113]];
        readonly List<BitmapSource> atlases=[];
        internal readonly record struct ArtKey(int Family,string Role,int Direction,int Columns,int Rows);

        // Assemble each strip in source pixels before rotating. Separate
        // projected tiles can leave subpixel gaps in diagonal walls.
        BitmapSource Composite(ArtKey key){
            int w=manifest.Int("sourceTileWidthPx"),h=manifest.Int("sourceTileHeightPx");
            int width=w*key.Columns,height=h*key.Rows;
            int[] pixels=new int[width*height];
            var family=families[key.Family];
            int atlasCols=manifest.Int("atlasColumns");
            for(int y=0;y<key.Rows;y++){
                if(key.Role=="run"){
                    var tile=family[y==0?"wallOuter":"wallInner"][0].Tile;
                    var column=new FormatConvertedBitmap(tile,PixelFormats.Pbgra32,null,0);
                    column.CopyPixels(Int32Rect.Empty,pixels,width*4,y*h*width);
                    for(int row=y*h;row<(y+1)*h;row++){
                        for(int x=1;x<key.Columns;x++)
                            Array.Copy(pixels,row*width,pixels,row*width+x*w,w);
                    }
                }else{
                    var indices=(key.Role=="concave"?Inner:Outer)[key.Direction];
                    for(int x=0;x<2;x++){
                        int i=indices[2*y+x];
                        var src=new Int32Rect(i%atlasCols*w,i/atlasCols*h,w,h);
                        atlases[key.Family].CopyPixels(src,pixels,width*4,y*h*width+x*w);
                    }
                }
            }
            var result=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,pixels,width*4);
            result.Freeze();return result;
        }

        internal void PaintWall(DrawingContext dc,DungeonWalls.Piece piece,Dictionary<ArtKey,BitmapSource> cache){
            int family=Family(piece.Region);
            BitmapSource image;
            if(piece.Role is "run" or "concave" or "convex"){
                var key=new ArtKey(family,piece.Role,piece.Direction,piece.Columns,piece.Rows);
                if(!cache.TryGetValue(key,out var source))cache[key]=source=Composite(key);
                image=source;
            }else image=families[family][piece.Role][piece.Variant].Tile;
            var b=piece.Bounds;
            double width=piece.Turns%2==0?b.Width:b.Height,height=piece.Turns%2==0?b.Height:b.Width;
            var placement=Matrix.Identity;
            placement.Rotate(90*piece.Turns);
            placement.Translate(b.X+b.Width/2,b.Y+b.Height/2);
            placement.Append(piece.Frame);
            dc.PushTransform(new MatrixTransform(placement));
            dc.DrawImage(image,new Rect(-width/2,-height/2,width,height));
            dc.Pop();
        }
    }
}
