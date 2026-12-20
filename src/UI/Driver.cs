using System;
using BackstagePass.SlowPractice.Game;
using UnityEngine;

namespace BackstagePass.SlowPractice.UI;

/// <summary>Per-frame driver: mod hub retry, pending pitch stages, and a small IMGUI toast.</summary>
public class Driver : MonoBehaviour
{
    public Driver(IntPtr ptr) : base(ptr) { }

    static volatile string _pending;
    static string _toast;
    static float _until;
    static bool _failed;

    /// <summary>Show a short note (any thread; drawn from the next frame for a few seconds).</summary>
    internal static void Toast(string text)
    {
        if (Plugin.ShowToasts == null || Plugin.ShowToasts.Value) _pending = text;
    }

    void Update()
    {
        if (_failed) return;
        try
        {
            ModHubBridge.TryRegisterThrottled();
            PitchFix.Tick();
            var p = _pending;
            if (p != null) { _pending = null; _toast = p; _until = Time.unscaledTime + 6f; }
        }
        catch (Exception e) { _failed = true; Plugin.L.LogError("Driver.Update: " + e); }
    }

    void OnGUI()
    {
        if (_failed || _toast == null) return;
        try
        {
            if (Time.unscaledTime > _until) { _toast = null; return; }
            float s = Mathf.Max(0.5f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = 760f, h = 44f;
            float x = (Screen.width / s - w) / 2f, y = 24f;
            GUI.Box(new Rect(x, y, w, h), "");
            GUI.Box(new Rect(x, y, w, h), "");
            GUI.Label(new Rect(x + 14, y + 12, w - 28, h - 16), _toast);
            GUI.matrix = Matrix4x4.identity;
        }
        catch (Exception e) { _failed = true; Plugin.L.LogError("Driver.OnGUI: " + e); }
    }
}
