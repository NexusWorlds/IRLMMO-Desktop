import com.badlogic.gdx.files.FileHandle;
import com.badlogic.gdx.utils.JsonReader;
import com.badlogic.gdx.utils.JsonValue;
import com.esotericsoftware.spine.*;
import javax.imageio.ImageIO;
import java.awt.image.BufferedImage;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;
import java.util.Locale;

/** Produces cached map and gallery animation frames from the original Android Spine rigs.
 * The authoritative asset catalogue and atlas are not changed. A separate
 * sidecar describes the generated frames for the native desktop renderer. */
public final class CreatureFrameBaker {
    static final int SIZE=128, FPS=24, COLUMNS=8;
    static File below(File root,String path)throws IOException {
        File file=new File(root,path).getCanonicalFile();
        if(!file.toPath().startsWith(root.getCanonicalFile().toPath()))
            throw new IOException("Creature asset outside imported content");
        return file;
    }
    static String clip(File dir, String name, SkeletonData data, JsonValue animationDef,
                       JsonValue bounds, float scale)throws IOException {
        String requested=animationDef.getString("name","Idle");
        Animation animation=data.findAnimation(requested);
        if(animation==null)animation=data.findAnimation("Idle");
        if(animation==null)throw new IOException("Missing creature animation "+requested);
        boolean loop=animationDef.getBoolean("loop",true);
        float duration=Math.max(1f/FPS,animation.getDuration());
        int count=Math.max(1,Math.min(240,(int)Math.ceil(duration*FPS)));
        int columns=Math.min(COLUMNS,count),rows=(count+columns-1)/columns;
        BufferedImage sheet=new BufferedImage(columns*SIZE,rows*SIZE,BufferedImage.TYPE_INT_ARGB);
        Skeleton skeleton=new Skeleton(data);
        if(data.getDefaultSkin()!=null)skeleton.setSkin(data.getDefaultSkin());
        skeleton.setSlotsToSetupPose();
        skeleton.setScale(scale,scale);
        AnimationState state=new AnimationState(new AnimationStateData(data));
        state.setAnimation(0,animation,loop);
        boolean visible=false;
        for(int i=0;i<count;i++){
            float step=i==0?0:duration/count;
            state.update(step);state.apply(skeleton);
            skeleton.update(step);skeleton.updateWorldTransform(Skeleton.Physics.update);
            int[] frame=AvatarRenderer.render(skeleton,SIZE,SIZE,bounds.getFloat("x"),bounds.getFloat("y"),bounds.getFloat("width"),bounds.getFloat("height"),false);
            for(int pixel:frame)if((pixel>>>24)>16){visible=true;break;}
            sheet.setRGB((i%columns)*SIZE,(i/columns)*SIZE,SIZE,SIZE,frame,0,SIZE);
        }
        if(!visible)throw new IOException("Empty Spine animation "+dir.getName()+"/"+name);
        if(!ImageIO.write(sheet,"png",new File(dir,name+".png")))throw new IOException("Unable to encode creature frames");
        return String.format(Locale.ROOT,"\"%s\":{\"asset\":\"%s.png\",\"frameWidth\":%d,\"frameHeight\":%d,\"columns\":%d,\"frameCount\":%d,\"durationMs\":%d}",name,name,SIZE,SIZE,columns,count,Math.round(duration*1000));
    }
    public static void main(String[] args)throws Exception {
        File content=new File(args[0]).getCanonicalFile();
        File output=below(content,"creature-spine-frames");
        Files.createDirectories(output.toPath());
        JsonValue catalog=new JsonReader().parse(new FileHandle(below(content,"creatures/creature_visual_catalog.json")));
        StringBuilder index=new StringBuilder("{\"entries\":[");
        int entries=0;
        for(JsonValue definition:catalog.get("entries")){
            if(!definition.getString("renderer","").equals("spine"))continue;
            String key=definition.getString("visualAssetKey");
            if(!key.matches("[a-zA-Z0-9_.-]+")||key.equals(".")||key.equals(".."))throw new IOException("Invalid creature key");
            File assetRoot=below(content,definition.getString("assetRoot"));
            JsonValue spine=definition.get("spine");
            SkeletonData data=AvatarRenderer.load(below(assetRoot,spine.getString("atlas")),below(assetRoot,spine.getString("skeleton")));
            File dir=below(output,key);
            Files.createDirectories(dir.toPath());
            if(entries++>0)index.append(',');
            index.append("{\"visualAssetKey\":\"").append(key).append("\",\"assetRoot\":\"creature-spine-frames/").append(key).append("\",\"animations\":{");
            JsonValue anims=definition.get("animations");
            boolean first=true;
            for(String name:new String[]{"idle","walk","attack","emote"}){
                JsonValue anim=anims.get(name);
                if(anim==null)continue;
                if(!first)index.append(',');
                first=false;
                index.append(clip(dir,name,data,anim,spine.get("bounds"),definition.getFloat("mapScale",1)));
            }
            index.append("}}");
            System.out.println("Generated original Spine map frames: "+key);
        }
        index.append("]}");
        Files.writeString(new File(output,"index.json").toPath(),index.toString(),StandardCharsets.UTF_8);
        System.out.println("Generated "+entries+" Spine creature visuals.");
    }
}