using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
namespace HeadsetStudio;

/// One program's own volume on one output, like a slider in Windows' volume mixer.
public interface IAppSound
{
    /// The same for every run of a program on this output. Windows remembers the volume by it.
    string App { get; }
    string Instance { get; }
    bool Chat { get; }
    float Volume { get; set; }
}

/// Turns the game down when the knob points to chat, and the other way around. normal holds what each program had before
/// and is saved first: a program that closes while turned down would otherwise start quiet for good.
public sealed class Balance(Dictionary<string, float> normal, Action save)
{
    public const int Most = 10;
    readonly Dictionary<string, (float Volume, float Gain)> set = [];

    /// 3 dB per step, only ever down. The far end is very quiet but never silent, so nobody thinks Discord broke.
    public static float Gain(int turn, bool chat) => (chat ? turn < 0 : turn > 0) ? MathF.Pow(10, -3 * Math.Abs(turn) / 20f) : 1;

    public void Apply(IEnumerable<IAppSound> sounds, int turn)
    {
        var back = new HashSet<string>();
        foreach (var x in sounds)
        {
            try
            {
                float gain = Gain(turn, x.Chat), now = x.Volume; bool known = normal.TryGetValue(x.App, out float was);
                if (gain == 1 && !known) continue;
                // Changed by the user in Windows since the last look: that is their new normal.
                bool moved = set.TryGetValue(x.Instance, out var last) && Math.Abs(now - last.Volume) > 0.01f;
                if (!known || moved) { normal[x.App] = was = moved ? Math.Min(1, now / last.Gain) : now; save(); }
                if (Math.Abs(now - was * gain) > 0.001f) x.Volume = was * gain;
                if (gain == 1) { back.Add(x.App); set.Remove(x.Instance); } else set[x.Instance] = (was * gain, gain);
            }
            catch (COMException) { } // closed or unplugged just now; its volume stays saved for next time
        }
        foreach (var app in back) normal.Remove(app);
        if (back.Count > 0) save();
    }
}

sealed partial class AppSound : IAppSound
{
    readonly ISimpleAudioVolume volume;
    public string App { get; }
    public string Instance { get; }
    public bool Chat { get; }
    public float Volume { get { volume.GetMasterVolume(out var v); return v; } set { var g = Audio.Own; volume.SetMasterVolume(value, ref g); } }

    AppSound(string app, string instance, object session) { App = app; Instance = instance; Chat = IsChat(app); volume = (ISimpleAudioVolume)session; }

    [GeneratedRegex(@"\\(Discord(PTB|Canary|Development)?|Vesktop|Legcord|ts3client_win64|TeamSpeak|mumble|Skype|Zoom|ms-teams|Teams|Slack|Telegram|WhatsApp|Signal|Element|Viber|Guilded)\.exe%", RegexOptions.IgnoreCase)]
    private static partial Regex ChatApps();
    /// A session's name contains the program's path: "...|\Device\HarddiskVolume3\...\Discord.exe%b{...}".
    public static bool IsChat(string app) => ChatApps().IsMatch(app);

    /// Every program on these outputs, without this one and Windows' own sounds.
    public static List<IAppSound> On(IEnumerable<AudioDevice> outputs)
    {
        var list = new List<IAppSound>();
        foreach (var d in outputs)
        {
            try
            {
                Audio.Activate<IAudioSessionManager2>(d.Id).GetSessionEnumerator(out var all); all.GetCount(out int n);
                for (int i = 0; i < n; i++)
                {
                    all.GetSession(i, out var o); var c = (IAudioSessionControl2)o;
                    c.GetState(out int state); c.GetProcessId(out uint pid);
                    if (state == 2 || pid == 0 || pid == Environment.ProcessId) continue; // 2 = its program has closed
                    c.GetSessionIdentifier(out var app); c.GetSessionInstanceIdentifier(out var instance);
                    list.Add(new AppSound(app, instance, o));
                }
            }
            catch (COMException) { } // unplugged just now
        }
        return list;
    }
}
