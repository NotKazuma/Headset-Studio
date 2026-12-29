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
    public string? HeadsetId { get; set; }
    public string? MicId { get; set; }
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
            s.Voices ??= [];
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
