using System;
using System.Collections.Generic;
using System.Threading;
using BackstagePass.SlowPractice.Model;
using HarmonyLib;
using SongAudio = RebirthClient.Common.Audio.SongAudio;

namespace BackstagePass.SlowPractice.Game;

/// <summary>
/// Keeps the music at its original pitch below 50 %.
///
/// How the game changes speed (SongAudio.SetSpeed): it sets the song event's pitch to the speed (plain resampling:
/// slower AND lower) and sets the event's pitch-shift parameters (LeadPitch/BassPitch/RhythmPitch/OthersPitch) to
/// 1/speed (times the whammy bend), which shifts the pitch back up. Those parameters stop at their maximum (read at
/// runtime; x2 = one octave, the reason for the game's own 50 % audio floor). Below that, this adds the missing
/// correction as extra FMOD pitch-shift DSPs (each up to x2) at the head of the song event's channel group, and removes
/// them again when the speed comes back up or the song audio is disposed.
///
/// Thread rules: SetSpeed also runs on the game's audio-sync thread. There only the pitch of existing stages is updated
/// (FMOD's API is thread-safe); creating/removing stages happens on the main thread (<see cref="Tick"/>).
/// </summary>
internal static class PitchFix
{
    sealed class Entry
    {
        public IntPtr Event;
        public IntPtr Group;
        public readonly List<IntPtr> Dsps = new();
        public double Speed = 1;
        public bool Dirty;
        public int GroupTries;
        public int LoggedStages = -1;
    }

    static readonly object Lock = new();
    static readonly Dictionary<IntPtr, Entry> Entries = new();
    static IntPtr _core;
    static double _gameMax = -1;      // the game's pitch-parameter maximum (x correction), -1 = not read yet
    static int _mainThread = -1;
    static bool _broken;

    public static void Apply(Harmony h)
    {
        if (!Plugin.PitchCorrection.Value) { Plugin.L.LogInfo("Pitch correction off in config: below 50 % the music drops in pitch."); return; }
        try
        {
            var set = AccessTools.Method(typeof(SongAudio), nameof(SongAudio.SetSpeed), new[] { typeof(float) });
            var dispose = AccessTools.Method(typeof(SongAudio), "_Dispose", new[] { typeof(bool) });
            if (set == null) { Plugin.L.LogWarning("SongAudio.SetSpeed not found: no extra pitch correction below 50 %."); _broken = true; return; }
            h.Patch(set, postfix: new HarmonyMethod(typeof(PitchFix), nameof(SetSpeedPostfix)));
            if (dispose != null) h.Patch(dispose, prefix: new HarmonyMethod(typeof(PitchFix), nameof(DisposePrefix)));
            else Plugin.L.LogWarning("SongAudio._Dispose not found: extra pitch stages are released with the song event only.");
        }
        catch (Exception e) { _broken = true; Plugin.L.LogWarning("Pitch correction hooks failed (pitch drops below 50 %): " + e.Message); }
    }

    /// <summary>Main thread: remember the thread and FMOD's core system (RuntimeManager must not be touched elsewhere).</summary>
    public static void CacheCoreSystem()
    {
        _mainThread = Environment.CurrentManagedThreadId;
        if (_core != IntPtr.Zero) return;
        try { _core = FMODUnity.RuntimeManager.CoreSystem.handle; }
        catch (Exception e) { Plugin.L.LogWarning("FMOD core system not available: " + e.Message); }
    }

    static bool OnMainThread => _mainThread != -1 && Environment.CurrentManagedThreadId == _mainThread;

    static void SetSpeedPostfix(SongAudio __instance, float speed)
    {
        if (_broken) return;
        try
        {
            // Fast path: normal speeds and nothing of ours on this event (the menus and the game's own range).
            if (Entries.Count == 0 && (speed >= 0.74f || !Session.Slow)) return;
            IntPtr ev = __instance._eventInstance.handle;
            if (ev == IntPtr.Zero) return;
            lock (Lock)
            {
                if (!Entries.TryGetValue(ev, out var e))
                {
                    if (speed >= 0.74f) return;
                    e = new Entry { Event = ev };
                    Entries[ev] = e;
                }
                e.Speed = speed;
                var (stages, per, _) = SpeedRules.PitchStages(speed, GameMax(ev), Plugin.MaxPitchStages.Value);
                if (stages == e.Dsps.Count && e.Group != IntPtr.Zero)
                {
                    foreach (var d in e.Dsps) Fmod.DspSetFloat(d, Fmod.PITCHSHIFT_PITCH, per);
                    return;
                }
                e.Dirty = true;
                if (OnMainThread) Update(e);
            }
        }
        catch (Exception ex) { Fail("SetSpeed", ex); }
    }

    static void DisposePrefix(SongAudio __instance)
    {
        try
        {
            if (Entries.Count == 0) return;
            IntPtr ev = __instance._eventInstance.handle;
            lock (Lock)
            {
                if (!Entries.TryGetValue(ev, out var e)) return;
                Entries.Remove(ev);
                RemoveAll(e);
            }
        }
        catch (Exception ex) { Plugin.L.LogWarning("Pitch stages cleanup: " + ex.Message); }
    }

    /// <summary>Main thread, every frame: build/resize pending stages.</summary>
    public static void Tick()
    {
        if (_broken || Entries.Count == 0) return;
        if (_mainThread == -1) _mainThread = Environment.CurrentManagedThreadId;
        try
        {
            lock (Lock)
            {
                List<IntPtr> dead = null;
                foreach (var e in Entries.Values)
                {
                    if (e.Dirty) Update(e);
                    if (!e.Dirty && e.Dsps.Count == 0 && e.Speed >= 0.74) (dead ??= new()).Add(e.Event);
                    if (e.GroupTries > 300) (dead ??= new()).Add(e.Event);
                }
                if (dead != null) foreach (var d in dead) { if (Entries.Remove(d, out var e)) RemoveAll(e); }
            }
        }
        catch (Exception ex) { Fail("Tick", ex); }
    }

    static double GameMax(IntPtr ev)
    {
        if (_gameMax > 0) return _gameMax;
        double max = 2.0;
        string source = "assumed";
        try
        {
            if (Fmod.EventGetDescription(ev, out var desc) == Fmod.OK && desc != IntPtr.Zero
                && Fmod.DescGetParameterByName(desc, "OthersPitch", out var p) == Fmod.OK && p.Maximum >= 1f)
            {
                max = p.Maximum;
                source = $"song event parameter OthersPitch, range {p.Minimum:0.###}..{p.Maximum:0.###}";
            }
        }
        catch (Exception e) { source = "assumed (" + e.Message + ")"; }
        _gameMax = max;
        Plugin.L.LogInfo($"Game pitch correction reaches x{max:0.###} ({source}): the game keeps the pitch down to {100.0 / max:0}% speed; below that Slow Practice adds pitch-shift stages.");
        return max;
    }

    // Under Lock, main thread.
    static void Update(Entry e)
    {
        var (stages, per, missing) = SpeedRules.PitchStages(e.Speed, GameMax(e.Event), Plugin.MaxPitchStages.Value);
        if (stages > 0 && e.Group == IntPtr.Zero)
        {
            if (_core == IntPtr.Zero) CacheCoreSystem();
            int r = Fmod.EventGetChannelGroup(e.Event, out var g);
            if (r != Fmod.OK || g == IntPtr.Zero) { e.GroupTries++; return; }   // event not created yet: retry next frame
            e.Group = g;
        }
        while (e.Dsps.Count > stages)
        {
            var d = e.Dsps[^1];
            e.Dsps.RemoveAt(e.Dsps.Count - 1);
            if (e.Group != IntPtr.Zero) Fmod.GroupRemoveDsp(e.Group, d);
            Fmod.DspRelease(d);
        }
        while (e.Dsps.Count < stages)
        {
            if (_core == IntPtr.Zero) throw new InvalidOperationException("FMOD core system unknown");
            int r = Fmod.CreateDspByType(_core, Fmod.DSP_TYPE_PITCHSHIFT, out var d);
            if (r != Fmod.OK || d == IntPtr.Zero) throw new InvalidOperationException($"createDSPByType: FMOD error {r}");
            r = Fmod.GroupAddDsp(e.Group, Fmod.CHANNELCONTROL_DSP_HEAD, d);
            if (r != Fmod.OK) { Fmod.DspRelease(d); throw new InvalidOperationException($"addDSP: FMOD error {r}"); }
            e.Dsps.Add(d);
        }
        foreach (var d in e.Dsps) Fmod.DspSetFloat(d, Fmod.PITCHSHIFT_PITCH, per);
        e.Dirty = false;
        if (e.LoggedStages != stages)
        {
            int before = e.LoggedStages;
            e.LoggedStages = stages;
            if (stages == 0) { if (before > 0) Plugin.L.LogInfo($"Pitch correction: speed {e.Speed * 100:0}% needs no extra stages (removed)."); }
            else Plugin.L.LogInfo($"Pitch correction: speed {e.Speed * 100:0}% -> {stages} extra pitch-shift stage(s) of x{per:0.###}"
                + (missing > 1.01 ? $" (MaxPitchStages reached: still x{missing:0.##} low)" : "") + ".");
        }
    }

    static void RemoveAll(Entry e)
    {
        foreach (var d in e.Dsps)
        {
            if (e.Group != IntPtr.Zero) Fmod.GroupRemoveDsp(e.Group, d);
            Fmod.DspRelease(d);
        }
        e.Dsps.Clear();
    }

    static void Fail(string where, Exception ex)
    {
        _broken = true;
        Plugin.L.LogError($"Pitch correction disabled ({where}: {ex.Message}); slow songs play with the game's correction only (pitch drops below 50 %).");
        try { lock (Lock) { foreach (var e in Entries.Values) RemoveAll(e); Entries.Clear(); } } catch { }
    }
}
