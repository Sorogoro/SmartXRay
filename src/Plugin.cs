using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartXRay.Analysis;
using SmartXRay.Faces;

namespace SmartXRay;

public sealed class Settings : BasePluginConfiguration
{
    public bool Enabled { get; set; } = true;
    public Guid[] LibraryIds { get; set; } = [];
    public bool Sidecars { get; set; } = true;
    public bool Remote { get; set; }
    public bool Tmdb { get; set; }
    public bool LocalAnalysis { get; set; }
    public bool FaceRecognition { get; set; }
    public bool FaceFfmpeg { get; set; }
    public bool FaceJellyfinReferences { get; set; } = true;
    public bool FaceTmdbReferences { get; set; }
    public double FaceThreshold { get; set; } = .55;
    public int FaceRamMb { get; set; } = 512;
    public int CpuThreads { get; set; } = 1;
    public int RamMb { get; set; } = 256;
    public bool Hardware { get; set; }
    public int GpuIndex { get; set; }
    public int DutyPercent { get; set; } = 60;
    public bool Throttle { get; set; } = true;
    public double MinConfidence { get; set; } = .85;
    public int RequestsPerMinute { get; set; } = 6;
    public bool Valid() => LibraryIds is { Length: <= 4096 } && CpuThreads is >= 1 and <= 8 &&
        RamMb is >= 64 and <= 2048 && GpuIndex is >= 0 and <= 7 && MinConfidence is >= .5 and <= 1 &&
        DutyPercent is >= 10 and <= 100 && RequestsPerMinute is >= 1 and <= 60 &&
        FaceThreshold is >= .50 and <= .85 && FaceRamMb is >= 256 and <= 2048;
}

public sealed class Plugin : BasePlugin<Settings>, IHasWebPages
{
    public Plugin(IApplicationPaths paths, IXmlSerializer serializer) : base(paths, serializer) => Instance = this;
    public static Plugin Instance { get; private set; } = null!;
    internal static Settings Options => Instance.Configuration;
    public override string Name => "Smart X-Ray";
    public override Guid Id => new("1ab62c65-6afb-488d-b0ba-72bba8a91f90");
    public override string Description => "Szenen, Besetzung und Sprachrollen aus lokalen und freigegebenen Zeitachsen.";
    public override void UpdateConfiguration(BasePluginConfiguration configuration)
    {
        if (configuration is not Settings s || !s.Valid()) throw new ArgumentException("Ungültige Einstellungen.");
        base.UpdateConfiguration(configuration);
    }
    public IEnumerable<PluginPageInfo> GetPages() =>
        [new() { Name = "SmartXRay", DisplayName = Name, EnableInMainMenu = true,
            MenuIcon = "groups", EmbeddedResourcePath = "SmartXRay.Web.admin.html" }];
}

public sealed class Registration : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost applicationHost)
    {
        services.AddSingleton(sp => new Store(Path.Combine(sp.GetRequiredService<IApplicationPaths>().DataPath, "smart-xray", "cache.db")));
        services.AddSingleton(sp => new Tmdb(sp.GetRequiredService<Store>(), sp.GetRequiredService<IApplicationPaths>(),
            sp.GetRequiredService<ILogger<Tmdb>>()));
        services.AddSingleton<Catalog>();
        services.AddSingleton<FrameSampler>();
        services.AddSingleton<FaceFrames>();
        services.AddSingleton(_ => FaceEngine.FromEnvironment());
        services.AddSingleton<FaceReferences>();
        services.AddSingleton<FaceRecognition>();
        services.AddSingleton(_ => Central.FromEnvironment());
        services.AddHostedService<Worker>();
    }
}
