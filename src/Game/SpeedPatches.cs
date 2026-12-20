using System;
using BackstagePass.SlowPractice.Model;
using HarmonyLib;
using SongPlayer = RebirthClient.Common.Playback.SongPlayer;

namespace BackstagePass.SlowPractice.Game;

/// <summary>
/// The game's song clock is <c>SongPlayer</c>. Its speed (<c>SongSpeedPercentage</c>) drives everything the game scales
/// with speed: song/visual/input time (so chart timing, highway scroll and hit windows), the band's engine speed and the
/// result's speed. Two places limit it:
///  - <c>SetSpeedPercentage(int)</c> clamps to 75..125 (all callers go through it: song start, the game's
///    SetSongSpeed, practice-mode faster/slower via AdjustSpeedPercentage);
///  - <c>get_RealSongSpeed</c> (audio rate = speed + sync correction) clamps to 50..150 %.
/// For requests below 75 (only) and only when allowed, the prefix does exactly what the original does, without the
/// clamp; the getter postfix computes the audio rate below 75. At or above 75 the game's code runs untouched.
/// </summary>
internal static class SpeedPatches
{
    static bool _loggedHook, _loggedRoom;

    public static bool Apply(Harmony h)
    {
        try
        {
            var set = AccessTools.Method(typeof(SongPlayer), nameof(SongPlayer.SetSpeedPercentage), new[] { typeof(int) });
            var real = AccessTools.PropertyGetter(typeof(SongPlayer), "RealSongSpeed");
            if (set == null || real == null) { Plugin.L.LogError($"SongPlayer hook targets missing (SetSpeedPercentage={set != null}, RealSongSpeed={real != null})"); return false; }
            h.Patch(real, postfix: new HarmonyMethod(typeof(SpeedPatches), nameof(RealSpeedPostfix)));
            h.Patch(set, prefix: new HarmonyMethod(typeof(SpeedPatches), nameof(SetSpeedPrefix)));
            return true;
        }
        catch (Exception e) { Plugin.L.LogError("SongPlayer hooks failed: " + e.Message); return false; }
    }

    /// <summary>Why the extended range is not available right now (null = it is).</summary>
    internal static string BlockReason()
    {
        if (!Plugin.Extended || !Guards.Ready) return "offline gate not installed";
        try
        {
            var social = RebirthClient.Common.GlobalVariables.Social;
            if (social != null && social.IsInRoom) return "in an online room";
            if (RebirthClient.Common.GlobalVariables.Tour != null) return "in the game's tour mode";
        }
        catch (Exception e) { return "online state unknown (" + e.Message + ")"; }   // fail closed
        return null;
    }

    static bool SetSpeedPrefix(SongPlayer __instance, int speedPercent)
    {
        if (speedPercent >= Plugin.GameMin) return true;   // the game's own range: untouched
        int current = 0;
        try
        {
            var reason = BlockReason();
            if (reason != null)
            {
                if (!_loggedRoom || reason != "in an online room")
                    Plugin.L.LogInfo($"Song speed {speedPercent}% requested {reason}: clamped to the game's minimum {Plugin.GameMin}%.");
                if (reason == "in an online room") _loggedRoom = true;
                return true;   // the original clamps to 75
            }
            current = __instance.SongSpeedPercentage;
            int target = SpeedRules.SnapBelowMin(speedPercent, current, Plugin.MinSpeedCfg.Value, Plugin.GameMin, Plugin.Step);
            if (target >= Plugin.GameMin) return true;

            // Gate first: from here on this song is offline, whatever happens next.
            Session.MarkSlow(target);
            PitchFix.CacheCoreSystem();

            // The original body, without the clamp: field, audio rate (under the same lock the sync thread uses),
            // re-anchor input time at the new rate, refresh times.
            __instance.SongSpeedPercentage = target;
            var audio = __instance._audio;
            if (audio == null) throw new InvalidOperationException("song audio missing");
            float rate = (float)SpeedRules.RealSpeed(target, __instance._syncSpeedAdjustmentPercent);
            Il2CppSystem.Threading.Monitor.Enter(audio);
            try { audio.SetSpeed(rate); }
            finally { Il2CppSystem.Threading.Monitor.Exit(audio); }
            __instance.SetRelativeInputTime(__instance.InputTime);
            __instance.UpdateTimes();
            if (!_loggedHook) { _loggedHook = true; Plugin.L.LogInfo("SongPlayer speed hook active."); }
            Plugin.L.LogInfo($"Song speed set to {target}% (requested {speedPercent}%, was {current}%), audio rate {rate:0.###}.");
            return false;
        }
        catch (Exception e)
        {
            // Let the original run: it clamps to 75 and puts every field back in a consistent state.
            // Session.Slow stays set if it was (fail closed for this song).
            Plugin.L.LogError($"Slow speed {speedPercent}% failed, using the game's minimum: {e.Message}");
            return true;
        }
    }

    static void RealSpeedPostfix(SongPlayer __instance, ref double __result)
    {
        try
        {
            int p = __instance.SongSpeedPercentage;
            if (p >= Plugin.GameMin || p <= 0) return;
            __result = SpeedRules.RealSpeed(p, __instance._syncSpeedAdjustmentPercent);
        }
        catch { /* keep the game's value */ }
    }
}
