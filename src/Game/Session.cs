using System;
using GameplayManager = RebirthClient.Gameplay.GameplayManager;

namespace BackstagePass.SlowPractice.Game;

/// <summary>
/// Per-song state. <see cref="Slow"/> becomes true the moment a speed below the game's minimum is applied and stays
/// true (sticky) until the next song starts (GameplayManager.Awake), even if the player goes back up to a normal speed:
/// a song that was played slow at any point never reaches anything online.
/// </summary>
internal static class Session
{
    public static volatile bool Slow;
    public static volatile bool InGameplay;
    public static volatile int SlowestPercent;

    static GameplayManager _manager;
    static bool _playersSpawned;
    static bool _offlineApplied;

    /// <summary>GameplayManager.Awake (prefix): a new song begins.</summary>
    public static void BeginSong(GameplayManager manager)
    {
        if (Slow) Plugin.L.LogInfo("New song: previous slow-song offline mode ended.");
        Slow = false;
        SlowestPercent = 0;
        InGameplay = true;
        _manager = manager;
        _playersSpawned = false;
        _offlineApplied = false;
    }

    /// <summary>GameplayManager.OnDestroy: the gameplay scene is gone (result-carrying requests stay blocked until the next song).</summary>
    public static void EndGameplay()
    {
        InGameplay = false;
        _manager = null;
        _playersSpawned = false;
    }

    /// <summary>Called BEFORE a slow speed is applied (fail closed: the gate is up before the audio changes).</summary>
    public static void MarkSlow(int percent)
    {
        bool first = !Slow;
        Slow = true;
        if (SlowestPercent == 0 || percent < SlowestPercent) SlowestPercent = percent;
        if (first)
        {
            Plugin.L.LogWarning($"Song speed {percent}% is below the game's {Plugin.GameMin}% minimum: OFFLINE PRACTICE - this song sends no scores, leaderboards, replays, stats, progress or achievements.");
            UI.Driver.Toast($"Slow practice {percent}%: offline only (no scores, stats or progress)");
        }
        if (_playersSpawned) ApplyOfflineToGameplay();
    }

    /// <summary>GameplayManager.SpawnPlayers (postfix): band and performance tracker exist now.</summary>
    public static void PlayersSpawned(GameplayManager manager)
    {
        _manager = manager ?? _manager;
        _playersSpawned = true;
        if (Slow) ApplyOfflineToGameplay();
    }

    /// <summary>The game's own "this player's result does not count" calls: cancel the live performance tracker and stat saving.</summary>
    static void ApplyOfflineToGameplay()
    {
        if (_offlineApplied || _manager == null) return;
        _offlineApplied = true;
        try { _manager.CancelPerformanceServer("Slow practice (offline)"); }
        catch (Exception e) { Plugin.L.LogWarning("CancelPerformanceServer: " + e.Message); }
        try
        {
            var band = _manager._band;
            if (band != null) { band.DisableSaves(); Plugin.L.LogInfo("Slow song: performance tracking cancelled, stat saving disabled."); }
            else Plugin.L.LogWarning("Slow song: band not created yet; relying on the skipped save/progression hooks and the HTTP gate.");
        }
        catch (Exception e) { Plugin.L.LogWarning("DisableSaves: " + e.Message); }
    }
}
