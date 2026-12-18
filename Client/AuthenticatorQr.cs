using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace IRLMMO.Desktop;

// Version 14, byte mode, medium correction. Keep provisioning data inside this process.
// Larger payloads use the same manual setup fallback as AccountSecurityActivity.
internal static class AuthenticatorQr
{
    const int Side=73,Parity=24;
    static int Product(int a,int b){
        int value=0;
        for(;b>0;b>>=1){if((b&1)!=0)value^=a;a=(a<<1)^((a&128)==0?0:0x11d);}
        return value;
    }
    static List<int> Encode(byte[] bytes){
        var bits=new List<int>();
        void Add(int value,int length){for(int i=length-1;i>=0;i--)bits.Add((value>>i)&1);}
        Add(4,4);Add(bytes.Length,16);
        foreach(var b in bytes)Add(b,8);
        Add(0,4);
        var words=new List<int>();
        for(int i=0;i<bits.Count;i+=8){
            int value=0;for(int j=0;j<8;j++)value=value*2+bits[i+j];words.Add(value);
        }
        for(int i=0;words.Count<365;i++)words.Add(i%2==0?236:17);
        var generator=new int[Parity+1];generator[0]=1;
        int root=1;
        for(int i=0;i<Parity;i++){
            for(int j=i+1;j>0;j--)generator[j]^=Product(generator[j-1],root);
            root=Product(root,2);
        }
        var blocks=new List<int[]>();int pos=0;
        for(int index=0;index<9;index++){
            int length=index<4?40:41;
            var block=new int[length+Parity];words.CopyTo(pos,block,0,length);
            for(int i=0;i<length;i++){
                int factor=block[i];
                for(int j=0;j<=Parity;j++)block[i+j]^=Product(generator[j],factor);
            }
            words.CopyTo(pos,block,0,length);pos+=length;blocks.Add(block);
        }
        bits.Clear();
        for(int i=0;i<41;i++)foreach(var block in blocks)if(i<block.Length-Parity)Add(block[i],8);
        for(int i=Parity;i>0;i--)foreach(var block in blocks)Add(block[^i],8);
        return bits;
    }
    internal static bool Valid(string uri)=>uri.StartsWith("otpauth://totp/",StringComparison.OrdinalIgnoreCase)&&
        Uri.TryCreate(uri,UriKind.Absolute,out var parsed)&&parsed.Host=="totp"&&parsed.Query.Contains("secret=",StringComparison.OrdinalIgnoreCase);
    internal static BitmapSource? Image(string uri){
        if(!Valid(uri)||!uri.All(char.IsAscii)||uri.Length>362)return null;
        var bits=Encode(Encoding.ASCII.GetBytes(uri));
        bool?[,] grid=new bool?[Side,Side];
        void Square(int x,int y,bool finder){
            int radius=finder?4:2;
            for(int a=-radius;a<=radius;a++)for(int b=-radius;b<=radius;b++){
                if(x+a<0||y+b<0||x+a>=Side||y+b>=Side)continue;
                int r=Math.Max(Math.Abs(a),Math.Abs(b));
                grid[x+a,y+b]=finder?r!=2&&r!=4:r!=1;
            }
        }
        Square(3,3,true);Square(Side-4,3,true);Square(3,Side-4,true);
        int[] centers=[6,26,46,66];
        foreach(int x in centers)foreach(int y in centers)if(grid[x,y]==null)Square(x,y,false);
        for(int i=8;i<Side-8;i++){grid[i,6]??=i%2==0;grid[6,i]??=i%2==0;}
        int rem=14;
        for(int i=0;i<12;i++)rem=(rem<<1)^((rem>>11)*0x1f25);
        int version=14<<12|rem;
        for(int i=0;i<18;i++)grid[Side-11+i%3,i/3]=grid[i/3,Side-11+i%3]=((version>>i)&1)!=0;
        // Format bits for M with mask 0.
        for(int i=0;i<15;i++){
            bool dark=((0x5412>>i)&1)!=0;
            grid[8,i<6?i:i<8?i+1:Side-15+i]=dark;
            grid[i<8?Side-1-i:i==8?7:14-i,8]=dark;
        }
        grid[8,Side-8]=true;
        int cursor=0;bool up=true;
        for(int right=Side-1;right>0;right-=2){
            if(right==6)right--;
            for(int row=0;row<Side;row++)for(int x=right;x>=right-1;x--){
                int y=up?Side-1-row:row;
                if(grid[x,y]!=null)continue;
                grid[x,y]=(cursor<bits.Count&&bits[cursor]==1)^((x+y)%2==0);cursor++;
            }
            up=!up;
        }
        const int size=248,scale=3,pad=(size-scale*Side)/2;
        var pixels=Enumerable.Repeat((byte)255,size*size).ToArray();
        for(int y=0;y<Side*scale;y++)for(int x=0;x<Side*scale;x++)
            if(grid[x/scale,y/scale]==true)pixels[(pad+y)*size+pad+x]=0;
        var image=BitmapSource.Create(size,size,96,96,PixelFormats.Gray8,null,pixels,size);
        image.Freeze();return image;
    }
}
