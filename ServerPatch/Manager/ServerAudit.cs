using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ReleaseManager;

internal sealed record AuditResult(bool Passed, string Summary, string Details)
{
    internal static AuditResult Incomplete(string reason) =>
        new(false,"Scan incomplete",reason);
}

internal static class ServerAudit
{
    internal const string Feed="https://api.nuget.org/v3/index.json";
    static readonly string[] Required=["Admin","Api","Core","Infrastructure","Realtime","Tests","Worker"];
    static readonly Regex Code=new(@"\bNU190([0-5])\b",RegexOptions.IgnoreCase);
    static readonly Regex Advisory=new(@"\bGHSA-[a-z0-9-]+\b",RegexOptions.IgnoreCase);

    internal static Task<AuditResult> Scan(string server)=>Scan(server,Feed,Feed);

    // The offline SDK test uses a local package folder and loopback advisory service.
    internal static async Task<AuditResult> Scan(string server,string packages,string advisories)
    {
        var source=Path.Combine(server,"server");
        if(!Directory.Exists(source))return AuditResult.Incomplete("Choose the GameServer folder in Server setup.");
        var projects=Directory.GetDirectories(source)
            .SelectMany(dir=>Directory.GetFiles(dir,"*.csproj")).Order().ToArray();
        foreach(var name in Required)
        {
            string id="IRLMMO."+name;
            if(!projects.Contains(Path.Combine(source,id,id+".csproj"),StringComparer.OrdinalIgnoreCase))
                return AuditResult.Incomplete($"Missing {id}.csproj. Check the selected server checkout.");
        }
        var scratch=Directory.CreateTempSubdirectory("IRLMMO-Audit-");
        try
        {
            var solution=Path.Combine(scratch.FullName,"Server.slnx");
            new XElement("Solution",projects.Select(p=>new XElement("Project",new XAttribute("Path",p)))).Save(solution);
            var config=Path.Combine(scratch.FullName,"NuGet.Config");
            XElement Sources(string kind,string location)
            {
                var entry=new XElement("add",new XAttribute("key","Source"),new XAttribute("value",location));
                if(location.StartsWith("http://127.0.0.1:"))entry.SetAttributeValue("allowInsecureConnections","true");
                return new XElement(kind,new XElement("clear"),entry);
            }
            new XElement("configuration",Sources("packageSources",packages),Sources("auditSources",advisories)).Save(config);
            // A successful command alone does not establish that NuGet audited every project.
            File.WriteAllText(Path.Combine(scratch.FullName,"Directory.Solution.targets"),"""
                <Project>
                  <Target Name="RecordAuditCoverage" AfterTargets="Restore">
                    <WriteLinesToFile File="$(MSBuildThisFileDirectory)coverage.txt" Overwrite="true"
                      Lines="$(RestoreProjectCount)|$(RestoreProjectsAuditedCount)|$(RestoreSkippedCount)" />
                  </Target>
                </Project>
                """);
            var policy=Path.Combine(scratch.FullName,"Audit.targets");
            File.WriteAllText(policy,"""
                <Project>
                  <Target Name="IncludeAllAdvisories" BeforeTargets="CollectNuGetAuditSuppressions">
                    <ItemGroup><NuGetAuditSuppress Remove="@(NuGetAuditSuppress)"/></ItemGroup>
                  </Target>
                </Project>
                """);
            var info=new ProcessStartInfo("dotnet"){
                WorkingDirectory=server,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true
            };
            foreach(string arg in new[]{"restore",solution,"--configfile",config,"--force","--no-http-cache",
                "--verbosity","minimal","--tl:off","-m:1","-p:Configuration=Release","-p:NuGetAudit=true",
                "-p:NuGetAuditMode=all","-p:NuGetAuditLevel=low","-p:NoWarn=","-p:CustomAfterMicrosoftCommonTargets="+policy,
                "-p:ArtifactsPath="+Path.Combine(scratch.FullName,"build")})
                info.ArgumentList.Add(arg);
            // NuGet can retain advisory pages even with --no-http-cache.
            info.Environment["NUGET_HTTP_CACHE_PATH"]=Path.Combine(scratch.FullName,"http");
            info.Environment["DOTNET_CLI_UI_LANGUAGE"]="en-US";
            info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
            using var process=Process.Start(info)??throw new IOException("Unable to start the .NET SDK.");
            var stdout=process.StandardOutput.ReadToEndAsync();
            var stderr=process.StandardError.ReadToEndAsync();
            using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(3));
            try {await process.WaitForExitAsync(deadline.Token);}
            catch(OperationCanceledException)
            {
                if(!process.HasExited)process.Kill(entireProcessTree:true);
                return AuditResult.Incomplete("NuGet took longer than three minutes. Check connectivity and retry.");
            }
            var output=await stdout+"\n"+await stderr;
            var path=Path.Combine(scratch.FullName,"coverage.txt");
            return Evaluate(process.ExitCode,output,File.Exists(path)?File.ReadAllText(path).Trim():"",projects.Length);
        }
        catch(System.ComponentModel.Win32Exception)
        {
            return AuditResult.Incomplete("Cannot start dotnet. Install the .NET 10 SDK and reopen Release Manager.");
        }
        finally {scratch.Delete(true);}
    }

    internal static AuditResult Evaluate(int exit,string output,string coverage,int count)
    {
        var lines=output.Split(['\r','\n'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var findings=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool unavailable=false;
        foreach(var line in lines)
        {
            var match=Code.Match(line);
            if(!match.Success)continue;
            var severity=match.Groups[1].Value;
            if(severity is "0" or "5"){unavailable=true;continue;}
            var advisory=Advisory.Match(line);
            var package=Regex.Match(line,@"Package '([\w.-]+)' ([\w.+-]+)");
            var label=severity switch {"1"=>"Low","2"=>"Moderate","3"=>"High",_=>"Critical"};
            var item=package.Success?$"{package.Groups[1].Value} {package.Groups[2].Value}":match.Value;
            string id=advisory.Success?advisory.Value:item;
            findings.Add($"{label}    {item}    {advisory.Value}".TrimEnd());
            if(severity!="1")ids.Add(id);
        }
        string list=string.Join("\n",findings);
        if(unavailable || exit!=0 || coverage!=$"{count}|{count}|0" || count==0)
        {
            string reason=unavailable?"NuGet could not load vulnerability data. Check access to api.nuget.org.":
                exit!=0?"NuGet restore failed. Check the .NET 10 SDK and run dotnet restore on the server checkout.":
                "NuGet did not confirm full coverage. Check the SDK and server project files.";
            var error=Regex.Match(output,@"\b(?:NETSDK|NU|MSB)\d{4}\b");
            if(error.Success)reason+=" ("+error.Value+")";
            return AuditResult.Incomplete((reason+"\n"+list).TrimEnd());
        }
        string scope=$"NuGet audited {count} server projects, including indirect dependencies.";
        if(ids.Count>0)return new(false,$"Blocked by {ids.Count} "+(ids.Count==1?"advisory":"advisories"),
            list+"\n\n"+scope+" Update affected packages and retry.");
        return new(true,findings.Count==0?"Passed":"Passed with low severity warnings",
            scope+"\nNo moderate, high or critical advisories reported."+(list.Length>0?"\n\n"+list:""));
    }
}
