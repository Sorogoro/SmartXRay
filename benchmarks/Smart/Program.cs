using System.Diagnostics;
using System.Globalization;
using SmartXRay;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args.Length != 2 || Directory.Exists(args[1]))
    throw new ArgumentException("Expected movie.xray.json and an unused output directory");
var folder = Directory.CreateDirectory(args[1]).FullName;
var file = Path.Combine(folder,"cache.db");
var entries = Enumerable.Range(0,10).Select(i=>new Credit("j"+i,"Actor "+i,"Role "+i)).ToArray();
Media Movie(int i) => new(i.ToString("x32"), "fixture"+i,7200000,["movie:tmdb:"+i],1,DateTime.UnixEpoch,"library",entries);
var film = Movie(1);
Timeline Load() => Importer.Parse(File.ReadAllBytes(args[0]),film);
var source = Load();
Console.WriteLine("name,n,msPerOp,cpuMsPerOp,cpuPercent,dbBytes");
void Measure(string name,int n,Action run,bool warm = true)
{
    if(warm) run();
    using var p = Process.GetCurrentProcess();
    var before = p.TotalProcessorTime;
    var watch = Stopwatch.StartNew();
    for(var i=0;i<n;i++) run();
    watch.Stop();
    var cpu=(p.TotalProcessorTime-before).TotalMilliseconds;
    var ms=watch.Elapsed.TotalMilliseconds;
    Console.WriteLine($"{name},{n},{ms/n:F5},{cpu/n:F5},{cpu*100/ms:F1},");
}
void Size(string name) => Console.WriteLine($"{name},,,,,{new FileInfo(file).Length}");
using(var db = new Store(file))
{
    db.Observe(film,true,false);
    Measure("file-parse-view",1000,()=> _=new SceneView(entries,Load(),[]));
    if(!db.Save(film,source,"admin")) throw new Exception();
    var view=db.Read(film);
    Measure("10000-view-results",100,()=> {
        for(int i=0;i<10000;i++)
        {
            long t=(i*73%7200)*1000+500;
            var result=view.Lookup(film,t,"deu",.85);
            if(!result.InScene || result.Entries.Length!=1 || result.Entries[0].Key!="x"+(t/30000%10))
                throw new InvalidDataException("Incorrect position");
        }
    });
    Measure("10000-LRU-results",100,()=> {
        for(int i=0;i<10000;i++)
        {
            long t=(i*73%7200)*1000+500;
            if(!db.Read(film).Lookup(film,t,"deu",.85).InScene) throw new Exception();
        }
    });
}
Size("one");
int previous=1;
foreach(int count in new[]{1500,10000})
{
    using(var db=new Store(file))
    {
        int i=previous;
        Measure($"observe-to-{count}",count-previous,()=> {
            var m=Movie(++i);
            db.Observe(m,false,false);
        },false);
        int next=previous/10;
        Measure($"import-to-{count/10}",count/10-next,()=>{
            var m=Movie(++next*10);
            if(!db.Save(m,Importer.Parse(File.ReadAllBytes(args[0]),m),"sidecar")) throw new Exception();
        },false);
        Measure($"read-{count}",1000000,()=> {
            var m=Movie(count);
            if(!db.Read(m).Lookup(m,5500,"de",.85).InScene) throw new Exception();
        });
        if(db.Stats(0,false).Titles!=count) throw new Exception();
    }
    Size(count.ToString());
    previous=count;
}
