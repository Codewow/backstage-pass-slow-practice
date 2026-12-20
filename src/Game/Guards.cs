using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BackstagePass.SlowPractice.Model;
using HarmonyLib;
using GameplayManager = RebirthClient.Gameplay.GameplayManager;

namespace BackstagePass.SlowPractice.Game;

/// <summary>
/// The offline gate, installed at startup (same pattern as the song loader and World Tour). While <see cref="Session.Slow"/>:
///  - HTTP: every request during the slow song's gameplay, and afterwards every result-carrying request until the next
///    song, is redirected to a dead local address at HttpClient.SendAsync/SendAsyncWorker (the game sees a network error);
///  - the live performance tracker is cancelled and the band's stat saving disabled (see <see cref="Session"/>);
///  - ProgressionTracker.UpdateSongStats (XP, best scores, quests), GameplayManager.SaveReplayAndStats and
///    AchievementManager.ApplyResultStats are skipped.
/// If any of it cannot be installed, <see cref="Ready"/> stays false and the extended range is never offered.
/// Nothing here does anything at normal speeds.
/// </summary>
internal static class Guards
{
    public static bool Ready { get; private set; }
    public static readonly List<string> Missing = new();
    const string Dead = "http://127.0.0.1:9/blocked-by-backstagepass-slowpractice";

    public static void Apply(Harmony h)
    {
        bool ok = true;

        // 1. HTTP gate. Mono's HttpClient routes SendAsync -> SendAsyncWorker -> handler, so gate both client layers
        //    (not the handler: an exception there turns into a null Task for the caller).
        var gates = AccessTools.GetDeclaredMethods(typeof(Il2CppSystem.Net.Http.HttpClient))
            .Where(m => (m.Name == "SendAsync" || m.Name == "SendAsyncWorker") && m.GetParameters().FirstOrDefault()?.ParameterType == typeof(Il2CppSystem.Net.Http.HttpRequestMessage))
            .ToList();
        int gated = 0;
        foreach (var g in gates)
            if (Patch(h, g, nameof(HttpGatePrefix), null)) gated++;
        if (gated == 0 || !gates.Any(g => g.Name == "SendAsyncWorker")) { ok = false; Missing.Add("HTTP gate"); }

        // 2. Progress, saving, achievements.
        ok &= Require(h, typeof(RebirthClient.Common.Progression.ProgressionTracker), "UpdateSongStats", nameof(SkipBoolPrefix), null);
        ok &= Require(h, typeof(GameplayManager), "SaveReplayAndStats", nameof(SkipPrefix), null);
        ok &= Require(h, typeof(RebirthClient.Common.Achievements.AchievementManager), "ApplyResultStats", nameof(SkipPrefix), null);

        // 3. Song lifecycle: start (reset), players spawned (cancel tracker / disable saves when slow).
        ok &= Require(h, typeof(GameplayManager), "Awake", nameof(AwakePrefix), null);
        ok &= Require(h, typeof(GameplayManager), "SpawnPlayers", null, nameof(SpawnPlayersPostfix));
        // End of the gameplay scene: optional (without it every request stays blocked after a slow song until the next song).
        if (!Require(h, typeof(GameplayManager), "OnDestroy", nameof(OnDestroyPrefix), null))
            Plugin.L.LogWarning("GameplayManager.OnDestroy hook missing: after a slow song ALL online requests stay blocked until the next song starts.");

        Ready = ok;
        if (ok) Plugin.L.LogInfo($"Offline gate installed (HTTP gate on {gated} methods, progress/replay/achievement saves guarded).");
    }

    static bool Require(Harmony h, Type t, string method, string prefix, string postfix)
    {
        var m = t == null ? null : AccessTools.GetDeclaredMethods(t).FirstOrDefault(x => x.Name == method);
        if (m == null) { Missing.Add($"{t?.Name}.{method} (not found)"); return false; }
        if (Patch(h, m, prefix, postfix)) return true;
        Missing.Add($"{t.Name}.{method}");
        return false;
    }

    static bool Patch(Harmony h, MethodBase m, string prefix, string postfix)
    {
        try
        {
            h.Patch(m, prefix: prefix == null ? null : new HarmonyMethod(typeof(Guards), prefix),
                       postfix: postfix == null ? null : new HarmonyMethod(typeof(Guards), postfix));
            return true;
        }
        catch (Exception e) { Plugin.L.LogWarning($"hook {m.DeclaringType?.Name}.{m.Name} failed: {e.Message}"); return false; }
    }

    // ------------------------------------------------------------------ hooks

    static void HttpGatePrefix(Il2CppSystem.Net.Http.HttpRequestMessage request)
    {
        if (!Session.Slow) return;
        string uri = null;
        try
        {
            uri = request?.RequestUri?.ToString();
            if (!OnlinePolicy.ShouldBlock(uri, true, Session.InGameplay)) return;
            request.RequestUri = new Il2CppSystem.Uri(Dead);
            Plugin.L.LogInfo("Slow song (offline): blocked online request " + (uri == null ? "(request)" : OnlinePolicy.SafePath(uri)));
        }
        catch (Exception e)
        {
            Plugin.L.LogError("HTTP gate error: " + e.Message);
            try { request.RequestUri = new Il2CppSystem.Uri(Dead); } catch { }   // fail closed
        }
    }

    static bool SkipPrefix(MethodBase __originalMethod)
    {
        if (!Session.Slow) return true;
        Plugin.L.LogInfo($"Slow song (offline): skipped {__originalMethod.DeclaringType?.Name}.{__originalMethod.Name}");
        return false;
    }

    static bool SkipBoolPrefix(ref bool __result)
    {
        if (!Session.Slow) return true;
        __result = false;
        Plugin.L.LogInfo("Slow song (offline): skipped ProgressionTracker.UpdateSongStats (no XP, best scores or quests)");
        return false;
    }

    static void AwakePrefix(GameplayManager __instance)
    {
        try { Session.BeginSong(__instance); }
        catch (Exception e) { Plugin.L.LogWarning("GameplayManager.Awake hook: " + e.Message); }
    }

    static void SpawnPlayersPostfix(GameplayManager __instance)
    {
        try { Session.PlayersSpawned(__instance); }
        catch (Exception e) { Plugin.L.LogWarning("SpawnPlayers hook: " + e.Message); }
    }

    static void OnDestroyPrefix()
    {
        try { Session.EndGameplay(); }
        catch (Exception e) { Plugin.L.LogWarning("GameplayManager.OnDestroy hook: " + e.Message); }
    }
}
