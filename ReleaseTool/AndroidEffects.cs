using System.Security.Cryptography;
using System.Text.Json;

internal static class AndroidEffects
{
    internal static void Stage(string code,string publicFile,string privateFile,string output,string source)
    {
        if (!int.TryParse(code,out var build) || build < 1 || build.ToString()!=code)
            throw new InvalidDataException("Expected an Android versionCode.");
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Use a fresh staging folder.");
        using var pin = RSA.Create();
        string pem = File.ReadAllText(publicFile).Trim();
        if (!pem.StartsWith("-----BEGIN PUBLIC KEY-----") || pem.Contains("PRIVATE KEY"))
            throw new InvalidDataException("Use the public key supplied to the Android build.");
        pin.ImportFromPem(pem);
        using var signer = RSA.Create();
        signer.ImportFromPem(privateFile=="-" ? Console.In.ReadToEnd() : File.ReadAllText(privateFile));
        if (pin.KeySize<2048 || !pin.ExportSubjectPublicKeyInfo().SequenceEqual(signer.ExportSubjectPublicKeyInfo()))
            throw new InvalidDataException("Content signing key mismatch.");

        byte[]? data=null;
        if (source!="bundled")
        {
            using var stream = File.OpenRead(source);
            if (stream.Length is < 12 or > 16777216) throw new InvalidDataException("Unexpected pack length.");
            data=new byte[(int)stream.Length];
            stream.ReadExactly(data);
            if (!data.AsSpan(0,12).SequenceEqual(new byte[]{73,82,76,80,0,0,0,1,0,0,0,34}))
                throw new InvalidDataException("Expected an IRLP v1 combat pack.");
        }
        var effects = data==null ? null : new { sha256=Convert.ToHexString(SHA256.HashData(data)), bytes=data.Length };
        var payload=JsonSerializer.SerializeToUtf8Bytes(new { format="irlmmo-android-effects-v1", build, effects });
        var signature=signer.SignData(payload,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        if (!pin.VerifyData(payload,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))
            throw new CryptographicException();
        Directory.CreateDirectory(output);
        if (effects!=null)
        {
            string dir=Directory.CreateDirectory(Path.Combine(output,"packs")).FullName;
            File.WriteAllBytes(Path.Combine(dir,effects.sha256+".irlpak"),data!);
        }
        File.WriteAllBytes(Path.Combine(output,"android.json"),JsonSerializer.SerializeToUtf8Bytes(new {payload,signature}));
        Console.WriteLine($"Staged Android {build}, effects {effects?.sha256 ?? "bundled"}. No files published.");
    }
}
