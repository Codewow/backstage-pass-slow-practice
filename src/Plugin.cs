using System;
using BackstagePass.SlowPractice.Model;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace BackstagePass.SlowPractice;

[BepInPlugin(Guid, "Backstage Pass Slow Practice", Version)]
[BepInDependency("local.backstagepass.modmanager", BepInDependency.DependencyFlags.SoftDependency)]
public class Plugin : BasePlugin
{
    public const string Guid = "local.backstagepass.slowpractice";
    public const string Version = "0.1.0";
    internal static ManualLogSource L;

    internal static ConfigEntry<int> MinSpeedCfg;
    internal static ConfigEntry<int> StepCfg;
    internal static ConfigEntry<bool> PitchCorrection;
    internal static ConfigEntry<int> MaxPitchStages;
    internal static ConfigEntry<bool> ShowToasts;

    /// <summary>The game's own minimum song speed (SongPlayer.MIN_SONG_SPEED, 75).</summary>
    internal static readonly int GameMin = ReadGameMin();

    static int ReadGameMin()
    {
        try
        {
            int v = RebirthClient.Common.Playback.SongPlayer.MIN_SONG_SPEED;
            if (v >= 20 && v <= 100) return v;
        }
        catch { }
        return 75;
    }

    /// <summary>True once the offline gate is installed and the extended range may be offered.</summary>
    internal static bool Extended;

    internal static int Step => Math.Max(1, StepCfg.Value);
    internal static int MinSpeed => SpeedRules.EffectiveMin(MinSpeedCfg.Value, GameMin, Step);

    public override void Load()
    {
        L = Log;
        var enabled = Config.Bind("General", "Enabled", true, "Set to false to disable Slow Practice (the game's own 75-125 % range only).").Value;
        MinSpeedCfg = Config.Bind("General", "MinSpeed", 10, new ConfigDescription(
            "Lowest song speed in percent offered below the game's own minimum. Songs below the game's minimum are offline practice: no scores, leaderboards, replays, stats, progress or achievements.",
            new AcceptableValueRange<int>(SpeedRules.AbsoluteMin, GameMin)));
        StepCfg = Config.Bind("General", "Step", 5, new ConfigDescription(
            "Speed step in percent below the game's minimum (the game itself uses 5). Keep it a multiple of 5 so the game's speed slider lands on it.",
            new AcceptableValueRange<int>(1, 25)));
        PitchCorrection = Config.Bind("Audio", "PitchCorrection", true,
            "Below 50 % the game's own pitch correction runs out and the music would drop in pitch. Add extra FMOD pitch-shift stages to keep the original pitch (sounds more 'phasey' the slower it gets). false = keep the game's audio chain untouched (pitch drops below 50 %).");
        MaxPitchStages = Config.Bind("Audio", "MaxPitchStages", 3, new ConfigDescription(
            "Most extra pitch-shift stages (each up to one octave). 3 covers 10 %. Each stage adds a little audio latency.",
            new AcceptableValueRange<int>(1, 4)));
        ShowToasts = Config.Bind("UI", "ShowToasts", true, "Show a short on-screen note when a slow (offline practice) song starts.");
        if (!enabled) { L.LogInfo("Disabled in config."); return; }

        try
        {
            var harmony = new Harmony(Guid);
            // 1. Safety first: the offline gate. Without it the extended range stays off.
            Game.Guards.Apply(harmony);
            if (!Game.Guards.Ready)
            {
                L.LogError("Offline gate incomplete (" + string.Join(", ", Game.Guards.Missing) + ") - slow speeds are DISABLED; the game's own 75-125 % range is unchanged.");
                return;
            }
            // 2. Speed hooks (SongPlayer). Without them nothing can be slower than the game allows anyway.
            if (!Game.SpeedPatches.Apply(harmony))
            {
                L.LogError("Song speed hooks missing - slow speeds are DISABLED.");
                return;
            }
            Extended = true;
            // 3. Optional parts.
            Game.MenuPatches.Apply(harmony);
            Game.PitchFix.Apply(harmony);

            ClassInjector.RegisterTypeInIl2Cpp<UI.Driver>();
            var go = new GameObject("BackstagePass.SlowPractice");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<UI.Driver>();
            Game.ModHubBridge.TryRegister();
            L.LogInfo($"Slow Practice ready: song speeds down to {MinSpeed}% (step {Step}%), below {GameMin}% OFFLINE ONLY.");
        }
        catch (Exception e)
        {
            Extended = false;
            L.LogError("Slow Practice failed to start (slow speeds disabled): " + e);
        }
    }
}
