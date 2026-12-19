using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace ReleaseManager;

internal static class DeliveryCheck
{
    internal static readonly Uri Local=new("http://127.0.0.1:5080");
    internal static readonly Uri Public=new("https://irlmmo.neevel.playit.plus");

    // Check the actual launcher GET. A Range-only probe can succeed while
    // a normal download is rejected by the public proxy.
    internal static async Task<string> Test(HttpClient http,Uri origin,Snapshot current)
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct=limit.Token;
        var part="manifest";
        try{
            using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(origin,"/desktop/manifest.json"));
            request.Headers.CacheControl=new(){NoCache=true};
            using var manifest=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(manifest.StatusCode!=HttpStatusCode.OK)return $"manifest HTTP {(int)manifest.StatusCode}";
            if(manifest.Content.Headers.ContentLength>16384)return "manifest too large";
            var buffer=new byte[16385];
            using var body=await manifest.Content.ReadAsStreamAsync(ct);
            int count=0;
            while(count<buffer.Length){
                var n=await body.ReadAsync(buffer.AsMemory(count),ct);
                if(n==0)break;
                count+=n;
            }
            if(count==buffer.Length||Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0,count)))!=current.Id)
                return "manifest differs from the published feed";

            part="ZIP";
            var release=current.Release;
            using var zip=await http.GetAsync(new Uri(origin,"/desktop/releases/"+release.Sha256+".zip"),
                HttpCompletionOption.ResponseHeadersRead,ct);
            if(zip.StatusCode!=HttpStatusCode.OK){
                if(zip.StatusCode==HttpStatusCode.NotFound && origin==Local){
                    part="ZIP HTTP 404, version route";
                    using var levels=await http.GetAsync(new Uri(origin,"/content/versions.json"),
                        HttpCompletionOption.ResponseHeadersRead,ct);
                    if(levels.StatusCode==HttpStatusCode.NotFound)return "ZIP HTTP 404, version route missing";
                }
                return $"ZIP HTTP {(int)zip.StatusCode}";
            }
            if(zip.Content.Headers.ContentLength is long length && length!=release.Bytes)
                return "ZIP length differs from the signed release";
            using var stream=await zip.Content.ReadAsStreamAsync(ct);
            await stream.ReadExactlyAsync(buffer.AsMemory(0,4),ct);
            return buffer[0]==80&&buffer[1]==75&&buffer[2]==3&&buffer[3]==4?"OK":"invalid ZIP header";
        }
        catch(OperationCanceledException){return part+" timed out";}
        catch(Exception e) when(e is HttpRequestException or IOException){return part+" could not be read";}
    }
}
