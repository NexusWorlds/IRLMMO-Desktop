using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

record Levels(string WindowsMinimum, string WindowsRecommended, int? AndroidMinimum, int? AndroidRecommended, int? AndroidPublished);
record Snapshot(Release Release, Levels Levels, string Id);
record Proposal(Snapshot? Current, Snapshot Next);
static class Publishing
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static RSA OpenKey(string pem)
    {
        var key=RSA.Create();
        try
        {
            pem=pem.Trim();
            if(!pem.StartsWith("-----BEGIN PUBLIC KEY-----")||pem.Contains("PRIVATE KEY"))throw new InvalidDataException("Expected a trusted PUBLIC key.");
            key.ImportFromPem(pem);
            if(key.KeySize<2048)throw new InvalidDataException("Invalid verification key.");
            return key;
        }
        catch {key.Dispose();throw;}
    }
    static bool Digest(string s)=>s.Length==64 && s.All(char.IsAsciiHexDigitUpper);
    static Version Level(string s)
    {
        if(!Version.TryParse(s,out var v)||v.Build<0||v.Revision>=0||v.ToString()!=s)throw new InvalidDataException("Expected Windows major.minor.patch.");
        return v;
    }
    static int? Build(string input, int? existing)
    {
        if(input=="-")return existing;
        if(!int.TryParse(input,out var n)||n<=0||n.ToString()!=input)throw new InvalidDataException("Use a positive Android versionCode.");
        return n;
    }
    static (JsonObject Envelope,Release Data,Snapshot View) Read(string path, RSA key, bool active)
    {
        if(new FileInfo(path).Length is <1 or >16384)throw new InvalidDataException("Manifest size");
        var raw=File.ReadAllText(path);
        var doc=JsonNode.Parse(raw)!.AsObject();
        var payload=Convert.FromBase64String(doc["payload"]!.GetValue<string>());
        var sig=Convert.FromBase64String(doc["signature"]!.GetValue<string>());
        if(payload.Length>4096||!key.VerifyData(payload,sig,HashAlgorithmName.SHA256,RSASignaturePadding.Pss))
            throw new InvalidDataException("Signature does not match the trusted Windows public key.");
        var data=JsonSerializer.Deserialize<Release>(payload)!;
        if(data.Platform!="win-x64"||data.Channel!="stable"||data.Format!="windows-zip-v1"||
            !Digest(data.Sha256)||!Digest(data.TreeSha256)||data.Bytes is <1 or >1073741824 ||
            Level(data.Minimum)>Level(data.Version) ||
            data.Effects is {} fx && (!Digest(fx.Sha256)||fx.Bytes is <12 or >16777216))
            throw new InvalidDataException("Invalid Windows bundle metadata.");
        var levels=active ? doc["policy"]?.Deserialize<Levels>(Json) : null;
        levels??=new(data.Minimum,data.Version,null,null,null);
        return (doc,data,new Snapshot(data,levels,Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)))));
    }

    internal static Snapshot Inspect(string path,string keyPath,bool active=true)
    {
        using var key=OpenKey(File.ReadAllText(keyPath));
        return Read(path,key,active).View;
    }

    internal static Proposal Run(string[] args, Proposal? reviewed=null, string play="-")
    {
        string root=Path.GetFullPath(args[0]);
        string active=Path.Combine(root,"manifest.json");
        string? stage=args[1]=="-"?null:Path.GetFullPath(args[1]);
        bool dry=args[7]=="check";
        using var key=OpenKey(File.ReadAllText(args[2]));
        if(!dry)Directory.CreateDirectory(root);
        using var handle=dry?null:new FileStream(Path.Combine(root,"publish.lock"),FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        Snapshot? current=null;
        JsonObject? old=null;
        Release? prior=null;
        if(File.Exists(active))
        {
            (old,prior,current)=Read(active,key,true);
            Console.WriteLine($"Current Windows {prior.Version}   {old["policy"]?.ToJsonString()}");
        }

        if(stage==null && prior==null)throw new InvalidDataException("Publish a signed Windows build with -Source first.");
        var (doc,data,source)=Read(stage==null?active:Path.Combine(stage,"manifest.json"),key,stage==null);
        if(prior!=null && (Level(data.Version)<Level(prior.Version) ||
            (data.Version==prior.Version && data.Sha256!=prior.Sha256)))
            throw new InvalidDataException("Use a higher build number for a changed release.");
        var last=old?["policy"];
        var floor=Level(data.Minimum);
        var min=args[3]=="-" ? Level(last?["windowsMinimum"]?.GetValue<string>()??data.Minimum) : Level(args[3]);
        if(args[3]=="-" && min<floor)min=floor;
        var recommended=Level(args[4]!="-"?args[4]:stage!=null?data.Version:last?["windowsRecommended"]?.GetValue<string>()??data.Version);
        int? android=Build(args[5],last?["androidMinimum"]?.GetValue<int>());
        int? target=Build(args[6],last?["androidRecommended"]?.GetValue<int>());
        int? available=Build(play,last?["androidPublished"]?.GetValue<int>());
        if(available!=null && (android>available || target>available))
            throw new InvalidDataException("Android levels exceed the confirmed Google Play build.");
        if(min<floor || min>recommended || recommended>Level(data.Version) || android>target)
            throw new InvalidDataException($"Required order: signed floor {floor} <= minimum <= recommended <= {data.Version}. Also check Android levels.");
        var policy=new JsonObject{["windowsMinimum"]=min.ToString(),["windowsRecommended"]=recommended.ToString()};
        if(android!=null)policy["androidMinimum"]=android;
        if(target!=null)policy["androidRecommended"]=target;
        if(available!=null)policy["androidPublished"]=available;
        var proposal=new Proposal(current,source with {Levels=new(min.ToString(),recommended.ToString(),android,target,available)});
        if(reviewed!=null && proposal!=reviewed)
            throw new InvalidDataException("The release or current policy changed. Refresh and validate again.");
        Console.WriteLine($"Proposed Windows {data.Version}   {policy.ToJsonString()}");
        static void Verify(string path,string hash,long size)
        {
            using var stream=File.OpenRead(path);
            if(stream.Length!=size || Convert.ToHexString(SHA256.HashData(stream))!=hash)
                throw new InvalidDataException("Size or SHA-256 mismatch for "+Path.GetFileName(path));
        }
        void Stage(string relative,string hash,long size)
        {
            string file=Path.Combine(root,relative);
            if(File.Exists(file)){Verify(file,hash,size);return;}
            if(stage==null)throw new FileNotFoundException("Missing active file "+relative);
            var source=Path.Combine(stage,relative);
            if(dry){Verify(source,hash,size);return;}
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string part=file+"."+Guid.NewGuid().ToString("N")+".part";
            try
            {
                File.Copy(source,part);
                Verify(part,hash,size);
                File.Move(part,file);
            }
            finally {File.Delete(part);}
        }
        Stage("releases/"+data.Sha256+".zip",data.Sha256,data.Bytes);
        if(data.Effects is {} effect)Stage("packs/"+effect.Sha256+".irlpak",effect.Sha256,effect.Bytes);
        if(dry)return proposal;
        var envelope=new JsonObject{["payload"]=doc["payload"]!.DeepClone(),["signature"]=doc["signature"]!.DeepClone(),["policy"]=policy};
        if(prior?.Version==data.Version&&old?["content"] is {} content)envelope["content"]=content.DeepClone();
        if(JsonSerializer.SerializeToUtf8Bytes(envelope).Length>16384)throw new InvalidDataException("Release manifest too large.");
        string pending=active+"."+Guid.NewGuid().ToString("N")+".part";
        try
        {
            File.WriteAllText(pending,envelope.ToJsonString());
            if(old!=null)
            {
                var history=Directory.CreateDirectory(Path.Combine(root,"history"));
                File.Copy(active,Path.Combine(history.FullName,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff")+".json"));
            }
            File.Move(pending,active,true);
        }
        finally {File.Delete(pending);}
        return proposal;
    }
}

record Pack(string Sha256,long Bytes);
record Release(string Version,string Minimum,string Platform,string Channel,string Sha256,long Bytes,string Format,string TreeSha256,Pack? Effects);
