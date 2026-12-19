import com.android.aapt.Resources;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.HexFormat;
import java.util.zip.ZipFile;

// Inspect actual Android release outputs without extracting media or signing material.
class BundleInventory {
    public static void main(String[] args) throws Exception {
        var sha = MessageDigest.getInstance("SHA-256");
        var buffer = new byte[65536];
        try (var out = new PrintWriter(args[0], StandardCharsets.UTF_8)) {
            out.println("bundle\tversionCode\tversionName\tentry\tbytes\tcompressedBytes\tsha256");
            for (int i = 1; i < args.length; i++) {
                try (var zip = new ZipFile(args[i])) {
                    var xml = zip.getEntry("base/manifest/AndroidManifest.xml");
                    String code = "", name = "";
                    try (var input = zip.getInputStream(xml)) {
                        for (var attr : Resources.XmlNode.parseFrom(input).getElement().getAttributeList()) {
                            if (attr.getName().equals("versionCode"))
                                code = Integer.toString(attr.getCompiledItem().getPrim().getIntDecimalValue());
                            if (attr.getName().equals("versionName")) {
                                name = attr.getValue();
                                if (name.isEmpty()) name = attr.getCompiledItem().getStr().getValue();
                            }
                        }
                    }
                    System.out.println(args[i] + "  " + name + " (" + code + ")");
                    for (var entries = zip.entries(); entries.hasMoreElements();) {
                        var entry = entries.nextElement();
                        var path = entry.getName();
                        if (entry.isDirectory() || !path.matches("base/(assets|res)/.*")) continue;
                        if (path.matches(".*[\\t\\r\\n].*")) throw new IOException("Unexpected bundle name");
                        try (var in = zip.getInputStream(entry)) {
                            int n;
                            while ((n = in.read(buffer)) != -1) sha.update(buffer, 0, n);
                        }
                        out.printf("%s\t%s\t%s\t%s\t%d\t%d\t%s%n", args[i], code, name, path,
                            entry.getSize(), entry.getCompressedSize(), HexFormat.of().formatHex(sha.digest()));
                    }
                }
            }
            if (out.checkError()) throw new IOException("Cannot write bundle inventory");
        }
    }
}
