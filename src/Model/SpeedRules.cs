using System;

namespace BackstagePass.SlowPractice.Model;

/// <summary>
/// Pure speed arithmetic (no game references, unit-tested in tests/SpeedTests).
/// Speeds are whole percentages like the game's own (<c>SongPlayer.SongSpeedPercentage</c>).
/// Everything here is only used for speeds BELOW the game's minimum; at or above it the game's code runs unchanged.
/// </summary>
public static class SpeedRules
{
    /// <summary>Lowest speed this mod ever allows, whatever the config says.</summary>
    public const int AbsoluteMin = 10;

    /// <summary>
    /// The lowest usable speed: the configured minimum, kept within [<see cref="AbsoluteMin"/>, gameMin] and rounded UP onto
    /// the step grid that runs down from the game's minimum (75, 70, 65, ... for step 5).
    /// </summary>
    public static int EffectiveMin(int configuredMin, int gameMin, int step)
    {
        step = Math.Max(1, step);
        int min = Math.Clamp(configuredMin, AbsoluteMin, gameMin);
        int k = (gameMin - min) / step;               // whole steps below the game's minimum
        return gameMin - k * step;
    }

    /// <summary>True when <paramref name="percent"/> lies on the step grid below the game's minimum.</summary>
    public static bool OnGrid(int percent, int gameMin, int step) => step <= 1 || (gameMin - percent) % step == 0;

    /// <summary>
    /// The speed to use for a request below the game's minimum. Values on the step grid are kept; off-grid values move
    /// one way: down when the player went down (<paramref name="requested"/> &lt; <paramref name="current"/>), up otherwise.
    /// The result is within [EffectiveMin, gameMin].
    /// </summary>
    public static int SnapBelowMin(int requested, int current, int configuredMin, int gameMin, int step)
    {
        step = Math.Max(1, step);
        int min = EffectiveMin(configuredMin, gameMin, step);
        if (requested >= gameMin) return gameMin;
        if (requested <= min) return min;
        if (OnGrid(requested, gameMin, step)) return requested;
        double k = (gameMin - requested) / (double)step;
        int steps = requested < current ? (int)Math.Ceiling(k) : (int)Math.Floor(k);
        return Math.Clamp(gameMin - steps * step, min, gameMin);
    }

    /// <summary>
    /// A slider value (fraction, e.g. 0.6499999) to an exact percentage on the grid (nearest step). Slider values are
    /// doubles and the game truncates value*100 to an int, so 0.65 can otherwise arrive as 64.
    /// </summary>
    public static int SliderToPercent(double value, int configuredMin, int gameMin, int step)
    {
        step = Math.Max(1, step);
        double pct = value * 100.0;
        if (pct >= gameMin - 0.5) return (int)Math.Round(pct);
        int min = EffectiveMin(configuredMin, gameMin, step);
        int steps = (int)Math.Round((gameMin - pct) / step);
        return Math.Clamp(gameMin - steps * step, min, gameMin);
    }

    /// <summary>A percentage as the slider value that the game turns back into exactly that percentage.</summary>
    public static double PercentToSlider(int percent) => (percent + 0.0001) / 100.0;

    /// <summary>
    /// Audio rate for a speed below the game's minimum. The game adds its sync correction (whole percentage points) to the
    /// speed and clamps the sum to 50..150 %; below its minimum we scale the correction instead, so it stays the same
    /// fraction of the playback rate as at normal speed (2 points at 100 % = 2 %, so 2 % of 10 % here).
    /// </summary>
    public static double RealSpeed(int percent, int syncAdjustPercent)
    {
        double s = percent / 100.0 * (1.0 + syncAdjustPercent / 100.0);
        return Math.Max(0.01, s);
    }

    /// <summary>
    /// Extra pitch correction needed at <paramref name="speed"/> (1 = normal). The game slows audio by resampling (the
    /// event's pitch, which also lowers the pitch) and raises the pitch back with its own pitch-shift parameter = 1/speed;
    /// that parameter stops at <paramref name="gameMaxCorrection"/> (x2 = one octave, enough for its 50 % floor). Below
    /// that we add our own pitch-shift stages (each limited to x2 by FMOD) for the rest.
    /// Returns the number of stages (0 = none needed) and each stage's pitch.
    /// </summary>
    public static (int Stages, float PerStage, double Missing) PitchStages(double speed, double gameMaxCorrection, int maxStages)
    {
        if (speed <= 0) speed = 0.01;
        double need = 1.0 / speed;
        double covered = Math.Min(need, Math.Max(1.0, gameMaxCorrection));
        double extra = need / covered;
        if (extra < 1.02 || maxStages <= 0) return (0, 1f, 1.0);
        int n = (int)Math.Ceiling(Math.Log(extra, 2) - 1e-6);
        n = Math.Clamp(n, 1, maxStages);
        double per = Math.Min(2.0, Math.Pow(extra, 1.0 / n));
        double missing = extra / Math.Pow(per, n);   // > 1 when maxStages could not cover it all (pitch stays that much low)
        return (n, (float)per, missing);
    }

    /// <summary>"40%".</summary>
    public static string Label(int percent) => percent + "%";
}
