using System;
using BackstagePass.SlowPractice.Model;
using HarmonyLib;
using ModifierPanelMenu = RebirthClient.Common.Menu.PlayerPanels.ModifierPanelMenu;

namespace BackstagePass.SlowPractice.Game;

/// <summary>
/// The pre-song speed control is the <c>_songSpeedSlider</c> (a SliderField, values as fractions 0.75..1.25, shown as
/// percentages) of each player's ModifierPanelMenu. The game hides it in online rooms. Its range comes from the prefab;
/// nothing clamps the chosen value until the song starts (SongPlayer.SetSpeedPercentage, see SpeedPatches).
///  - InitializeWithSongSpeed / OnRefresh (postfix): lower the slider's minimum to MinSpeed when allowed, put the
///    game's minimum back when not (online room, tour, gate missing).
///  - OnSongSpeedChanged (prefix): below the minimum, snap the value onto the step grid (doubles like 0.6499 would
///    otherwise become 64 %).
///  - Update (postfix): while the value is below the game's minimum, the value text reads "40% (offline)".
/// The in-song practice faster/slower buttons need nothing here: they go through SongPlayer.
/// </summary>
internal static class MenuPatches
{
    const string Suffix = " (offline)";
    static bool _loggedRange, _broken;

    public static void Apply(Harmony h)
    {
        try
        {
            var t = typeof(ModifierPanelMenu);
            Patch(h, AccessTools.Method(t, nameof(ModifierPanelMenu.InitializeWithSongSpeed)), null, nameof(RefreshPostfix));
            Patch(h, AccessTools.Method(t, "OnRefresh"), null, nameof(RefreshPostfix));
            Patch(h, AccessTools.Method(t, nameof(ModifierPanelMenu.OnSongSpeedChanged), new[] { typeof(double) }), nameof(SpeedChangedPrefix), null);
            Patch(h, AccessTools.Method(t, "Update"), null, nameof(UpdatePostfix));
        }
        catch (Exception e) { Plugin.L.LogWarning("Speed slider hooks failed (in-song practice speeds still work): " + e.Message); }
    }

    static void Patch(Harmony h, System.Reflection.MethodInfo m, string prefix, string postfix)
    {
        if (m == null) { Plugin.L.LogWarning("ModifierPanelMenu hook target missing; the speed slider keeps the game's range"); return; }
        h.Patch(m, prefix: prefix == null ? null : new HarmonyMethod(typeof(MenuPatches), prefix),
                   postfix: postfix == null ? null : new HarmonyMethod(typeof(MenuPatches), postfix));
    }

    static void RefreshPostfix(ModifierPanelMenu __instance)
    {
        if (_broken) return;
        try
        {
            if (!__instance._showSongSpeed) return;
            var slider = __instance._songSpeedSlider;
            if (slider == null) return;
            if (!_loggedRange)
            {
                _loggedRange = true;
                Plugin.L.LogInfo($"Speed slider: game range {slider.MinValue * 100:0}-{slider.MaxValue * 100:0}% in steps of {slider.StepSize * 100:0.##}%; extended down to {Plugin.MinSpeed}% when offline.");
            }
            string reason = SpeedPatches.BlockReason();
            double want = reason == null ? Plugin.MinSpeed / 100.0 : Plugin.GameMin / 100.0;
            if (Math.Abs(slider.MinValue - want) > 1e-6)
            {
                // The setter re-applies the value (clamped) and notifies, so a slow value becomes the game's minimum when not allowed.
                slider.MinValue = want;
                if (reason != null) Plugin.L.LogInfo($"Speed slider back to the game's {Plugin.GameMin}% minimum ({reason}).");
            }
        }
        catch (Exception e) { _broken = true; Plugin.L.LogWarning("Speed slider range: " + e.Message); }
    }

    static void SpeedChangedPrefix(ref double value)
    {
        try
        {
            if (value * 100.0 >= Plugin.GameMin - 0.5) return;
            if (SpeedPatches.BlockReason() != null) { value = Plugin.GameMin / 100.0; return; }
            int pct = SpeedRules.SliderToPercent(value, Plugin.MinSpeedCfg.Value, Plugin.GameMin, Plugin.Step);
            value = SpeedRules.PercentToSlider(pct);
        }
        catch { }
    }

    static void UpdatePostfix(ModifierPanelMenu __instance)
    {
        if (_broken) return;
        try
        {
            if (!__instance._showSongSpeed) return;
            var slider = __instance._songSpeedSlider;
            if (slider == null || slider.Value * 100.0 >= Plugin.GameMin - 0.5) return;
            var text = slider._valueText;
            if (text == null) return;
            string s = text.text;
            if (s != null && !s.EndsWith(Suffix)) text.text = s + Suffix;
        }
        catch (Exception e) { _broken = true; Plugin.L.LogWarning("Speed slider label: " + e.Message); }
    }
}
