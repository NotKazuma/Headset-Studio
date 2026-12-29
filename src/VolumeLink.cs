using System.Runtime.InteropServices;
namespace HeadsetStudio;

/// Keeps the stand-in speaker silent and passes its volume (keyboard keys, Windows slider) on to the headset.
/// Muting is safe because loopback capture happens before mute and volume are applied.
sealed class VolumeLink : IAudioEndpointVolumeCallback, IDisposable
{
    readonly string from, to;
    readonly IAudioEndpointVolume source;

    public VolumeLink(string from, string to)
    {
        this.from = from; this.to = to;
        Audio.SetMute(from, true);
        Audio.SetVolume(from, Audio.GetVolume(to));
        source = Audio.Activate<IAudioEndpointVolume>(from);
        source.Reg(this);
    }

    // AUDIO_VOLUME_NOTIFICATION_DATA: Guid context, BOOL muted, float volume, ...
    public int OnNotify(IntPtr data)
    {
        if (Marshal.PtrToStructure<Guid>(data) == Audio.Own) return 0;
        bool muted = Marshal.ReadInt32(data, 16) != 0;
        float volume = BitConverter.Int32BitsToSingle(Marshal.ReadInt32(data, 20));
        Task.Run(() => // Windows forbids changing volume from inside this callback
        {
            try { if (!muted) Audio.SetMute(from, true); Audio.SetVolume(to, volume); }
            catch (COMException) { } // device unplugged; the next device scan handles it
        });
        return 0;
    }

    /// Follow changes made on the headset side, such as this app's slider.
    public void Sync()
    {
        if (!Audio.GetMute(from)) Audio.SetMute(from, true);
        float v = Audio.GetVolume(to);
        if (Math.Abs(v - Audio.GetVolume(from)) > 0.015f) Audio.SetVolume(from, v);
    }

    public void Dispose() { try { source.Unreg(this); } catch (COMException) { } }
}
