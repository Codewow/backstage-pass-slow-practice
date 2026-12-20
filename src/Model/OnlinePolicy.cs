using System;

namespace BackstagePass.SlowPractice.Model;

/// <summary>
/// Which online requests the HTTP gate stops (pure; unit-tested).
/// <list type="bullet">
/// <item>While a slow song is being played (gameplay scene alive): every request (fail closed, nothing leaves the game).</item>
/// <item>After a slow song, until the next song starts at a normal speed: everything that carries a result
///   (performance stream, replays, stats, leaderboards, gameplay analytics).</item>
/// <item>Otherwise: nothing (the mod is idle at normal speeds).</item>
/// </list>
/// </summary>
public static class OnlinePolicy
{
    public static readonly string[] ResultPaths =
    {
        "/track_stream",
        "/api/player/replay",
        "/api/player/stats",
        "/leaderboards/",
        "/api/player/analytics/gameplay",
    };

    public static bool ShouldBlock(string uri, bool slowSong, bool inGameplay)
    {
        if (!slowSong) return false;
        if (inGameplay) return true;
        if (string.IsNullOrEmpty(uri)) return true;
        foreach (var p in ResultPaths)
            if (uri.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return false;
    }

    /// <summary>The path of a URI for logging (no host, no query).</summary>
    public static string SafePath(string uri)
    {
        try { return new Uri(uri).AbsolutePath; } catch { return "(request)"; }
    }
}
