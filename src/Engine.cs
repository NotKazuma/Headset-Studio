using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
namespace HeadsetStudio;

/// Decides which audio streams should run for the current settings, and owns them.
public sealed class Engine(Settings s) : IDisposable
{
    readonly Equalizer eq = new();
    readonly Surround surround = new();
    readonly Limiter limiter = new();
    readonly NoiseReducer enc = new();
    readonly VoiceChanger voice = new();
    Pipeline? play, mic;
    VolumeLink? link;
    int reclaims;
    string playKey = "", micKey = "";
    volatile bool eqOn, surroundOn;
    bool real71;
    volatile float boost = 1, micBoost;

    public List<AudioDevice> Outputs = [], Inputs = [];
    public AudioDevice? Headset, Mic, VirtualSpeaker, VirtualMic;
    public bool Monitor;
    public bool Learning { get; private set; }
    public string PlayStatus = "", MicStatus = "";
    /// Whether EQ and 7.1 are reaching the headset right now, and whether that sound has all 8 channels.
    public bool Live { get; private set; }
    public bool Real71 => Live && real71;

    readonly HeadsetWatch watch = new();
    List<FoundHeadset> found = [];
    /// A connected headset the user hasn't said yes or no to.
    public FoundHeadset? Offer { get; private set; }
    /// Called with the name when a headset the user has used before is plugged in and takes over.
    public event Action<string>? Switched;

    public void FindDevices() => FindDevices(Audio.List(Audio.Render), Audio.List(Audio.Capture));
    public void FindDevices(List<AudioDevice> outputs, List<AudioDevice> inputs)
    {
        Outputs = outputs; Inputs = inputs; found = Headsets.In(Outputs, Inputs);
        // The first time, everything the user chose or taught counts as theirs.
        s.Headsets ??= Outputs.Where(d => d.Id == s.HeadsetId).Select(d => d.Name).Concat(s.Voices.Keys).Select(Headsets.Product).Distinct().ToDictionary(n => n, _ => true);
        PickHeadset();
        if (watch.Check(found.Select(h => h.Name), s.HeadsetName) is { } name && s.Headsets.GetValueOrDefault(name)) { Use(found.First(h => h.Name == name)); Switched?.Invoke(name); }
        Offer = found.FirstOrDefault(h => h.Speaker.Id != Headset?.Id && !s.Headsets.ContainsKey(h.Name));
        KeepMuted();
        KeepOldVoice();
        PickVirtualMic();
        VirtualSpeaker = Outputs.FirstOrDefault(d => d.Id == s.SpeakerRouteId) ?? AutoSpeaker();
        if (VirtualMic != null && !s.CableSeen)
        {   // Installing VB-CABLE can make it the default speaker, which would send PC sound into the mic.
            if (IsCable(Audio.DefaultId(Audio.Render)) && Headset != null) Audio.SetDefault(Headset.Id);
            s.CableSeen = true; s.Save();
        }
    }

    void PickHeadset()
    {
        AudioDevice? Saved(List<AudioDevice> l, string? id, string? name) => l.FirstOrDefault(d => d.Id == id) ?? l.FirstOrDefault(d => name != null && d.External && Headsets.Product(d.Name) == name);
        var chosen = Saved(Outputs, s.HeadsetId, s.HeadsetName);
        if (chosen == null && s.HeadsetId == null && Suggest() is { } first) { Use(first); return; }
        // Without the chosen one, borrow another of the user's until it's back.
        Headset = chosen ?? found.FirstOrDefault(h => s.Headsets!.GetValueOrDefault(h.Name))?.Speaker;
        Mic = Saved(Inputs, s.MicId, s.MicName) ?? found.FirstOrDefault(h => h.Speaker.Id == Headset?.Id)?.Mic;
        if (chosen != null) Remember(chosen, Inputs.FirstOrDefault(d => d.Id == Mic?.Id && (s.MicId == null || d.Id == s.MicId || Headsets.Product(d.Name) == s.MicName)));
    }

    /// For someone who never chose: one of theirs, or the one Windows plays to, or any.
    FoundHeadset? Suggest() => found.Where(h => s.Headsets!.GetValueOrDefault(h.Name, true))
        .OrderBy(h => s.Headsets!.ContainsKey(h.Name) ? 0 : h.Speaker.Id == Audio.DefaultId(Audio.Render) ? 1 : 2).FirstOrDefault();

    void Remember(AudioDevice headset, AudioDevice? mic)
    {
        var (h, m) = (Headsets.Product(headset.Name), mic == null ? s.MicName : Headsets.Product(mic.Name));
        if ((s.HeadsetId, s.HeadsetName, s.MicId, s.MicName) == (headset.Id, h, mic?.Id ?? s.MicId, m)) return;
        s.HeadsetId = headset.Id; s.HeadsetName = h; s.MicId = mic?.Id ?? s.MicId; s.MicName = m; s.Save();
    }

    /// Switches to a headset and its mic. A separate mic, like one on the desk, stays chosen.
    public void Use(FoundHeadset h)
    {
        var old = Headset;
        bool ownMic = Mic != null && old != null && Headsets.Product(Mic.Name) != Headsets.Product(old.Name);
        s.Headsets![h.Name] = true; Offer = null;
        Headset = h.Speaker; if (!ownMic) Mic = h.Mic;
        Remember(Headset, Mic); s.Save();
        if (old == null || old.Id == Headset.Id) return;
        // When EQ and 7.1 stop, sound should go to the new headset, not back to the old one.
        if (s.Active is { } r && r.OldDefaultId == old.Id) { s.Active = r with { OldDefaultId = Headset.Id }; s.Save(); }
        Audio.MoveDefault(old.Id, Headset.Id);
    }

    public void Decline(FoundHeadset h) { s.Headsets![h.Name] = false; Offer = null; s.Save(); }

    /// The headset this output belongs to, if it is one.
    public FoundHeadset? HeadsetOf(AudioDevice output) => found.FirstOrDefault(h => h.Speaker.Id == output.Id);

    // ---- Mic mute
    /// Mutes the mic in Windows, so every program loses it, not only the ones that use VB-CABLE.
    public bool Muted
    {
        get => Mic != null && Audio.GetMute(Mic.Id);
        set { if (Mic == null) return; s.MutedMic = mutedNow = value ? Mic.Id : null; s.Save(); Audio.SetMute(Mic.Id, value); }
    }

    /// Someone who muted themselves must stay muted when the app restarts or the headset changes.
    string? mutedNow;
    void KeepMuted()
    {
        if (s.MutedMic == null || Mic == null) return;
        if (mutedNow == Mic.Id) { if (!Audio.GetMute(Mic.Id)) { mutedNow = s.MutedMic = null; s.Save(); } return; } // unmuted in Windows
        string old = s.MutedMic; Audio.SetMute(Mic.Id, true); mutedNow = Mic.Id;
        if (old != Mic.Id) { s.MutedMic = Mic.Id; s.Save(); Unmute(old); }
    }
    void Unmute(string id) { if (Inputs.Any(d => d.Id == id)) try { Audio.SetMute(id, false); } catch (COMException) { } }

    // ---- Game / Chat
    readonly Balance balance = new(s.AppVolumes, s.Save);
    List<IAppSound> sounds = [];
    /// look: also find programs that started since the last time. Costs nothing while the knob is in the middle.
    public void UpdateBalance(bool look)
    {
        if (s.GameChat == 0 && s.AppVolumes.Count == 0) { sounds = []; return; }
        if (look || sounds.Count == 0) sounds = AppSound.On(Outputs.Where(d => !d.Name.Contains("CABLE")));
        balance.Apply(sounds, s.GameChat);
    }

    /// Gives programs their volume back and unmutes the mic. The settings keep both, for the next start.
    public void GiveBack()
    {
        if (s.AppVolumes.Count > 0) balance.Apply(AppSound.On(Outputs), 0);
        if (s.MutedMic != null) { Unmute(s.MutedMic); mutedNow = null; }
    }

    bool IsCable(string? id) => Outputs.Any(d => d.Id == id && d.Name.Contains("CABLE"));

    /// VB-CABLE has two inputs that both lead to "CABLE Output". If one is locked, use the other.
    void PickVirtualMic()
    {
        var cables = Outputs.Where(d => d.Name.Contains("CABLE In")).OrderBy(d => d.Name.Contains("CABLE Input") ? 0 : 1).ToList();
        if (mic is { Error: null } && cables.Contains(VirtualMic!)) return; // working: don't switch mid-sentence
        VirtualMic = cables.FirstOrDefault(d => Audio.CanPlay(d.Id)) ?? cables.FirstOrDefault();
    }

    /// Another program can move the default speaker back to the headset, which skips EQ and 7.1. Take it back a few
    /// times, but never fight over it, and leave any other device the user picked alone.
    string HoldDefault()
    {
        var now = Audio.DefaultId(Audio.Render);
        if (now == VirtualSpeaker!.Id) return "";
        if ((now == Headset!.Id || IsCable(now)) && reclaims < 5) { reclaims++; Audio.SetDefault(VirtualSpeaker.Id); return ""; }
        return $"EQ and 7.1 are being skipped: Windows is playing to {Outputs.FirstOrDefault(d => d.Id == now)?.Name ?? "another device"}. Turn EQ and 7.1 off, then on again.";
    }

    /// Any output the headset doesn't use can carry the sound, because it is muted while it does.
    AudioDevice? AutoSpeaker()
    {
        bool fxBusy = FxSoundRunning();
        return Outputs.Where(d => d.Id != Headset?.Id && !d.Name.Contains("CABLE") && !(fxBusy && d.Name.Contains("FxSound")))
            .OrderBy(d => d.Name.Contains("FxSound") ? 0 : d.Name.Contains("Realtek") ? 1 : 2).FirstOrDefault();
    }

    void StartReroute()
    {
        var id = VirtualSpeaker!.Id;
        var old = Audio.DefaultId(Audio.Render);
        if (old == id || IsCable(old)) old = Headset!.Id;
        s.Active = new(id, old, Audio.GetMute(id), Audio.GetVolume(id), Audio.MixChannels(id)); s.Save();
        if (s.SurroundOn) Audio.SetChannels(id, 8); // games only send 7.1 to an output that says it has it
        link = new VolumeLink(id, Headset!.Id);
        Audio.SetDefault(id);
    }

    /// Put the default device, mute and volume back. Also run at startup, in case the app crashed.
    public void EndReroute()
    {
        link?.Dispose(); link = null;
        if (s.Active is not { } r) return;
        // If the user picked another default meanwhile, leave their choice alone.
        if (r.OldDefaultId != null && Audio.DefaultId(Audio.Render) == r.DeviceId && Outputs.Any(d => d.Id == r.OldDefaultId)) Audio.SetDefault(r.OldDefaultId);
        if (Outputs.Any(d => d.Id == r.DeviceId)) { if (r.OldChannels > 0) Audio.SetChannels(r.DeviceId, r.OldChannels); Audio.SetVolume(r.DeviceId, r.OldVolume); Audio.SetMute(r.DeviceId, r.WasMuted); }
        s.Active = null; s.Save();
    }

    /// Names the mic a voice was taught on. Windows changes the ID, and adds a number like "5- ", when a headset moves to
    /// another USB port, so neither can be used.
    public string MicKey => Regex.Replace(Mic?.Name ?? "", @"\(\d+- ", "(");
    /// The voice taught on the mic in use, or null.
    public TaughtVoice? Taught => s.Voices.GetValueOrDefault(MicKey);
    string lessonMic = "";

    /// The single voice from an older version belongs to the mic chosen then. If that one isn't plugged in, wait for it.
    void KeepOldVoice()
    {
        if (s.VoiceLevel >= 0 || Mic == null || (s.MicId != null && s.MicId != Mic.Id)) return;
        s.Voices.TryAdd(MicKey, new(s.VoiceLevel, s.VoiceBass)); s.VoiceLevel = 0; s.VoiceBass = null; s.Save();
    }

    /// Taught before ENC could learn the voice's bass, so claps and phones still get through.
    public bool TeachAgain => Taught is { Bass: null };
    public void StartLesson() { Learning = true; lessonMic = MicKey; UpdateMic(); enc.StartLesson(); }
    /// Saves how loud the user's voice is and returns it, or 0 if there wasn't enough of it.
    public float EndLesson()
    {
        Learning = false; float v = enc.EndLesson();
        float bass = enc.VoiceBass;
        if (lessonMic != MicKey) v = 0; // the mic was swapped halfway
        if (v < 0) { s.Voices[MicKey] = new(v, bass); s.Save(); }
        UseTaught();
        return v;
    }

    void UseTaught() { var t = Taught; enc.VoiceLevel = t?.Level ?? 0; enc.VoiceBass = t?.Bass ?? 0; micBoost = MicLevel.BoostFor(t?.Level ?? 0); }

    public void Update(float[] gains, float boostDb = 0)
    {
        eq.SetGains(gains); eqOn = s.EqOn; surroundOn = s.SurroundOn; surround.Size = s.RoomSize;
        boost = MathF.Pow(10, boostDb / 20); UseTaught();
        enc.Strength = s.EncOn ? s.Enc / 100f : 0;
        voice.Set(Presets.Voice(s.Voice));
        UpdatePlayback(); UpdateMic();
    }

    void UpdatePlayback()
    {
        string problem =
            !(s.EqOn || s.SurroundOn) ? "EQ and 7.1 are off. Sound goes straight to your headset." :
            Headset == null ? "Headset not found. Plug it in or choose it in Settings." :
            VirtualSpeaker == null ? "No spare output found to carry the sound. Choose one in Settings." :
            VirtualSpeaker.Id == Headset.Id ? "The sound route and headset must be different devices. Choose Automatic in Settings." :
            VirtualSpeaker.Name.Contains("FxSound") && FxSoundRunning() ? "FxSound is using its own speaker. Exit FxSound, or choose Automatic in Settings." : "";
        string key = problem == "" ? Headset!.Id + VirtualSpeaker!.Id + s.SurroundOn : "";
        if (key != playKey)
        {
            play?.Dispose(); play = null; playKey = "";
            EndReroute();
            if (key != "")
            {
                StartReroute(); reclaims = 0;
                real71 = s.SurroundOn && Audio.MixChannels(VirtualSpeaker!.Id) == 8;
                play = new Pipeline(VirtualSpeaker!.Id, true, real71 ? 8 : 2, [Headset!.Id], Playback);
                playKey = key;
            }
        }
        link?.Sync();
        string skipped = problem == "" ? HoldDefault() : "";
        Live = problem == "" && skipped == "" && play!.Error == null;
        PlayStatus = problem != "" ? problem : skipped != "" ? skipped : play!.Error is { } e ? "Audio error, retrying: " + e : $"Processing all PC sound. Route: {VirtualSpeaker!.Name}, muted so you only hear the headset." +
            (!s.SurroundOn ? "" : real71 ? " Real 7.1 is on." : !Outputs.Any(d => d.Name.Contains("FxSound")) ? " 7.1 is only widening stereo. Click Install 7.1 speaker to get real 7.1." : FxSoundRunning() ? " 7.1 is only widening stereo. Exit FxSound to get real 7.1." : " 7.1 is only widening stereo, because this output has 2 channels.");
    }

    static bool FxSoundRunning()
    {
        var list = Process.GetProcessesByName("FxSound");
        foreach (var p in list) p.Dispose();
        return list.Length > 0;
    }

    void Playback(float[] input, int ch, float[] output, int n)
    {
        if (surroundOn) surround.Process(input, ch, output, n);
        else for (int i = 0; i < n; i++) { output[i * 2] = input[i * ch]; output[i * 2 + 1] = input[i * ch + 1]; }
        if (eqOn) { eq.Process(output, n); float b = boost; if (b != 1) for (int i = 0; i < n * 2; i++) output[i] *= b; }
        limiter.Process(output, n);
    }

    void UpdateMic()
    {
        var outs = new List<string>();
        if (Monitor && Headset != null) outs.Add(Headset.Id);
        // Always feed the virtual mic, even with no effects: apps using it would otherwise hear silence.
        if (VirtualMic != null) outs.Add(VirtualMic.Id);
        string key = Mic == null || (outs.Count == 0 && !Learning) ? "" : Mic.Id + ">" + string.Join("|", outs);
        if (key != micKey)
        {
            mic?.Dispose(); micKey = key;
            mic = key == "" ? null : new Pipeline(Mic!.Id, false, 1, [.. outs], Microphone);
        }
        MicStatus = Muted ? "Your microphone is muted. Nobody can hear you." : Mic == null ? "Headset microphone not found. Choose it in Settings." :
            mic?.Error is { } e ? (e.Contains("8889000A") ? "Another program has locked the mic or VB-CABLE. Retrying." : "Mic error, retrying: " + e) :
            VirtualMic != null ? "In Discord or your game, choose \"CABLE Output\" as the microphone. Keep this app open while you talk." :
            Monitor ? "You're hearing your processed voice. Other apps still hear your normal mic." :
            "Turn on Monitor to hear effects. Other apps can't hear them without the virtual mic (see Settings).";
    }

    void Microphone(float[] input, int ch, float[] output, int n)
    {
        enc.Process(input, n);
        voice.Process(input, n);
        MicLevel.Apply(input, n, micBoost);
        for (int i = 0; i < n; i++) output[i * 2] = output[i * 2 + 1] = input[i];
    }

    public void Dispose() { play?.Dispose(); mic?.Dispose(); play = mic = null; GiveBack(); EndReroute(); }
}
