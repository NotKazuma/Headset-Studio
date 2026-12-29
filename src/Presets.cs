namespace HeadsetStudio;

public record EqPreset(string Name, float[] Gains, float BoostDb = 0);

public static class Presets
{
    // Gains in dB per band, plus an overall volume boost. The limiter stops boosted sound from distorting.
    public static readonly EqPreset[] Eq =
    [   //                          40   63  100 160 250 400 630 1K 1.6K 2.5K 4K 6.3K 10K 14K 16K
        new("General",            [  2,   2,  2,  1,  0, -1, -1, 0,  0,   1,  1,  2,   2,  2,  2], 1),
        new("Movies",             [  4,   4,  3,  1,  0, -1,  0, 1,  2,   2,  1,  1,   2,  2,  1], 2),
        new("TV",                 [ -2,  -1,  0,  0,  0,  0,  1, 2,  3,   3,  2,  1,   0,  0,  0], 2),
        new("Transcription",      [-12, -10, -6, -3, -1,  0,  1, 2,  4,   5,  4,  2,  -2, -6, -8], 3),
        new("Music",              [  3,   4,  3,  1,  0, -1, -1, 0,  0,   1,  2,  3,   3,  3,  2]),
        new("Voice",              [ -6,  -4, -2,  0,  1,  1,  1, 2,  3,   4,  3,  1,   0, -1, -2], 1),
        new("Volume Boost",       [  0,   0,  0,  0,  0,  0,  0, 0,  0,   0,  0,  0,   0,  0,  0], 8),
        // Less rumble from explosions, more 2.5K-6.3K where footsteps and reloads sit.
        new("Gaming",             [ -4,  -4, -3, -2, -1,  0,  0, 1,  2,   4,  4,  3,   1,  0,  0]),
        new("Classic Processing", [  4,   4,  3,  2,  0, -1, -1, 0,  1,   2,  3,  4,   4,  3,  3], 2),
        new("Light Processing",   [  1,   1,  1,  0,  0,  0,  0, 0,  0,   1,  1,  1,   1,  1,  1]),
        new("Bass Boost",         [  7,   7,  6,  4,  2,  0,  0, 0,  0,   0,  0,  0,   1,  1,  1]),
        new("Streaming Video",    [  1,   2,  2,  1,  0,  0,  1, 2,  2,   2,  2,  1,   1,  0,  0], 3),
        new("Acoustic",           [  2,   2,  2,  1,  0,  0,  0, 0,  1,   2,  2,  3,   3,  2,  2]),
    ];

    public static readonly VoicePreset Normal = new("Normal");
    /// The names are saved in the user's settings, so renaming one resets it to Normal.
    public static readonly (string Group, VoicePreset[] Voices)[] Voices =
    [
        ("People", [
            new("Female", Semitones: 4, LowCut: 140),
            new("Male", Semitones: -3, BassDb: 2),
            new("Kid", Semitones: 6, LowCut: 180),
            new("Baby", Semitones: 10, LowCut: 550) { WobbleHz = 6, WobbleMs = 1.1f, TremHz = 6, TremDepth = 0.4f },
            new("Grandpa", Semitones: -1, LowCut: 160, HighCut: 3800) { WobbleHz = 5, WobbleMs = 0.5f, TremHz = 5.3f, TremDepth = 0.35f },
            new("Deep", Semitones: -4, BassDb: 3),
            new("Bass", BassDb: 9),
            new("Giant", Semitones: -6, BassDb: 6) { Reverb = 0.2f, RoomSize = 0.9f },
            new("Announcer", Semitones: -2, BassDb: 6, Drive: 2, EchoMs: 90, EchoMix: 0.18f),
            new("Twins", Semitones: 3) { Harmony = -4, HarmonyMix = 1 },
        ]),
        ("Creatures", [
            new("Monster", Semitones: -8, BassDb: 4, Drive: 3, ChorusMix: 0.4f),
            new("Demon", Semitones: -5, Drive: 2.5f) { Harmony = -12, HarmonyMix = 0.9f, Reverb = 0.25f, RoomSize = 1.2f },
            new("Ghost", Semitones: 2, LowCut: 300) { WobbleHz = 3, WobbleMs = 2.2f, Reverb = 0.6f, RoomSize = 1.5f },
            new("Alien", Semitones: 3) { CombMs = 3.2f, CombMix = 0.75f, WobbleHz = 7, WobbleMs = 0.8f },
            new("Minion", Semitones: 9, LowCut: 200),
            new("Chipmunk", Semitones: 12, LowCut: 250),
            new("Goblin", Semitones: 5, LowCut: 300, Drive: 4) { CombMs = 1.4f, CombMix = 0.5f },
            new("Zombie", Semitones: -4, HighCut: 2600, Drive: 3) { TremHz = 22, TremDepth = 0.7f },
            new("Dragon", Semitones: -7, BassDb: 6, Drive: 2) { CombMs = 9, CombMix = 0.5f, Reverb = 0.3f, RoomSize = 1.3f },
            new("Bee", Semitones: 7, LowCut: 400) { TremHz = 70, TremDepth = 0.9f },
        ]),
        ("Machines", [
            new("Robot") { BuzzHz = 110 },
            new("Dark Robot", BassDb: 5) { BuzzHz = 62, Reverb = 0.15f },
            new("Android") { BuzzHz = 130, Chord = true },
            new("Cyborg", Semitones: -2, Drive: 2) { CombMs = 6, CombMix = 0.7f },
            new("Computer") { BuzzHz = 180, CrushHold = 6 },
            new("Electro 1", RingHz: 55),
            new("Electro 2", Semitones: 3, RingHz: 140, ChorusMix: 0.5f),
            new("8-Bit") { CrushHold = 9, CrushBits = 5 },
            new("Glitch") { CrushHold = 14, CrushBits = 4, TremHz = 11, TremDepth = 1 },
            new("Toy", Semitones: 7, LowCut: 500, HighCut: 4000, Drive: 2) { CrushHold = 6 },
        ]),
        ("Devices", [
            new("Radio", LowCut: 450, HighCut: 2800, Drive: 5),
            new("Walkie-Talkie", LowCut: 500, HighCut: 2600, Drive: 8) { CrushHold = 5, Hiss = 0.15f },
            new("Telephone", LowCut: 750, HighCut: 1900) { CrushHold = 7, CombMs = 1.1f, CombMix = 0.35f },
            new("Megaphone", LowCut: 600, HighCut: 4200, Drive: 9, EchoMs: 110, EchoMix: 0.2f),
            new("Old Record", LowCut: 300, HighCut: 3200) { WobbleHz = 0.8f, WobbleMs = 3, Hiss = 0.25f },
        ]),
        ("Places", [
            new("Bathroom") { Reverb = 0.45f, RoomSize = 0.4f },
            new("Cave", EchoMs: 260, EchoMix: 0.35f) { Reverb = 0.5f, RoomSize = 1.5f },
            new("Cathedral") { Reverb = 0.7f, RoomSize = 2.4f },
            new("Stadium", LowCut: 200, EchoMs: 380, EchoMix: 0.45f) { Reverb = 0.35f, RoomSize = 1.7f },
            new("Underwater", HighCut: 550) { WobbleHz = 1.6f, WobbleMs = 3, Reverb = 0.2f },
        ]),
        ("Fun", [
            new("Magic Sound", Semitones: 2, ChorusMix: 0.6f, EchoMs: 220, EchoMix: 0.4f),
            new("Whisper") { BuzzHz = -1 },
            new("Choir", ChorusMix: 0.4f) { Harmony = 4, Harmony2 = 7, HarmonyMix = 0.7f, Reverb = 0.45f, RoomSize = 1.6f },
            new("Helicopter") { TremHz = 13, TremDepth = 0.95f },
            new("Drunk", Semitones: -1.5f) { WobbleHz = 0.7f, WobbleMs = 9 },
        ]),
    ];
    public static VoicePreset Voice(string name) => Voices.SelectMany(g => g.Voices).FirstOrDefault(v => v.Name == name) ?? Normal;
}
