import java.io.*;
import java.nio.file.*;
import java.util.*;
import java.util.zip.DeflaterOutputStream;

// Keep the Play build's filtered non-UI data byte for byte. Never repack authoring JSON.
class UpdateLayouts {
    public static void main(String[] args) throws IOException {
        Path ui=Path.of(args[1]);
        var files=new HashSet<String>();
        try(var items=Files.list(ui)) {
            items.map(f->f.getFileName().toString()).filter(n->n.endsWith(".json")).forEach(files::add);
        }
        try(var input=new DataInputStream(Files.newInputStream(Path.of(args[0])));
            var output=new DataOutputStream(new BufferedOutputStream(Files.newOutputStream(Path.of(args[2]))))) {
            if(!input.readUTF().equals("IRDOC1"))throw new IOException("Unsupported Play documents");
            output.writeUTF("IRDOC1");
            int count=input.readInt();
            output.writeInt(count);
            for(int i=0;i<count;i++) {
                String key=input.readUTF();
                int length=input.readInt(), size=input.readInt();
                byte[] data=input.readNBytes(size);
                if(data.length!=size)throw new EOFException();
                if(key.startsWith("ui/")) {
                    String name=key.substring(3);
                    if(!files.remove(name))throw new IOException("Missing Android layout "+key);
                    byte[] json=Files.readAllBytes(ui.resolve(name));
                    if(json.length<1||json.length>8388608)throw new IOException(key);
                    var compressed=new ByteArrayOutputStream();
                    try(var z=new DeflaterOutputStream(compressed)){z.write(json);}
                    data=compressed.toByteArray();
                    length=json.length;
                }
                output.writeUTF(key);
                output.writeInt(length);
                output.writeInt(data.length);
                output.write(data);
            }
            if(input.read()!=-1||!files.isEmpty())throw new IOException("Document set changed. Prepare a new Play build.");
        }
    }
}