import java.awt.*;
import java.awt.geom.*;
import java.awt.image.BufferedImage;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.MessageDigest;
import java.util.Arrays;
import javax.imageio.ImageIO;
import com.google.webp.libwebp;

// Original diagnostic sprites. The only input from the game is a list of
// logical IDs and grid sizes, never decoded or copied third-party artwork.
public class AuroraPilot {
    static final Color ice=new Color(55,243,255), rose=new Color(255,84,206), pearl=new Color(230,255,255);
    static final double TAU=Math.PI*2;
    static void path(Graphics2D g, Shape s, Color c, float weight) {
        for(int i=2;i>=0;i--){
            g.setStroke(new BasicStroke(weight+i*3,BasicStroke.CAP_ROUND,BasicStroke.JOIN_ROUND));
            g.setColor(i==0?c:new Color(c.getRed(),c.getGreen(),c.getBlue(),i==1?58:24));
            g.draw(s);
        }
    }
    static void sparkle(Graphics2D g,double x,double y,double r,Color c) {
        var s=new Path2D.Double();
        s.moveTo(x,y-r*1.45);s.lineTo(x+r*.24,y-r*.25);s.lineTo(x+r,y);
        s.lineTo(x+r*.24,y+r*.25);s.lineTo(x,y+1.45*r);s.lineTo(x-r*.24,y+r*.25);
        s.lineTo(x-r,y);s.lineTo(x-r*.24,y-r*.25);s.closePath();
        g.setColor(c);g.fill(s);
    }
    static void frame(Graphics2D g,String id,int index,double t) {
        g.setRenderingHint(RenderingHints.KEY_ANTIALIASING,RenderingHints.VALUE_ANTIALIAS_ON);
        boolean shield=id.equals("SHIELD")||id.equals("BARRIER");
        boolean healing=id.startsWith("HEAL");
        boolean hit=id.startsWith("IMPACT")||id.contains("NOVA");
        boolean shot=id.equals("ARROW")||id.equals("BOLT");
        double phase=t*TAU, pulse=Math.sin(t*Math.PI);
        Color a=healing||index%3!=0?ice:rose, b=a==ice?rose:ice;
        g.translate(96,shield?132:96);
        if(shield)g.scale(.42,.42);
        if(!shield)g.setComposite(AlphaComposite.getInstance(AlphaComposite.SRC_OVER,(float)Math.min(1,pulse*2.7)));
        if(shot) {
            for(int j=-1;j<=1;j++)
                path(g,new QuadCurve2D.Double(-75,18*j, -15,Math.sin(phase)*9, 42,0),j==0?ice:rose,2);
            path(g,new Line2D.Double(34,-14,57,0),pearl,3);path(g,new Line2D.Double(34,14,57,0),pearl,3);
            sparkle(g,41,0,13,pearl);
        } else if(id.startsWith("SLASH")){
            g.rotate(.9+index*.9);
            for(int j=0;j<3;j++){
                double r=58+8*j;
                path(g,new Arc2D.Double(-r,-r,r*2,r*2,180*t-105+j*12,55+pulse*105,Arc2D.OPEN),j==0?rose:j==1?pearl:ice,3);
            }
        } else {
            double r=hit?20+60*t:52+10*Math.sin(phase+index);
            if(shield)r=64+3*Math.sin(phase);
            for(int j=0;j<3;j++){
                double theta=j*120+360*t+index*17;
                path(g,new Arc2D.Double(-r,-r,r*2,r*2,theta,98,Arc2D.OPEN),a,3);
                path(g,new Arc2D.Double(-r+9,-r+9,2*r-18,2*r-18,-theta,69,Arc2D.OPEN),b,2);
                double z=theta*Math.PI/180;
                sparkle(g,r*Math.cos(z),-r*Math.sin(z),7,pearl);
            }
            if(healing){
                path(g,new Line2D.Double(-16,0,16,0),pearl,6);
                path(g,new Line2D.Double(0,-16,0,16),pearl,6);
            } else if(shield) {
                var crest=new Polygon(new int[]{0,29,22,0,-22,-29},new int[]{-30,-20,15,36,15,-20},6);
                path(g,crest,pearl,4);
            } else {
                sparkle(g,0,0,10+17*pulse,pearl);
            }
        }
        for(int i=0;i<10;i++){
            double u=(t+i*.618)%1,z=TAU*(i*.37+t*.18)+index;
            double r=hit?24+60*u:40+35*u;
            double x=Math.cos(z)*r,y=healing?74-148*u:Math.sin(z)*r;
            sparkle(g,x,y,1+4*Math.sin(Math.PI*u),i%2==0?a:b);
        }
        g.dispose();
    }
    public static void main(String[] args) throws Exception {
        System.load(args[0]);
        var rows=Files.readAllLines(Path.of(args[1]));
        if(rows.size()!=34)throw new IOException("Unexpected catalogue");
        var preview=new BufferedImage(6*192,6*192,BufferedImage.TYPE_INT_RGB);
        var sheet=preview.createGraphics();
        sheet.setColor(new Color(16,22,42));sheet.fillRect(0,0,1152,1152);
        int index=0,frames=0;
        try(var out=new DataOutputStream(new BufferedOutputStream(Files.newOutputStream(Path.of(args[2]))))){
            out.writeBytes("IRLP");out.writeInt(1);out.writeInt(rows.size());
            for(String row:rows){
                String[] v=row.split("\\t");
                String id=v[0], file=v[1];
                int w=Integer.parseInt(v[2]),h=Integer.parseInt(v[3]),count=Integer.parseInt(v[4]),cols=Integer.parseInt(v[5]);
                int width=cols*w,height=(count+cols-1)/cols*h;
                var img=new BufferedImage(width,height,BufferedImage.TYPE_INT_ARGB);
                var g=img.createGraphics();
                for(int i=0;i<count;i++){
                    int x=i%cols*w,y=i/cols*h;
                    frame((Graphics2D)g.create(x,y,w,h),id,index,(i+.5)/count);
                    if(i==count/2)sheet.drawImage(img.getSubimage(x,y,w,h),index%6*192,index/6*192,192,192,null);
                }
                g.dispose();
                byte[] rgba=new byte[width*height*4];
                int k=0;
                for(int argb:img.getRGB(0,0,width,height,null,0,width)){
                    rgba[k++]=(byte)(argb>>16);rgba[k++]=(byte)(argb>>8);
                    rgba[k++]=(byte)argb;rgba[k++]=(byte)(argb>>>24);
                }
                var data=libwebp.WebPEncodeLosslessRGBA(rgba,width,height,4*width);
                int[] x={0},y={0};
                if(libwebp.WebPGetInfo(data,data.length,x,y)!=1||x[0]!=width||y[0]!=height)throw new IOException(id);
                out.write(MessageDigest.getInstance("SHA-256").digest(file.getBytes(StandardCharsets.UTF_8)));
                out.writeInt(data.length-12);out.write(data,12,data.length-12);
                frames+=count;index++;
            }
        }
        sheet.dispose();
        ImageIO.write(preview,"PNG",new File(args[3]));
        System.out.println("Aurora test pack: "+index+" sheets, "+frames+" frames.");
    }
}
