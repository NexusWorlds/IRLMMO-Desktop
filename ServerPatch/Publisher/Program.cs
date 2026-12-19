using System.Text.Json;

try
{
    if(args.Length!=8)throw new ArgumentException("Use Publish-Update.ps1 to supply the release options.");
    if(args[7]=="status")
    {
        var path=Path.Combine(args[0],"manifest.json");
        if(!File.Exists(path)){ Console.WriteLine("No Windows release published.");return 0; }
        var current=Publishing.Inspect(path,args[2]);
        Console.WriteLine($"Current Windows {current.Release.Version}   {JsonSerializer.Serialize(current.Levels,Publishing.Json)}");
        return 0;
    }
    Publishing.Run(args);
    Console.WriteLine(args[7]=="check" ? "Verified. No feed changes." :
        "Published. Verify /content/versions.json for effective levels including configured server floors.");
    return 0;
}
catch(Exception e){Console.Error.WriteLine("Publication stopped. "+e.Message);return 1;}
