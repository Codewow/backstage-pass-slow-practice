using System;
using System.Linq;
using System.Reflection;

namespace BackstagePass.SlowPractice.Game;

/// <summary>
/// Optional registration with the Backstage Pass mod hub (no compile-time reference). Selecting the entry shows a short
/// info toast. Retried from the driver's Update for a while in case the manager loads later.
/// </summary>
internal static class ModHubBridge
{
    static bool _done;
    static int _tries;
    static float _next;

    public static void TryRegisterThrottled()
    {
        if (_done || UnityEngine.Time.unscaledTime < _next) return;
        _next = UnityEngine.Time.unscaledTime + 2f;
        TryRegister();
    }

    public static void TryRegister()
    {
        if (_done || _tries >= 20) return;
        _tries++;
        try
        {
            var hub = Type.GetType("BackstagePass.ModManager.ModHub, BackstagePass.ModManager", false);
            if (hub == null) return;
            var reg = hub.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(m => m.Name == "Register" && m.GetParameters().Select(p => p.ParameterType)
                    .SequenceEqual(new[] { typeof(string), typeof(string), typeof(string), typeof(Action), typeof(Func<bool>) }));
            if (reg == null) { _done = true; Plugin.L.LogWarning("Mod hub found but Register(id, title, description, open, isAvailable) is missing"); return; }
            reg.Invoke(null, new object[]
            {
                "backstagepass.slowpractice",
                "Slow Practice",
                $"Song speeds down to {Plugin.MinSpeed}% in the speed setting before a song and in practice mode. Below {Plugin.GameMin}% songs are offline practice.",
                (Action)(() => UI.Driver.Toast($"Slow Practice: pick {Plugin.MinSpeed}-{Plugin.GameMin - Plugin.Step}% in the song speed setting. Offline practice only: no scores, stats or progress.")),
                (Func<bool>)(() => true),
            });
            _done = true;
            Plugin.L.LogInfo("Registered with the mod hub");
        }
        catch (Exception e) { _done = true; Plugin.L.LogWarning("Mod hub registration failed: " + e.Message); }
    }
}
