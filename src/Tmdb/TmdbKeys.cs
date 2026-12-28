using System.Globalization;
using System.Text.RegularExpressions;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;

namespace SmartXRay;

/// <summary>The TMDB request described by a <see cref="Media.TmdbKey"/>.</summary>
public readonly record struct TmdbTarget(bool Episode, int MovieId, int SeriesId, int Season, int EpisodeNumber);

/// <summary>
/// Builds and parses the cache key for one title. Episodes use the series TMDB id plus
/// season/episode numbers; the episode's own TMDB id is never used as a series id.
/// </summary>
public static class TmdbKeys
{
    private static readonly Regex MoviePattern = new(@"^movie:tmdb:(?<id>[1-9][0-9]{0,9})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex EpisodePattern = new(@"^episode:tmdb:(?<series>[1-9][0-9]{0,9}):s(?<season>0|[1-9][0-9]{0,3}):e(?<episode>0|[1-9][0-9]{0,3})$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static string? For(Video title, Func<Guid, Series?>? seriesLookup = null)
    {
        if (title is Movie movie) return Movie(movie.ProviderIds);
        if (title is not Episode episode) return null;
        // Resolve through the series lookup; accessing Episode.Series directly can require
        // Jellyfin's library context and is not safe in detached callers/tests.
        var series = episode.SeriesId != Guid.Empty ? seriesLookup?.Invoke(episode.SeriesId) : null;
        return series == null ? null : Episode(series.ProviderIds, episode.ParentIndexNumber, episode.IndexNumber);
    }

    public static string? Movie(IReadOnlyDictionary<string, string> ids)
    {
        var id = Provider(ids, "Tmdb");
        return id == null ? null : $"movie:tmdb:{id}";
    }

    public static string? Episode(IReadOnlyDictionary<string, string> seriesIds, int? season, int? episode)
    {
        var id = Provider(seriesIds, "Tmdb");
        if (id == null || season is not { } s || episode is not { } e || s is < 0 or > 9999 || e is < 0 or > 9999) return null;
        return $"episode:tmdb:{id}:s{s.ToString(CultureInfo.InvariantCulture)}:e{e.ToString(CultureInfo.InvariantCulture)}";
    }

    public static bool TryParse(string? key, out TmdbTarget target)
    {
        target = default;
        if (string.IsNullOrEmpty(key) || key.Length > 80) return false;
        var match = MoviePattern.Match(key);
        if (match.Success && int.TryParse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var movie))
        {
            target = new(false, movie, 0, 0, 0);
            return true;
        }
        match = EpisodePattern.Match(key);
        if (match.Success &&
            int.TryParse(match.Groups["series"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var series) &&
            int.TryParse(match.Groups["season"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var season) &&
            int.TryParse(match.Groups["episode"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var episode))
        {
            target = new(true, 0, series, season, episode);
            return true;
        }
        return false;
    }

    private static string? Provider(IReadOnlyDictionary<string, string> ids, string name)
    {
        if (!ids.TryGetValue(name, out var value)) return null;
        value = value?.Trim() ?? "";
        if (value.Length is 0 or > 20 || !value.All(char.IsAsciiDigit) ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
            return null;
        return number.ToString(CultureInfo.InvariantCulture);
    }
}
