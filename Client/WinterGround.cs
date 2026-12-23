using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// Same unpremultiplied channels and integer shading as Android WinterGround.
internal static class WinterGround
{
    internal static BitmapSource Cover(BitmapSource source,bool yard)
    {
        var image=source.Format==PixelFormats.Bgra32?source:new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
        int stride=image.PixelWidth*4;
        var result=new WriteableBitmap(image.PixelWidth,image.PixelHeight,96,96,PixelFormats.Bgra32,null);
        var buffer=new byte[stride*32];
        for(int y=0;y<image.PixelHeight;y+=32){
            int rows=Math.Min(32,image.PixelHeight-y);
            var rect=new System.Windows.Int32Rect(0,y,image.PixelWidth,rows);
            image.CopyPixels(rect,buffer,stride,0);
            for(int i=0;i<rows*stride;i+=4){
                int b=buffer[i],g=buffer[i+1],r=buffer[i+2];
                if(yard&&(g<30||b*100>g*53||r*100>g*123))continue;
                int light=yard?(g-127)/3+Math.Min(0,g-86):(g-144)/2+(r>g?22:0);
                buffer[i+2]=(byte)Math.Clamp(211+light,0,255);
                buffer[i+1]=(byte)Math.Clamp(231+light,0,255);
                buffer[i]=(byte)Math.Clamp(249+light*3/4,0,255);
            }
            result.WritePixels(rect,buffer,stride,0);
        }
        result.Freeze();
        return result;
    }
}
