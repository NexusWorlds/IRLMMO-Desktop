using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ReleaseManager;

internal static class AuditChecks
{
    internal static async Task<AuditResult> Run(string folder,Action<bool,string> check)
    {
        foreach(var code in new[]{"NU1900","NU1902","NU1903","NU1904","NU1905"})
            check(!ServerAudit.Evaluate(0,"warning "+code,"7|7|0",7).Passed,code+" blocks publication");
        check(ServerAudit.Evaluate(0,"warning NU1901","7|7|0",7).Passed,"low severity is advisory");
        check(!ServerAudit.Evaluate(1,"","7|7|0",7).Passed&&!ServerAudit.Evaluate(0,"","7|6|0",7).Passed&&
            !ServerAudit.Evaluate(0,"","",7).Passed,"restore failure or absent audit coverage blocks publication");
        var server=Directory.CreateDirectory(Path.Combine(folder,"Audit fixture")).FullName;
        check(!(await ServerAudit.Scan(server)).Passed,"missing projects block publication");
        var packages=Directory.CreateDirectory(Path.Combine(server,"packages")).FullName;
        foreach(var name in new[]{"Parent","Child"})
        {
            using var zip=ZipFile.Open(Path.Combine(packages,$"Fixture.{name}.1.0.0.nupkg"),ZipArchiveMode.Create);
            using var writer=new StreamWriter(zip.CreateEntry($"Fixture.{name}.nuspec").Open());
            string deps=name=="Parent"?"""<dependencies><dependency id="Fixture.Child" version="1.0.0"/></dependencies>""":"";
            writer.Write($"<package><metadata><id>Fixture.{name}</id><version>1.0.0</version><authors>Test</authors><description>Offline</description>{deps}</metadata></package>");
        }
        foreach(var project in new[]{"Admin","Api","Core","Infrastructure","Realtime","Tests","Worker"})
        {
            var id="IRLMMO."+project;
            var dir=Directory.CreateDirectory(Path.Combine(server,"server",id)).FullName;
            string reference=project=="Core"?"""<PackageReference Include="Fixture.Parent" Version="1.0.0"/>""":
                """<ProjectReference Include="../IRLMMO.Core/IRLMMO.Core.csproj"/>""";
            File.WriteAllText(Path.Combine(dir,id+".csproj"),
                $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net9.0</TargetFramework><NuGetAudit>false</NuGetAudit><NoWarn>NU1904</NoWarn></PropertyGroup><ItemGroup>{reference}<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-aaaa-bbbb-cccc"/></ItemGroup></Project>""");
        }
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        var url=$"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}";
        using var stop=new CancellationTokenSource();
        int severity=3;
        async Task Serve()
        {
            try
            {
                while(!stop.IsCancellationRequested)
                {
                    using var socket=await listener.AcceptTcpClientAsync(stop.Token);
                    using var stream=socket.GetStream();
                    using var reader=new StreamReader(stream,leaveOpen:true);
                    var request=await reader.ReadLineAsync(stop.Token)??"";
                    while(!string.IsNullOrEmpty(await reader.ReadLineAsync(stop.Token))){}
                    string body=severity==-2?"""{"version":"3.0.0","resources":[]}""":request.Contains("/index.json")?
                        $$"""{"version":"3.0.0","resources":[{"@id":"{{url}}/list.json","@type":"VulnerabilityInfo/6.7.0"}]}""":
                        request.Contains("/list.json")?
                        $$"""[{"@name":"base","@id":"{{url}}/base.json","@updated":"2026-01-01T00:00:00Z"}]""":
                        severity<0?"""{"other.library":[{"url":"https://github.com/advisories/GHSA-aaaa-bbbb-cccc","severity":3,"versions":"[1.0.0, 1.1.0)"}]}""":
                        $$"""{"fixture.child":[{"url":"https://github.com/advisories/GHSA-aaaa-bbbb-cccc","severity":{{severity}},"versions":"[1.0.0, 1.1.0)"}]}""";
                    await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: {body.Length}\r\n\r\n{body}"));
                }
            }
            catch(OperationCanceledException) when(stop.IsCancellationRequested){}
        }
        var serving=Serve();
        var saved=Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        Environment.SetEnvironmentVariable("NUGET_PACKAGES",Path.Combine(server,"cache"));
        try
        {
            var blocked=await ServerAudit.Scan(server,packages,url+"/index.json");
            check(!blocked.Passed&&blocked.Summary=="Blocked by 1 advisory"&&blocked.Details.Contains("Fixture.Child"),
                "real SDK identifies a transitive advisory once across projects. "+blocked.Summary+" "+blocked.Details);
            severity=0;
            var low=await ServerAudit.Scan(server,packages,url+"/index.json");
            check(low.Passed&&low.Details.Contains("Low")&&low.Details.Contains("Fixture.Child"),"low severity stays visible after a blocked scan");
            severity=-1;
            var clear=await ServerAudit.Scan(server,packages,url+"/index.json");
            check(clear.Passed,"real SDK refreshes clean advisory data. "+clear.Summary+" "+clear.Details);
            severity=-2;
            var missing=await ServerAudit.Scan(server,packages,url+"/index.json");
            check(!missing.Passed&&missing.Summary=="Scan incomplete","real SDK rejects an unavailable vulnerability database after a clean scan");
            check(!Directory.EnumerateDirectories(Path.Combine(server,"server"),"obj",SearchOption.AllDirectories).Any(),
                "scan keeps generated project outputs outside server source");
            return clear;
        }
        finally
        {
            Environment.SetEnvironmentVariable("NUGET_PACKAGES",saved);
            stop.Cancel();
            await serving;
        }
    }
}
