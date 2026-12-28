using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;

const string plugin = "Jellyfin.Plugin.SmartXRay.dll";
var binary = Path.Combine("src/bin/Release/net10.0",plugin);
if (!File.Exists(binary) || !File.Exists("SmartXRay.slnx"))
    throw new InvalidOperationException("Run the Release build from the solution root first.");
var version = AssemblyName.GetAssemblyName(binary).Version!.ToString();
var dir = Directory.CreateDirectory(args.Length == 1 ? args[0] : "artifacts").FullName;
var name = $"SmartXRay-{version}-jf12.4";
var dest = $"SmartXRay_{version}/";
var package = new Dictionary<string,string> {
    [dest+plugin]=binary,[dest+"LICENSE"]="LICENSE",[dest+"INSTALL.md"]="INSTALL.md",
    [dest+"src/Web/player.js"]="src/Web/player.js",[dest+"docs/Web.md"]="docs/Web.md",
    [dest+"docs/TMDB.md"]="docs/TMDB.md",
    [dest+"docs/API.md"]="docs/API.md",[dest+"docs/Architektur.md"]="docs/Architektur.md",
    [dest+"docs/Änderungsbericht-0.4.0.0.md"]="docs/Änderungsbericht-0.4.0.0.md",
    [dest+"docs/Änderungsbericht-0.4.1.0.md"]="docs/Änderungsbericht-0.4.1.0.md",
    [dest+"docs/Änderungsbericht-0.5.0.0.md"]="docs/Änderungsbericht-0.5.0.0.md",
    [dest+"docs/Änderungsbericht-0.5.0.0.en.md"]="docs/Änderungsbericht-0.5.0.0.en.md",
    [dest+"docs/Änderungsbericht-0.5.1.0.md"]="docs/Änderungsbericht-0.5.1.0.md",
    [dest+"docs/Änderungsbericht-0.5.1.0.en.md"]="docs/Änderungsbericht-0.5.1.0.en.md",
    [dest+"docs/Änderungsbericht-0.5.2.0.md"]="docs/Änderungsbericht-0.5.2.0.md",
    [dest+"docs/Änderungsbericht-0.5.2.0.en.md"]="docs/Änderungsbericht-0.5.2.0.en.md",
    [dest+"docs/Änderungsbericht-0.5.3.0.md"]="docs/Änderungsbericht-0.5.3.0.md",
    [dest+"docs/Änderungsbericht-0.5.3.0.en.md"]="docs/Änderungsbericht-0.5.3.0.en.md",
    [dest+"docs/Änderungsbericht-0.5.4.0.md"]="docs/Änderungsbericht-0.5.4.0.md",
    [dest+"docs/Änderungsbericht-0.5.4.0.en.md"]="docs/Änderungsbericht-0.5.4.0.en.md",
    [dest+"docs/Szenen.md"]="docs/Szenen.md",[dest+"docs/Szenen.en.md"]="docs/Szenen.en.md",
    [dest+"face-worker/worker.py"]="face-worker/worker.py",
    [dest+"face-worker/requirements.txt"]="face-worker/requirements.txt",
    [dest+"face-worker/setup.sh"]="face-worker/setup.sh",
    [dest+"face-worker/setup.ps1"]="face-worker/setup.ps1",
    [dest+"docs/Gesichter.md"]="docs/Gesichter.md",
    [dest+"examples/Film.smartxray.json"]="examples/Film.smartxray.json",
    [dest+"examples/Animation.smartxray.json"]="examples/Animation.smartxray.json",
    [dest+"examples/MaskedTwins.smartxray.json"]="examples/MaskedTwins.smartxray.json"
};
void Write(string filename, Dictionary<string,string> files)
{
    var output=Path.Combine(dir,filename);
    using(var zip=ZipFile.Open(output,ZipArchiveMode.Create))
    {
        foreach(var (path,source) in files.OrderBy(k=>k.Key,StringComparer.Ordinal))
        {
            var entry=zip.CreateEntry(path,CompressionLevel.NoCompression);
            entry.LastWriteTime=new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero);
            entry.ExternalAttributes=unchecked((int)0x81a40000);
            using var stream=entry.Open();
            using var input=File.OpenRead(source);
            input.CopyTo(stream);
        }
    }
    using var file=File.OpenRead(output);
    Console.WriteLine($"{Convert.ToHexStringLower(SHA256.HashData(file))}  {filename}");
}
Write(name+".zip",package);
var sources = new Dictionary<string,string>();
foreach(var p in new[] {"README.md","INSTALL.md","LICENSE",".gitignore",".gitattributes","SmartXRay.slnx",
    "Directory.Build.props","global.json","NuGet.Config","build.sh"}) sources["SmartXRay/"+p]=p;
foreach(var folder in new[] {"src","tests","tools","service","integration","docs","webtests","benchmarks","examples","face-worker"})
{
    foreach(var file in Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories))
    {
        var path = file.Replace('\\','/');
        if (path.Split('/').Any(s=>s is "obj" or "bin" or "node_modules" or "TestResults")) continue;
        if (Path.GetExtension(file) is ".cs" or ".csproj" or ".md" or ".js" or ".mjs" or ".cjs" or ".html"
            or ".json" or ".csv" or ".sh" or ".ps1" or ".yml" or ".png" or ".py" or ".txt") sources["SmartXRay/"+path]=file;
    }
}
Write("SmartXRay-"+version+"-source.zip",sources);
