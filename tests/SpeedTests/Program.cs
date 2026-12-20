using System;
using BackstagePass.SlowPractice.Model;

int failures = 0, checks = 0;
void Check(bool ok, string what)
{
    checks++;
    if (!ok) { failures++; Console.WriteLine("FAIL: " + what); }
}
const int G = 75;

// Effective minimum: clamped to [10, 75] and on the 5-grid below 75.
Check(SpeedRules.EffectiveMin(10, G, 5) == 10, "min 10");
Check(SpeedRules.EffectiveMin(12, G, 5) == 15, "min 12 rounds up to 15");
Check(SpeedRules.EffectiveMin(1, G, 5) == 10, "min below 10 -> 10");
Check(SpeedRules.EffectiveMin(90, G, 5) == 75, "min above game min -> 75");
Check(SpeedRules.EffectiveMin(10, G, 10) == 15, "step 10 grid: 75,65,...,15");

// Snapping requests below the minimum.
Check(SpeedRules.SnapBelowMin(70, 75, 10, G, 5) == 70, "practice -5 from 75");
Check(SpeedRules.SnapBelowMin(10, 15, 10, G, 5) == 10, "down to 10");
Check(SpeedRules.SnapBelowMin(5, 10, 10, G, 5) == 10, "never below 10");
Check(SpeedRules.SnapBelowMin(64, 100, 10, G, 5) == 60, "off-grid going down rounds down");
Check(SpeedRules.SnapBelowMin(64, 10, 10, G, 5) == 65, "off-grid going up rounds up");
Check(SpeedRules.SnapBelowMin(20, 100, 25, G, 5) == 25, "configured min 25");
for (int p = 10; p < 75; p += 5) Check(SpeedRules.SnapBelowMin(p, 100, 10, G, 5) == p, "grid value kept " + p);

// Slider fractions -> exact grid percentages, and back.
for (int p = 10; p < 75; p += 5)
{
    double accumulated = 1.25;
    while (accumulated * 100 > p + 0.5) accumulated -= 0.05;   // float drift like repeated stepping
    Check(SpeedRules.SliderToPercent(accumulated, 10, G, 5) == p, $"slider {accumulated:R} -> {p}");
    Check((int)(SpeedRules.PercentToSlider(p) * 100) == p, "percent->slider->(int)*100 round trip " + p);
}
Check(SpeedRules.SliderToPercent(0.80, 10, G, 5) == 80, "game range untouched");
Check(SpeedRules.SliderToPercent(0.05, 10, G, 5) == 10, "slider below min clamps");

// Audio rate: proportional sync correction.
Check(Math.Abs(SpeedRules.RealSpeed(10, 0) - 0.10) < 1e-9, "rate 10%");
Check(Math.Abs(SpeedRules.RealSpeed(50, 2) - 0.51) < 1e-9, "rate 50% +2 -> 51%");
Check(SpeedRules.RealSpeed(10, -200) >= 0.01, "rate never 0");

// Pitch stages (game covers x2).
var a = SpeedRules.PitchStages(0.60, 2.0, 3); Check(a.Stages == 0, "60%: game covers it");
var b = SpeedRules.PitchStages(0.50, 2.0, 3); Check(b.Stages == 0, "50%: game covers it");
var c = SpeedRules.PitchStages(0.25, 2.0, 3); Check(c.Stages == 1 && Math.Abs(c.PerStage - 2f) < 1e-4, "25%: one x2 stage");
var d = SpeedRules.PitchStages(0.40, 2.0, 3); Check(d.Stages == 1 && Math.Abs(d.PerStage - 1.25f) < 1e-4, "40%: one x1.25 stage");
var e = SpeedRules.PitchStages(0.10, 2.0, 3); Check(e.Stages == 3 && Math.Abs(Math.Pow(e.PerStage, 3) - 5) < 1e-3 && e.Missing < 1.001, "10%: three stages, total x5");
var f = SpeedRules.PitchStages(0.10, 2.0, 1); Check(f.Stages == 1 && f.PerStage == 2f && Math.Abs(f.Missing - 2.5) < 1e-6, "10% with 1 stage: x2.5 still missing");
var g = SpeedRules.PitchStages(0.10, 1.0, 4); Check(g.Stages == 4 && Math.Abs(Math.Pow(g.PerStage, 4) - 10) < 1e-3, "no game correction: x10 over 4 stages");

// Online policy.
Check(!OnlinePolicy.ShouldBlock("https://x/api/player/stats/1", false, true), "normal speed: nothing blocked");
Check(OnlinePolicy.ShouldBlock("https://x/api/player/friends/list", true, true), "slow gameplay: everything blocked");
Check(OnlinePolicy.ShouldBlock(null, true, false), "slow, unknown uri: blocked");
Check(!OnlinePolicy.ShouldBlock("https://x/api/player/friends/list", true, false), "after slow song: social allowed");
foreach (var p in new[] { "/api/player/room/track_stream", "/api/player/replay/abc", "/api/player/stats/1", "/api/player/leaderboards/s/g/d?id=1", "/api/player/analytics/gameplay" })
    Check(OnlinePolicy.ShouldBlock("https://x" + p, true, false), "after slow song: result path blocked " + p);

Console.WriteLine($"{checks - failures}/{checks} checks passed");
return failures == 0 ? 0 : 1;
