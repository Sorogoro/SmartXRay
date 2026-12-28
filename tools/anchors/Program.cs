using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using SmartXRay.Analysis;

const int limit = 4 * 1024 * 1024;
if (args.Length != 4)
{
    Console.Error.WriteLine("Anchors /pfad/ffmpeg Referenzvideo Eingabe.json NeueDatei.json");
    return 2;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    string ffmpeg = Path.GetFullPath(args[0]);
    string video = Path.GetFullPath(args[1]);
    var file = new FileInfo(args[2]);
    if (File.Exists(args[3])) throw new IOException("Die Ausgabedatei existiert bereits.");
    if (!FrameProbe.IsFile(video) || !FrameProbe.IsFile(ffmpeg) || file.Length is <= 0 or > limit)
        throw new IOException("Lokales Video, FFmpeg oder Zeitachse fehlt oder ist zu groß.");
    var doc = JsonNode.Parse(await File.ReadAllBytesAsync(file.FullName, stop.Token))?.AsObject();
    if (doc == null || doc["format"]?.GetValue<string>() != "smart-xray/1" ||
        doc["durationMs"]?.GetValue<long>() is not long duration || duration is <= 0 or > 172_800_000)
        throw new InvalidDataException("Erwartet wird smart-xray/1 mit durationMs.");

    var options = new ScanOptions(ffmpeg);
    FrameProbe.Validate(0, Math.Min(duration, 60_000), options);
    if (Math.Abs(await ProbeDuration(ffmpeg, video, stop.Token) - duration) > 250)
        throw new InvalidDataException("Laufzeit der Zeitachse weicht um mehr als 250 ms vom Referenzvideo ab.");
    var marks = new List<FrameMark>();
    for (long cursor = 0; cursor < duration; cursor += 60_000)
    {
        long end = Math.Min(duration, cursor + 60_000);
        marks.AddRange(await FrameProbe.VideoAsync(video, cursor, end, options, stop.Token));
        if (marks.Count > 20_000) throw new InvalidDataException("Mehr als 20.000 Bildsignaturen.");
        Console.Error.Write($"\r{end * 100 / duration,3} %   {marks.Count} Bildsignaturen");
    }

    var sections = Alignment.Match(marks, marks, stop.Token);
    if (sections.Length == 0) throw new InvalidDataException("Keine ausreichend eindeutige Ankerkette.");
    doc["anchors"] = JsonSerializer.SerializeToNode(marks, JsonSerializerOptions.Web);
    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(doc);
    if (bytes.Length > limit) throw new InvalidDataException("Zeitachse übersteigt 4 MiB.");
    stop.Token.ThrowIfCancellationRequested();
    using var output = File.Open(args[3], FileMode.CreateNew, FileAccess.Write, FileShare.None);
    output.Write(bytes);
    Console.Error.WriteLine($"\n{sections.Length} eindeutige Abschnitte im Selbstvergleich. Bitte Schnittfassung prüfen.");
    return 0;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("\nAbgebrochen.");
    return 130;
}
catch (Exception e) when (e is IOException or InvalidDataException or JsonException or InvalidOperationException
    or UnauthorizedAccessException or System.ComponentModel.Win32Exception or ArgumentException)
{
    Console.Error.WriteLine("\n" + e.Message);
    return 1;
}

static async Task<double> ProbeDuration(string ffmpeg, string video, CancellationToken ct)
{
    string probe = Path.Combine(Path.GetDirectoryName(ffmpeg)!, "ffprobe" + Path.GetExtension(ffmpeg));
    if (!FrameProbe.IsFile(probe)) throw new IOException("ffprobe muss neben ffmpeg liegen.");
    var command = new ProcessStartInfo(probe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
    foreach (string value in new[] { "-v", "quiet", "-protocol_whitelist", "file", "-format_whitelist", FrameProbe.Containers,
        "-show_entries", "format=duration", "-of", "csv=p=0", "file:" + video })
        command.ArgumentList.Add(value);
    using var child = Process.Start(command) ?? throw new IOException("ffprobe fehlt.");
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
    timeout.CancelAfter(TimeSpan.FromSeconds(30));
    try
    {
        string value = await child.StandardOutput.ReadToEndAsync(timeout.Token);
        await child.WaitForExitAsync(timeout.Token);
        if (child.ExitCode != 0 || !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
            || !double.IsFinite(seconds))
            throw new InvalidDataException("ffprobe konnte die Laufzeit nicht ermitteln.");
        return seconds * 1000;
    }
    finally
    {
        if (!child.HasExited) child.Kill();
    }
}
