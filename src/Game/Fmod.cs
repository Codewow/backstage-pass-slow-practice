using System;
using System.Runtime.InteropServices;
using System.Text;

namespace BackstagePass.SlowPractice.Game;

/// <summary>
/// Direct bindings to the game's FMOD library (fmodstudio, exported with the FMOD_ prefix; every entry point used here is
/// in its export table). Handles are raw pointers; FMOD validates them, so a stale handle only returns an error.
/// </summary>
internal static class Fmod
{
    const string Lib = "fmodstudio";
    public const int OK = 0;
    public const int DSP_TYPE_PITCHSHIFT = 13;
    public const int PITCHSHIFT_PITCH = 0;     // float, 0.5 .. 2.0
    public const int CHANNELCONTROL_DSP_HEAD = -1;

    [StructLayout(LayoutKind.Sequential)]
    public struct ParameterDescription
    {
        public IntPtr Name;
        public uint Id1, Id2;
        public float Minimum, Maximum, DefaultValue;
        public int Type;
        public uint Flags;
        public Guid Guid;
    }

    [DllImport(Lib, EntryPoint = "FMOD_Studio_EventInstance_GetChannelGroup")] public static extern int EventGetChannelGroup(IntPtr eventInstance, out IntPtr group);
    [DllImport(Lib, EntryPoint = "FMOD_Studio_EventInstance_GetDescription")] public static extern int EventGetDescription(IntPtr eventInstance, out IntPtr description);
    [DllImport(Lib, EntryPoint = "FMOD_Studio_EventDescription_GetParameterDescriptionByName")]
    static extern int DescGetParameterByNameRaw(IntPtr description, byte[] nameUtf8, out ParameterDescription parameter);
    [DllImport(Lib, EntryPoint = "FMOD_System_CreateDSPByType")] public static extern int CreateDspByType(IntPtr system, int type, out IntPtr dsp);
    [DllImport(Lib, EntryPoint = "FMOD_DSP_SetParameterFloat")] public static extern int DspSetFloat(IntPtr dsp, int index, float value);
    [DllImport(Lib, EntryPoint = "FMOD_DSP_Release")] public static extern int DspRelease(IntPtr dsp);
    [DllImport(Lib, EntryPoint = "FMOD_ChannelGroup_AddDSP")] public static extern int GroupAddDsp(IntPtr group, int index, IntPtr dsp);
    [DllImport(Lib, EntryPoint = "FMOD_ChannelGroup_RemoveDSP")] public static extern int GroupRemoveDsp(IntPtr group, IntPtr dsp);

    public static int DescGetParameterByName(IntPtr description, string name, out ParameterDescription parameter)
    {
        var bytes = Encoding.UTF8.GetBytes(name + "\0");
        return DescGetParameterByNameRaw(description, bytes, out parameter);
    }
}
