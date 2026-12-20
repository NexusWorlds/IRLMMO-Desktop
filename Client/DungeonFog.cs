using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// Render only. Tile and actor visibility still come from the authorized seen rows.
internal sealed class DungeonFog(int tint=0x101514)
{
    (int Y,int First,int Last)[] terrain=[];
    (int Y,int First,int Last)[] walls=[];
    int radius;
    (int Y,int First,int Last)[] sight=[];
    (int X1,int Y1,int X2,int Y2)[] rooms=[];
    BitmapSource? image;
    int left,top,wide,high;

    internal void Apply(int r,(int,int,int)[] spans,(int,int,int,int)[] clear,(int,int,int)[]? surface=null,
        (int,int,int)[]? art=null, (int X,int Y)? here=null)
    {
        surface??=[];
        art??=[];
        // Sight history only grows when new tiles are discovered.
        if(r>0 && here is {} p &&
           surface.Any(s=>s.Item1==p.Y && p.X>=s.Item2 && p.X<=s.Item3) &&
           !spans.Any(s=>s.Item1==p.Y && p.X>=s.Item2 && p.X<=s.Item3))
            spans=[..spans,(p.Y,p.X,p.X)];
        if(!surface.SequenceEqual(terrain) || !art.SequenceEqual(walls))image=null;
        walls=art;
        terrain=surface;
        if(radius!=r || !spans.SequenceEqual(sight) || !clear.SequenceEqual(rooms)) image=null;
        radius=Math.Clamp(r,0,24);
        sight=spans;
        rooms=clear;
    }

    // Minimum opacity merges overlapping areas without dark seams.
    internal byte[] Raster(int x,int y,int width,int height,int step)
    {
        int w=width*step,h=height*step;
        var pixels=new byte[w*h];
        Array.Fill(pixels,(byte)255);
        var covered=Coverage(x,y,width,height);
        // A two-tile join can extend 2.5 * sqrt(2) tiles from the floor centre.
        int wallRadius=walls.Length==0?radius:Math.Max(6,radius);
        double feather=Math.Min(2.75,radius*.65);
        foreach(var (cy,first,last) in sight)
        {
            double mid=(cy-y+.5)*step,a=(first-x+.5)*step,b=(last-x+.5)*step;
            int range=wallRadius*step;
            if(mid+range<0 || mid-range>=h || b+range<0 || a-range>=w)continue;
            for(int j=Math.Max(0,(int)(mid-range));j<Math.Min(h,Math.Ceiling(mid+range));j++)
            {
                double dy=(j+.5-mid)/step;
                for(int i=Math.Max(0,(int)(a-range));i<Math.Min(w,Math.Ceiling(b+range));i++)
                {
                    int index=j*w+i;
                    if(pixels[index]==0)continue;
                    double dx=Math.Max(0,Math.Max(a-i-.5,i+.5-b))/step;
                    bool wall=radius<7 && walls.Length!=0 && covered[(j/step+2)*(width+4)+i/step+2]==2;
                    double distance=Math.Sqrt(dx*dx+dy*dy);
                    double t=Math.Clamp(wall?(wallRadius-distance)/2.4:(radius-distance)/feather,0,1);
                    pixels[index]=Math.Min(pixels[index],(byte)Math.Round(255*(1-t*t*(3-2*t))));
                }
            }
        }
        foreach(var (x1,y1,x2,y2) in rooms)
        {
            int start=Math.Max(0,(x1-x)*step),end=Math.Min(w,(x2+1-x)*step);
            if(start>=end)continue;
            for(int j=Math.Max(0,(y1-y)*step);j<Math.Min(h,(y2+1-y)*step);j++)
                Array.Clear(pixels,j*w+start,end-start);
        }
        Soften(pixels,covered,x,y,width,height,step);
        return pixels;
    }

    // The outer edge of each explored span fades inward. The halo keeps the
    // result independent of the camera and does not disclose any hidden tiles.
    byte[] Coverage(int x,int y,int width,int height)
    {
        int stride=width+4;
        // A wall face and its outer cap can extend outside the floor radius.
        var covered=new byte[stride*(height+4)];
        void Mark((int,int,int)[] rows,byte kind)
        {
            foreach(var (row,first,last) in rows)
            {
                int j=row-y+2,start=Math.Max(0,first-x+2),end=Math.Min(stride,last-x+3);
                if(j>=0 && j<height+4 && start<end)Array.Fill(covered,kind,j*stride+start,end-start);
            }
        }
        Mark(terrain,1);
        Mark(walls,2);
        return covered;
    }

    void Soften(byte[] pixels,byte[] covered,int x,int y,int width,int height,int step)
    {
        if(terrain.Length==0 && walls.Length==0)return;
        int stride=width+4,w=width*step;
        double feather=Math.Min(1.45,radius*.6);
        int n=step*2+1;
        var trim=new byte[n*n];
        var shade=new byte[n*n];
        for(int i=0;i<shade.Length;i++)
        {
            double dx=Math.Max(0,i%n-.5)/step,dy=Math.Max(0,i/n-.5)/step;
            double distance=Math.Sqrt(dx*dx+dy*dy);
            double edge=Math.Min(1,distance/.4);
            trim[i]=(byte)Math.Round(255*(1-edge*edge*(3-2*edge)));
            double u=Math.Min(1,distance/feather);
            u*=2-u; // Keep the outer wall trim readable before the last fade to black.
            shade[i]=(byte)Math.Round(255*(1-u*u*(3-2*u)));
        }
        for(int ty=0;ty<height;ty++)for(int tx=0;tx<width;tx++)
        {
            int at=(ty+2)*stride+tx+2,start=(ty*w+tx)*step;
            if(covered[at]==0)
            {
                for(int j=0;j<step;j++)Array.Fill(pixels,(byte)255,start+j*w,step);
                continue;
            }
            bool wall=covered[at]==2;
            if(wall && rooms.Any(r=>tx+x>=r.X1-2 && tx+x<=r.X2+2 && ty+y>=r.Y1-2 && ty+y<=r.Y2+2))
                for(int j=0;j<step;j++)Array.Clear(pixels,start+j*w,step);
            var falloff=wall?trim:shade;
            for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++)
            {
                if(covered[at+dy*stride+dx]!=0)continue;
                if(!wall && covered[at+(dy/2)*stride+dx/2]==2)continue;
                for(int j=0;j<step;j++)
                {
                    int ry=dy<0?j+1+(-dy-1)*step:Math.Max(0,dy*step-j);
                    for(int i=0;i<step;i++)
                    {
                        int rx=dx<0?i+1+(-dx-1)*step:Math.Max(0,dx*step-i);
                        int index=start+j*w+i;
                        pixels[index]=Math.Max(pixels[index],falloff[ry*n+rx]);
                    }
                }
            }
        }
    }

    internal void Draw(DrawingContext dc,Point origin,double tile,double width,double height)
    {
        if(radius==0 || sight.Length==0 || tile<=0)return;
        int x=(int)Math.Floor(-origin.X/tile),y=(int)Math.Floor(-origin.Y/tile);
        int w=(int)Math.Ceiling(width/tile)+1,h=(int)Math.Ceiling(height/tile)+1;
        // Limit the mask to the playable coordinate range at editor overview zoom.
        int right=Math.Min(1024,x+w),bottom=Math.Min(1024,y+h);
        x=Math.Max(0,x);y=Math.Max(0,y);
        if(x>=right||y>=bottom)return;
        if(image==null || x<left || y<top || right>left+wide || bottom>top+high)
        {
            left=x-4;top=y-4;wide=right-x+8;high=bottom-y+8;
            int step=Math.Clamp(1024/Math.Max(wide,high),1,8);
            var alpha=Raster(left,top,wide,high,step);
            var colors=new int[alpha.Length];
            for(int i=0;i<colors.Length;i++)colors[i]=(alpha[i]<<24)|tint;
            image=BitmapSource.Create(wide*step,high*step,96,96,PixelFormats.Bgra32,null,colors,wide*step*4);
            image.Freeze();
        }
        dc.DrawImage(image,new Rect(origin.X+left*tile,origin.Y+top*tile,wide*tile,high*tile));
    }
}
