import com.nexusworlds.irlmmo.ActorPack;
import com.nexusworlds.irlmmo.EquipmentDyes;
import com.nexusworlds.irlmmo.VisualFx;
import java.nio.ByteBuffer;
import java.nio.file.Files;
import com.badlogic.gdx.files.FileHandle;
import com.badlogic.gdx.graphics.Texture;
import com.badlogic.gdx.graphics.Color;
import com.badlogic.gdx.graphics.g2d.TextureAtlas;
import com.badlogic.gdx.graphics.g2d.TextureAtlas.AtlasRegion;
import com.badlogic.gdx.graphics.g2d.TextureAtlas.TextureAtlasData;
import com.badlogic.gdx.utils.JsonReader;
import com.badlogic.gdx.utils.JsonValue;
import com.esotericsoftware.spine.*;
import com.esotericsoftware.spine.attachments.*;
import com.esotericsoftware.spine.utils.SkeletonClipping;
import javax.imageio.ImageIO;
import java.awt.image.BufferedImage;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.util.*;

/** Windows software presentation adapter for the same Spine 4.2.12 runtime used by Android.
 * AnimationState, Skeleton, atlas loading, attachment meshes, weights, IK and draw order
 * are owned by the unmodified Spine runtime. Only the platform pixel backend differs. */
public final class AvatarRenderer {
    static final short[] QUAD={0,1,2,2,3,0};
    static final class Pixels extends Texture {
        final int w,h;final int[] pixels;
        Pixels(BufferedImage image){super();w=image.getWidth();h=image.getHeight();pixels=image.getRGB(0,0,w,h,null,0,w);}
        @Override public int getWidth(){return w;} @Override public int getHeight(){return h;} @Override public void dispose(){}
    }
    static SkeletonData load(File atlasFile,File skeletonFile)throws IOException {
        return load(new FileHandle(atlasFile), new FileHandle(skeletonFile), null);
    }
    static FileHandle entry(ActorPack pack,String path) {
        return new FileHandle(path) {
            @Override public InputStream read() {
                try {return pack.open(path);}
                catch(IOException e){throw new UncheckedIOException(e);}
            }
        };
    }
    static SkeletonData load(FileHandle handle,FileHandle skeleton,ActorPack pack)throws IOException {
        var source=new TextureAtlasData(handle,handle.parent(),false);
        var atlas=new TextureAtlas();
        for(var page:source.getPages()){
            File f=new File(page.textureFile.path());
            BufferedImage image;
            String suffix=f.getName().toLowerCase(Locale.ROOT).endsWith(".webp")?".png":"";
            try(InputStream pageData=pack==null?new FileInputStream(f.getPath()+suffix):pack.open(page.textureFile.path()+suffix)) {
                image=ImageIO.read(pageData);
            }
            if(image==null)throw new IOException("Missing decoded atlas page: "+f.getName());
            page.texture=new Pixels(image);
        }
        for(var region:source.getRegions()){
            var ar=new AtlasRegion(region.page.texture,region.left,region.top,region.rotate?region.height:region.width,region.rotate?region.width:region.height);
            ar.index=region.index;ar.name=region.name;ar.offsetX=region.offsetX;ar.offsetY=region.offsetY;ar.originalHeight=region.originalHeight;ar.originalWidth=region.originalWidth;ar.rotate=region.rotate;ar.degrees=region.degrees;ar.names=region.names;ar.values=region.values;if(region.flip)ar.flip(false,true);atlas.getRegions().add(ar);
        }
        return new SkeletonJson(new AtlasAttachmentLoader(atlas)).readSkeletonData(skeleton);
    }
    static final Set<String> SKIN=Set.of("head","body","pelvis","arm_l","arm_r","leg_l","leg_r");
    static final String[] fields={"hairStyle","beardStyle","eyesStyle","browStyle","mouthStyle","eyewearStyle","topStyle","bottomStyle","glovesStyle","bootsStyle","helmetStyle","backStyle","gearRightStyle","gearLeftStyle"};
    static final String[] categories={"hair_short","beard","eyes","brow","mouth","eyewear","top","bottom","gloves","boots","helmet","back","gear_right","gear_left"};
    static final int[] limits={30,10,20,10,10,30,60,60,40,30,65,45,66,45};
    static final int[] defaults={0,-1,0,0,0,-1,0,0,0,0,-1,-1,-1,-1};
    static final Set<String> skinPalette=Set.of("#F4D3B5","#E9B58E","#D59468","#B97652","#91563D","#6D3F2E","#43281F");
    static final Set<String> hairPalette=Set.of("#221B18","#4A3023","#6A432A","#8B5A32","#B06A2B","#D0A45D","#D8D1C3","#8C8B8D","#7B2E2E","#35515C","#5A3F72","#3F5832");
    static Color tint(JsonValue a,String field,Set<String> palette,String fallback){String v=a.getString(field,fallback).trim().toUpperCase(Locale.ROOT);if(!v.startsWith("#"))v="#"+v;if(!palette.contains(v))v=fallback;return Color.valueOf(v.substring(1));}
    static void add(Skin skin,SkeletonData data,String name){Skin s=data.findSkin(name);if(s!=null)skin.addSkin(s);}
    static final class Actor {
        EquipmentDyes dyes;
        VisualFx.Rig fx;
        boolean firstFrame=true;
        final Skeleton skeleton;final AnimationState state;String appearance="",animation="";long last=System.nanoTime();
        Actor(SkeletonData data){skeleton=new Skeleton(data);var d=new AnimationStateData(data);d.setDefaultMix(.12f);state=new AnimationState(d);}
        long sample=-1;
        void configure(JsonValue a, String requested,String actionKey,boolean loop,float scale,float y){
            String next=a.toString();if(!next.equals(appearance)){
                var skin=new Skin("irlmmo-world-avatar");add(skin,skeleton.getData(),"skin/skin_1");int helmet=a.getInt("helmetStyle",-1);
                for(int i=0;i<fields.length;i++){int value=Math.max(defaults[i]<0||i==8||i==9?-1:0,Math.min(limits[i]-1,a.getInt(fields[i],defaults[i])));if(i>=5 && a.getInt(fields[i],-1)>=1000 && a.getInt(fields[i],-1)<2000)value=a.getInt(fields[i]);if(value<0)continue;String category=i==0&&helmet>=0?"hair_hat":categories[i];add(skin,skeleton.getData(),category+"/"+category+"_f_"+(value+1));}
                skeleton.setSkin(skin);skeleton.setSlotsToSetupPose();var skinTint=tint(a,"skinColor",skinPalette,"#E9B58E");var hair=tint(a,"hairColor",hairPalette,"#4A3023");var beard=tint(a,"beardColor",hairPalette,"#4A3023");var brow=tint(a,"browColor",hairPalette,"#4A3023");
                for(Slot slot:skeleton.getSlots()){String name=slot.getData().getName().toLowerCase(Locale.ROOT);Color c=SKIN.contains(name)?skinTint:name.equals("beard")?beard:name.equals("brow")?brow:name.startsWith("hair")||name.equals("helmet_hair")?hair:null;if(c!=null)slot.getColor().set(c.r,c.g,c.b,slot.getColor().a);}
                dyes=EquipmentDyes.bind(skeleton,a);
                fx=VisualFx.Rig.bind(skeleton,a);
                appearance=next;
            }
            skeleton.setScale(scale,scale);skeleton.setY(y);
            String identity=requested+"|"+actionKey;
            if(!identity.equals(animation)){
                String safe=skeleton.getData().findAnimation(requested)!=null?requested:"Idle";
                state.setAnimation(0,safe,loop);
                if(!loop&&!safe.equals("Die"))state.addAnimation(0,"Idle",true,0f);
                animation=identity;
                if(!actionKey.isEmpty())last=System.nanoTime();
            }
            // Start at the authored pose, independent of how long it took to decode the skin.
            long now=System.nanoTime();
            float elapsed=firstFrame?0f:Math.min(.5f,(now-last)/1e9f);
            firstFrame=false;
            if(sample>=0){elapsed=0;state.getCurrent(0).setTrackTime(sample*.001f);}
            last=now;state.update(elapsed);state.apply(skeleton);if(fx!=null)fx.animation(state);skeleton.update(elapsed);skeleton.updateWorldTransform(Skeleton.Physics.update);
            if(dyes!=null)dyes.apply(sample>=0?sample:now/1000000L);
        }
    }
    static int[] render(Skeleton skeleton,int w,int h,float bx,float by,float bw,float bh,boolean facing){
        return render(skeleton,w,h,bx,by,bw,bh,facing,null,-1);
    }
    static int[] render(Skeleton skeleton,int w,int h,float bx,float by,float bw,float bh,boolean facing,VisualFx.Rig fx,long sample){
        int[] dst=new int[w*h];float fit=Math.min(w/bw,h/bh),offsetX=w*.5f-fit*(bx+bw*.5f),offsetY=h*.5f+fit*(by+bh*.5f);var clip=new SkeletonClipping();
        VisualFx.Ink ink=fx==null?null:(x,y,u,v,width,color)->{
            float ax=offsetX+fit*x, ex=offsetX+fit*u;
            segment(dst,w,h,facing?w-ax:ax,offsetY-fit*y,facing?w-ex:ex,offsetY-fit*v,width*fit,color);
        };
        long tick=sample>=0?sample:System.nanoTime()/1000000L;
        if(fx!=null)fx.draw(ink,tick,true);
        for(Slot slot:skeleton.getDrawOrder()){
            if(!slot.getBone().isActive()){clip.clipEnd(slot);continue;}var a=slot.getAttachment();if(a==null){clip.clipEnd(slot);continue;}
            float[] xy,uv;short[] triangles;Pixels texture;Color c;
            if(a instanceof RegionAttachment r){if(r.getSequence()!=null)r.getSequence().apply(slot,r);xy=new float[8];r.computeWorldVertices(slot,xy,0,2);uv=r.getUVs();triangles=QUAD;texture=(Pixels)r.getRegion().getTexture();c=r.getColor();}
            else if(a instanceof MeshAttachment m){if(m.getSequence()!=null)m.getSequence().apply(slot,m);xy=new float[m.getWorldVerticesLength()];m.computeWorldVertices(slot,0,xy.length,xy,0,2);uv=m.getUVs();triangles=m.getTriangles();texture=(Pixels)m.getRegion().getTexture();c=m.getColor();}
            else if(a instanceof ClippingAttachment ca){clip.clipStart(slot,ca);continue;}else{clip.clipEnd(slot);continue;}
            if(clip.isClipping()){clip.clipTrianglesUnpacked(xy,0,triangles,triangles.length,uv);xy=clip.getClippedVertices().toArray();uv=clip.getClippedUvs().toArray();triangles=clip.getClippedTriangles().toArray();}
            for(int i=0;i<xy.length;i+=2){xy[i]=offsetX+fit*xy[i];if(facing)xy[i]=w-xy[i];xy[i+1]=offsetY-fit*xy[i+1];}
            Color sc=slot.getColor(),sk=skeleton.getColor();float r=c.r*sc.r*sk.r,g=c.g*sc.g*sk.g,b=c.b*sc.b*sk.b,alpha=c.a*sc.a*sk.a;
            for(int i=0;i+2<triangles.length;i+=3)triangle(dst,w,h,xy,uv,triangles[i]*2,triangles[i+1]*2,triangles[i+2]*2,texture,r,g,b,alpha,slot.getData().getBlendMode());
            clip.clipEnd(slot);
        }clip.clipEnd();
        if(fx!=null)fx.draw(ink,tick,false);
        return dst;
    }
    // Antialiased round caps in the same fitted coordinate system used by Spine.
    static void segment(int[] dst,int w,int h,float x,float y,float u,float v,float width,int color){
        if((color>>>24)==0)return;
        float r=width*.5f+.5f,dx=u-x,dy=v-y,len=dx*dx+dy*dy;
        int left=Math.max(0,(int)(Math.min(x,u)-r)),right=Math.min(w-1,(int)(Math.max(x,u)+r));
        int top=Math.max(0,(int)(Math.min(y,v)-r)),bottom=Math.min(h-1,(int)(Math.max(y,v)+r));
        for(int j=top;j<=bottom;j++)for(int i=left;i<=right;i++){
            float a=i+.5f-x,b=j+.5f-y,t=len>0?Math.max(0,Math.min(1,(a*dx+b*dy)/len)):0;
            a-=t*dx;b-=t*dy;
            float coverage=Math.min(1,r-(float)Math.sqrt(a*a+b*b));
            if(coverage<=0)continue;
            int k=j*w+i,d=dst[k],alpha=Math.round((color>>>24)*coverage);
            int back=((d>>>24)*(255-alpha)+127)/255,total=alpha+back;
            if(alpha==0)continue;
            int pixel=total<<24;
            for(int shift=0;shift<=16;shift+=8)
                pixel|=((((color>>>shift)&255)*alpha+((d>>>shift)&255)*back)/total)<<shift;
            dst[k]=pixel;
        }
    }
    static int clamp(int x,int max){return Math.min(max,Math.max(0,x));}
    static void triangle(int[] out,int w,int h,float[] p,float[] uv,int a,int b,int c,Pixels tex,float tr,float tg,float tb,float ta,BlendMode blend){
        float ax=p[a],ay=p[a+1],bx=p[b],by=p[b+1],cx=p[c],cy=p[c+1];float det=(by-cy)*(ax-cx)+(cx-bx)*(ay-cy);if(Math.abs(det)<.00001f)return;
        int minx=clamp((int)Math.floor(Math.min(ax,Math.min(bx,cx))),w-1),maxx=clamp((int)Math.ceil(Math.max(ax,Math.max(bx,cx))),w-1),miny=clamp((int)Math.floor(Math.min(ay,Math.min(by,cy))),h-1),maxy=clamp((int)Math.ceil(Math.max(ay,Math.max(by,cy))),h-1);
        for(int y=miny;y<=maxy;y++)for(int x=minx;x<=maxx;x++){
            float px=x+.5f,py=y+.5f;float u=((by-cy)*(px-cx)+(cx-bx)*(py-cy))/det,v=((cy-ay)*(px-cx)+(ax-cx)*(py-cy))/det,z=1-u-v;if(u<0||v<0||z<0)continue;
            float tx=(u*uv[a]+v*uv[b]+z*uv[c])*tex.w-.5f,ty=(u*uv[a+1]+v*uv[b+1]+z*uv[c+1])*tex.h-.5f;int ix=(int)Math.floor(tx),iy=(int)Math.floor(ty);float fx=tx-ix,fy=ty-iy;int p00=tex.pixels[clamp(iy,tex.h-1)*tex.w+clamp(ix,tex.w-1)],p10=tex.pixels[clamp(iy,tex.h-1)*tex.w+clamp(ix+1,tex.w-1)],p01=tex.pixels[clamp(iy+1,tex.h-1)*tex.w+clamp(ix,tex.w-1)],p11=tex.pixels[clamp(iy+1,tex.h-1)*tex.w+clamp(ix+1,tex.w-1)];
            float a0=channel(p00,p10,p01,p11,24,fx,fy)/255f*ta;if(a0<=0)continue;float rr=channel(p00,p10,p01,p11,16,fx,fy)*tr,gg=channel(p00,p10,p01,p11,8,fx,fy)*tg,bb=channel(p00,p10,p01,p11,0,fx,fy)*tb;
            int k=y*w+x,d=out[k];float da=(d>>>24)/255f,oa=a0+da*(1-a0);float dr=(d>>>16)&255,dg=(d>>>8)&255,db=d&255;
            if(blend==BlendMode.additive){rr=Math.min(255,rr*a0+dr*da);gg=Math.min(255,gg*a0+dg*da);bb=Math.min(255,bb*a0+db*da);oa=Math.min(1,a0+da);}else{rr=(rr*a0+dr*da*(1-a0))/oa;gg=(gg*a0+dg*da*(1-a0))/oa;bb=(bb*a0+db*da*(1-a0))/oa;}
            out[k]=(Math.round(oa*255)<<24)|(clamp(Math.round(rr),255)<<16)|(clamp(Math.round(gg),255)<<8)|clamp(Math.round(bb),255);
        }
    }
    static float channel(int a,int b,int c,int d,int shift,float x,float y){return (((a>>>shift)&255)*(1-x)+((b>>>shift)&255)*x)*(1-y)+(((c>>>shift)&255)*(1-x)+((d>>>shift)&255)*x)*y;}
    public static void main(String[] args)throws Exception{
        ImageIO.setUseCache(false);
        var path=new File(args[0]).toPath();
        if(Files.size(path)>33554432L)throw new IOException("Avatar pack too large");
        var pack=new ActorPack(ByteBuffer.wrap(Files.readAllBytes(path)),args[1],53);
        String base="avatar/layerlab/fantasy_character";
        var data=load(entry(pack,base+".atlas"),entry(pack,base+".json"),pack);
        var actors=new LinkedHashMap<String,Actor>(16,.75f,true);var reader=new BufferedReader(new InputStreamReader(System.in,StandardCharsets.UTF_8));var writer=new DataOutputStream(new BufferedOutputStream(System.out));var parser=new JsonReader();
        for(String line;(line=reader.readLine())!=null;){try{var req=parser.parse(line);int w=req.getInt("w",160),h=req.getInt("h",144);if(w<1||h<1||w>512||h>512)throw new IllegalArgumentException("Frame dimensions");String key=req.getString("key");var actor=actors.computeIfAbsent(key,k->new Actor(data));while(actors.size()>96)actors.remove(actors.keySet().iterator().next());JsonValue appearance=req.get("appearance");if(appearance==null)appearance=new JsonValue(JsonValue.ValueType.object);actor.sample=req.getLong("sample",-1);actor.configure(appearance,req.getString("animation","Idle"),req.getString("actionKey",""),req.getBoolean("loop",true),req.getFloat("scale",.385f),req.getFloat("y",15f));if(actor.fx!=null)actor.fx.budget(req.getInt("budget",18));int[] image=render(actor.skeleton,w,h,req.getFloat("bx",-150),req.getFloat("by",-25),req.getFloat("bw",300),req.getFloat("bh",270),req.getBoolean("facing",false),actor.fx,actor.sample);writer.writeInt(w*h*4);byte[] bytes=new byte[w*h*4];int b=0;for(int pixel:image){bytes[b++]=(byte)pixel;bytes[b++]=(byte)(pixel>>>8);bytes[b++]=(byte)(pixel>>>16);bytes[b++]=(byte)(pixel>>>24);}writer.write(bytes);if(req.getBoolean("guides",false))for(int i=0;i<4;i++)writer.writeFloat(actor.fx==null?0:actor.fx.anchor[i]);writer.flush();}catch(Throwable ex){System.err.println("Avatar render: "+ex);writer.writeInt(0);writer.flush();}}
    }
}
