using System.IO;
using System.Text.Json;
namespace HeadsetStudio;

/// What to put back when processing stops.
public record Reroute(string DeviceId, string? OldDefaultId, bool WasMuted, float OldVolume, int OldChannels = 0);

/// What "Teach my voice" measured on one mic. Level is in dB. Bass is null if taught by a version before 1.9, or 0 if the
/// mic has too little bass to use it.
public record TaughtVoice(float Level, float? Bass);

public class Settings
{
    public bool EqOn { get; set; }
    public string EqPreset { get; set; } = "Custom 1";
    public float[][] Custom { get; set; } = [new float[15], new float[15], new float[15]];
    public bool SurroundOn { get; set; }
    public int RoomSize { get; set; } = 1;
    public bool EncOn { get; set; }
    public int Enc { get; set; } = 100;
    /// One taught voice per mic, by Engine.MicKey.
    public Dictionary<string, TaughtVoice> Voices { get; set; } = [];
    /// Versions before 1.10 kept a single voice here. Engine moves it to Voices; 0 means there is none to move.
    public float VoiceLevel { get; set; }
    public float? VoiceBass { get; set; }
    public string Voice { get; set; } = "Normal";
    /// The effect the shortcut turns on.
    public string LastVoice { get; set; } = "Demon";
    /// Game / Chat: -10 is all game, 10 is all chat.
    public int GameChat { get; set; }
    /// The normal volume of every program that is turned down right now, or was when it closed.
    public Dictionary<string, float> AppVolumes { get; set; } = [];
    /// The mic this app muted. Quitting unmutes it, and the next start mutes it again.
    public string? MutedMic { get; set; }
    public Dictionary<string, Shortcut> Shortcuts { get; set; } = [];
    public string? HeadsetId { get; set; }
    public string? MicId { get; set; }
    /// The products those belong to, to find them again in another USB port.
    public string? HeadsetName { get; set; }
    public string? MicName { get; set; }
    /// Every headset the user has answered about, by product: true to switch to it when it's plugged in, false to leave
    /// it alone. Null before the first check.
    public Dictionary<string, bool>? Headsets { get; set; }
    /// Null means automatic.
    public string? SpeakerRouteId { get; set; }
    public bool CableSeen { get; set; }
    /// Set while sound is rerouted, so a crash can be undone at the next start.
    public Reroute? Active { get; set; }

    public bool CloseToTray { get; set; } = true;
    public bool TrayTipShown { get; set; }
    /// Whether to ask GitHub for new versions.
    public bool CheckOnline { get; set; } = true;

    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile)) ?? new();
            if (s.Custom is not { Length: 3 } || s.Custom.Any(c => c is not { Length: 15 })) s.Custom = new Settings().Custom;
            s.Voices ??= []; s.AppVolumes ??= []; s.Shortcuts ??= [];
            s.GameChat = Math.Clamp(s.GameChat, -Balance.Most, Balance.Most);
            s.RoomSize = Math.Clamp(s.RoomSize, 0, 2);
            return s;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }
    /// Previews show default settings; saving those would wipe the real ones.
    internal bool NeverSave;
    public void Save()
    {
        if (NeverSave) return;
        // Write a copy first, so a power cut can't leave a half-written file.
        Directory.CreateDirectory(Paths.SettingsDir);
        var temp = Paths.SettingsFile + ".new";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, Paths.SettingsFile, true);
    }
}
