using System.Runtime.InteropServices;
namespace HeadsetStudio;

// Minimal Windows Core Audio interop. Method order must match the COM vtables.
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
}
[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDeviceCollection { void GetCount(out uint n); void Item(uint i, out IMMDevice device); }

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IMMDevice
{
    void Activate(ref Guid iid, int clsCtx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    void OpenPropertyStore(int access, out IPropertyStore store);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}
[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionManager2 { void A(); void B(); void GetSessionEnumerator(out IAudioSessionEnumerator e); }
[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionEnumerator { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioSessionControl2
{
    void GetState(out int s); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I();
    void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetProcessId(out uint pid);
}
[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ISimpleAudioVolume { void SetMasterVolume(float v, ref Guid ctx); void GetMasterVolume(out float v); }

[StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Fmt; public int Pid; }
[StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Vt, R1, R2, R3; public IntPtr P, P2; }

[ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPropertyStore
{
    void GetCount(out uint n);
    void GetAt(uint i, out PropertyKey key);
    void GetValue(ref PropertyKey key, out PropVariant v);
}
[ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioClient
{
    void Initialize(int shareMode, uint flags, long duration, long period, IntPtr format, IntPtr session);
    void GetBufferSize(out uint frames);
    void GetStreamLatency(out long latency);
    void GetCurrentPadding(out uint frames);
    [PreserveSig] int IsFormatSupported(int mode, IntPtr format, out IntPtr closest);
    void GetMixFormat(out IntPtr format);
    void GetDevicePeriod(out long def, out long min);
    void Start();
    void Stop();
    void Reset();
    void SetEventHandle(IntPtr h);
    void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
}
[ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioRenderClient { void GetBuffer(uint frames, out IntPtr data); void ReleaseBuffer(uint frames, uint flags); }

[ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioCaptureClient
{
    void GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devPos, out ulong qpc);
    void ReleaseBuffer(uint frames);
    void GetNextPacketSize(out uint frames);
}
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolume
{
    void Reg(IAudioEndpointVolumeCallback cb); void Unreg(IAudioEndpointVolumeCallback cb); void GetChannelCount(out uint n);
    void SetMasterVolumeLevel(float db, ref Guid ctx);
    void SetMasterVolumeLevelScalar(float v, ref Guid ctx);
    void GetMasterVolumeLevel(out float db);
    void GetMasterVolumeLevelScalar(out float v);
    void C0(); void C1(); void C2(); void C3(); // per-channel volume, unused
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}
[ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(IntPtr data); }

// Undocumented but stable since Windows 7: the only way to change the default device in code.
[ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfigCom { }
[ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IPolicyConfig
{
    void M0(); [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int factory, out IntPtr format); void M2();
    [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr device, IntPtr mix); void M4(); void M5(); void M6(); void M7(); void M8(); void M9();
    void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
}

/// External: connected by USB or Bluetooth.
public record AudioDevice(string Id, string Name, bool External = false) { public override string ToString() => Name; }

public static class Audio
{
    public const int Rate = 48000, Render = 0, Capture = 1;
    const uint AutoConvert = 0x80000000, SrcQuality = 0x08000000, Loopback = 0x00020000;
    [DllImport("ole32")] static extern int PropVariantClear(ref PropVariant v);

    static IMMDeviceEnumerator Enumerator() => (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
    static IMMDevice Device(string id) { Enumerator().GetDevice(id, out var d); return d; }
    /// Tags volume changes made by this app, so it can tell them apart from the user's.
    internal static readonly Guid Own = Guid.NewGuid();
    internal static T Activate<T>(string id)
    {
        var iid = typeof(T).GUID;
        Device(id).Activate(ref iid, 23, IntPtr.Zero, out var o);
        return (T)o;
    }

    public static List<AudioDevice> List(int flow)
    {
        var list = new List<AudioDevice>();
        Enumerator().EnumAudioEndpoints(flow, 1, out var c);
        c.GetCount(out var n);
        for (uint i = 0; i < n; i++)
        {
            try
            {
                c.Item(i, out var d);
                d.GetId(out var id);
                d.OpenPropertyStore(0, out var store);
                string? Text(int pid)
                {
                    var key = new PropertyKey { Fmt = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Pid = pid };
                    store.GetValue(ref key, out var v);
                    var text = v.Vt == 31 ? Marshal.PtrToStringUni(v.P) : null;
                    PropVariantClear(ref v);
                    return text;
                }
                var bus = Text(24) ?? "";
                list.Add(new(id, Text(14) ?? id, bus.StartsWith("USB") || bus.StartsWith("BTH")));
            }
            catch (COMException) { } // unplugged or uninstalled, but Windows still lists it until a restart
        }
        return list;
    }

    public static string? DefaultId(int flow, int role = 0)
    {
        if (Enumerator().GetDefaultAudioEndpoint(flow, role, out var d) != 0) return null;
        d.GetId(out var id);
        return id;
    }

    // Roles 0/1 only: the "communications" default stays put, so voice chat goes straight to the headset.
    public static void SetDefault(string id)
    {
        var p = (IPolicyConfig)new PolicyConfigCom();
        p.SetDefaultEndpoint(id, 0);
        p.SetDefaultEndpoint(id, 1);
    }

    /// Moves both the sound and the calls that Windows plays on one output to another.
    public static void MoveDefault(string from, string to)
    {
        bool sound = DefaultId(Render) == from, calls = DefaultId(Render, 2) == from;
        if (sound) SetDefault(to);
        if (calls) ((IPolicyConfig)new PolicyConfigCom()).SetDefaultEndpoint(to, 2);
    }

    public static float GetVolume(string id) { Activate<IAudioEndpointVolume>(id).GetMasterVolumeLevelScalar(out var v); return v; }
    public static void SetVolume(string id, float v) { var g = Own; Activate<IAudioEndpointVolume>(id).SetMasterVolumeLevelScalar(Math.Clamp(v, 0, 1), ref g); }

    public static bool GetMute(string id) { Activate<IAudioEndpointVolume>(id).GetMute(out var m); return m; }
    public static void SetMute(string id, bool mute) { var g = Own; Activate<IAudioEndpointVolume>(id).SetMute(mute, ref g); }

    public static string Format(string id)
    {
        Activate<IAudioClient>(id).GetMixFormat(out var p);
        try { return $"{Marshal.ReadInt32(p, 4)} Hz, {Marshal.ReadInt16(p, 2)} ch"; } finally { Marshal.FreeCoTaskMem(p); }
    }

    public static int MixChannels(string id)
    {
        Activate<IAudioClient>(id).GetMixFormat(out var p);
        try { return Marshal.ReadInt16(p, 2); } finally { Marshal.FreeCoTaskMem(p); }
    }

    /// Switches an output between stereo (2), 5.1 (6) and 7.1 (8), like Windows' own speaker setup. False if its driver can't.
    public static bool SetChannels(string id, int channels)
    {
        if (MixChannels(id) == channels) return true;
        var p = (IPolicyConfig)new PolicyConfigCom(); IntPtr mix = IntPtr.Zero;
        if (p.GetDeviceFormat(id, 0, out var device) != 0) return false;
        try
        {
            Activate<IAudioClient>(id).GetMixFormat(out mix);
            foreach (var f in new[] { device, mix })
            {
                if (Marshal.ReadInt16(f, 0) != -2) return false; // too old a format to name its speakers
                int frame = Marshal.ReadInt16(f, 14) / 8 * channels;
                Marshal.WriteInt16(f, 2, (short)channels); Marshal.WriteInt32(f, 8, Marshal.ReadInt32(f, 4) * frame); Marshal.WriteInt16(f, 12, (short)frame);
                Marshal.WriteInt32(f, 20, channels switch { 8 => 0x63F, 6 => 0x60F, _ => 3 });
            }
            return p.SetDeviceFormat(id, device, mix) == 0;
        }
        finally { Marshal.FreeCoTaskMem(device); Marshal.FreeCoTaskMem(mix); }
    }

    /// Opens a 48 kHz float stream; Windows converts to whatever the hardware uses.
    internal static IAudioClient Open(string id, int channels, bool loopback)
    {
        var client = Activate<IAudioClient>(id);
        var f = Marshal.AllocHGlobal(40);
        try
        {
            Marshal.WriteInt16(f, 0, unchecked((short)0xFFFE));
            Marshal.WriteInt16(f, 2, (short)channels);
            Marshal.WriteInt32(f, 4, Rate);
            Marshal.WriteInt32(f, 8, Rate * channels * 4);
            Marshal.WriteInt16(f, 12, (short)(channels * 4));
            Marshal.WriteInt16(f, 14, 32);
            Marshal.WriteInt16(f, 16, 22);
            Marshal.WriteInt16(f, 18, 32);
            Marshal.WriteInt32(f, 20, channels switch { 1 => 4, 2 => 3, 6 => 0x3F, 8 => 0x63F, _ => 0 });
            Marshal.Copy(new Guid("00000003-0000-0010-8000-00AA00389B71").ToByteArray(), 0, f + 24, 16);
            client.Initialize(0, AutoConvert | SrcQuality | (loopback ? Loopback : 0), 1_000_000, 0, f, IntPtr.Zero);
        }
        finally { Marshal.FreeHGlobal(f); }
        return client;
    }

    /// False if another program holds the device exclusively.
    public static bool CanPlay(string id)
    {
        try { Marshal.ReleaseComObject(Open(id, 2, false)); return true; }
        catch (COMException) { return false; }
    }

    internal static T Service<T>(IAudioClient c) { var iid = typeof(T).GUID; c.GetService(ref iid, out var o); return (T)o; }
}
