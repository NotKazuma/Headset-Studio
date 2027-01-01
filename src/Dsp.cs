namespace HeadsetStudio;

/// One biquad filter section (RBJ cookbook formulas).
public struct Biquad
{
    float b0, b1, b2, a1, a2, z1, z2;
    public float Run(float x)
    {
        float y = b0 * x + z1;
        z1 = b1 * x - a1 * y + z2;
        z2 = b2 * x - a2 * y;
        return y;
    }
    void Set(double B0, double B1, double B2, double A0, double A1, double A2)
    { b0 = (float)(B0 / A0); b1 = (float)(B1 / A0); b2 = (float)(B2 / A0); a1 = (float)(A1 / A0); a2 = (float)(A2 / A0); }
    static (double cos, double alpha) W(double f, double q) { double w = 2 * Math.PI * f / Audio.Rate; return (Math.Cos(w), Math.Sin(w) / (2 * q)); }
    public void Peak(double f, double q, double db)
    { var (c, al) = W(f, q); double A = Math.Pow(10, db / 40); Set(1 + al * A, -2 * c, 1 - al * A, 1 + al / A, -2 * c, 1 - al / A); }
    public void LowPass(double f) { var (c, al) = W(f, 0.707); Set((1 - c) / 2, 1 - c, (1 - c) / 2, 1 + al, -2 * c, 1 - al); }
    public void BandPass(double f, double q) { var (c, al) = W(f, q); Set(al, 0, -al, 1 + al, -2 * c, 1 - al); }
    public void HighPass(double f) { var (c, al) = W(f, 0.707); Set((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al); }
    public void LowShelf(double f, double db)
    {
        var (c, al) = W(f, 0.707); double A = Math.Pow(10, db / 40), s = 2 * Math.Sqrt(A) * al;
        Set(A * (A + 1 - (A - 1) * c + s), 2 * A * (A - 1 - (A + 1) * c), A * (A + 1 - (A - 1) * c - s),
            A + 1 + (A - 1) * c + s, -2 * (A - 1 + (A + 1) * c), A + 1 + (A - 1) * c - s);
    }
}

/// 15-band stereo EQ. The UI swaps in a whole new gain array; the audio thread picks it up between blocks.
public sealed class Equalizer
{
    public static readonly double[] Freqs = [40, 63, 100, 160, 250, 400, 630, 1000, 1600, 2500, 4000, 6300, 10000, 14000, 16000];
    readonly Biquad[] l = new Biquad[15], r = new Biquad[15];
    volatile float[] gains = new float[15];
    float[]? applied;
    public void SetGains(float[] g) => gains = (float[])g.Clone();
    public void Process(float[] s, int frames)
    {
        var g = gains;
        if (g != applied)
        {
            for (int b = 0; b < 15; b++) { l[b].Peak(Freqs[b], 2.1, g[b]); r[b].Peak(Freqs[b], 2.1, g[b]); }
            applied = g;
        }
        for (int b = 0; b < 15; b++)
        {
            if (g[b] == 0) continue;
            for (int i = 0; i < frames; i++) { s[i * 2] = l[b].Run(s[i * 2]); s[i * 2 + 1] = r[b].Run(s[i * 2 + 1]); }
        }
    }
}

/// Stops boosted audio from clipping.
public sealed class Limiter
{
    float gain = 1;
    public void Process(float[] s, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            float peak = Math.Max(Math.Abs(s[i * 2]), Math.Abs(s[i * 2 + 1]));
            gain = Math.Min(1, gain + 0.00005f);
            if (peak * gain > 0.97f) gain = 0.97f / peak;
            s[i * 2] *= gain; s[i * 2 + 1] *= gain;
        }
    }
}

/// Places 7 virtual speakers around the head using arrival-time, loudness and tone differences between ears.
public sealed class Surround
{
    // Windows 7.1 order: FL FR FC LFE BL BR SL SR
    static readonly double[] Azimuth = [-30, 30, 0, 0, -145, 145, -90, 90];
    static readonly float[] Wet = [0.04f, 0.07f, 0.11f];
    static readonly double[] Scale = [0.45, 0.75, 1.15], Decay = [0.55, 0.68, 0.78];
    readonly float[][] line = new float[8][];
    readonly int[,] delay = new int[8, 2];
    readonly float[,] gain = new float[8, 2], coef = new float[8, 2], lp = new float[8, 2];
    readonly float[] frame = new float[8];
    readonly float[][] comb = new float[8][];
    readonly int[] combPos = new int[8];
    readonly float[] damp = new float[8];
    readonly float[][] diffuse = [new float[556], new float[579], new float[441], new float[464]];
    static readonly int[] CombLen = [1557, 1617, 1491, 1422, 1580, 1640, 1514, 1445];
    readonly Biquad[] rear = new Biquad[4]; // two filters each for BL and BR
    readonly Biquad[] deep = new Biquad[2];
    float lfeGain = 1;
    int pos, builtSize = -1;
    public volatile int Size = 1;

    public Surround()
    {
        // Ears hear sound from behind with more around 1 kHz and less around 5 kHz. Overdone a little, so it is easy to notice.
        for (int c = 0; c < 2; c++) { rear[c * 2].Peak(1100, 0.9, 6); rear[c * 2 + 1].Peak(5000, 0.7, -11); }
        foreach (ref var f in deep.AsSpan()) f.LowPass(150);
        for (int c = 0; c < 8; c++)
        {
            line[c] = new float[64];
            comb[c] = new float[2048];
            double az = Azimuth[c] * Math.PI / 180;
            for (int ear = 0; ear < 2; ear++)
            {
                double toward = Math.Sin(az) * (ear == 0 ? -1 : 1);            // +1 = speaker faces this ear
                double lateral = Math.Asin(Math.Clamp(-toward, 0, 1));         // only the far ear is delayed
                delay[c, ear] = (int)Math.Round(0.0875 / 343 * (lateral + Math.Sin(lateral)) * Audio.Rate);
                gain[c, ear] = (float)Math.Pow(10, toward * 5 / 20);
                double cutoff = toward < 0 ? 16000 * Math.Pow(0.12, -toward) : 18000;
                if (Math.Abs(Azimuth[c]) > 100) cutoff = Math.Min(cutoff, 6500); // ear flap dulls sound from behind
                coef[c, ear] = (float)(1 - Math.Exp(-2 * Math.PI * cutoff / Audio.Rate));
            }
        }
    }

    public void Process(float[] input, int channels, float[] output, int frames)
    {
        int size = Size;
        if (size != builtSize) { foreach (var c in comb) Array.Clear(c); builtSize = size; }
        float wet = Wet[size], fb = (float)Decay[size];
        for (int i = 0; i < frames; i++)
        {
            float middle = 0;
            if (channels == 8)
            {   // Voice chat and music arrive as plain stereo in the front pair, so what those two share stays clean, as below.
                Array.Copy(input, i * 8, frame, 0, 8);
                middle = (frame[0] + frame[1]) * 0.5f; frame[0] -= middle; frame[1] -= middle;
                for (int c = 0; c < 2; c++) frame[4 + c] = rear[c * 2 + 1].Run(rear[c * 2].Run(frame[4 + c])) * 1.4f; // louder, to make up for the lost treble
            }
            else
            {   // Stereo source: only what differs between left and right is spread around the head.
                // What both sides share (vocals, dialogue, bass) bypasses the effect, so it stays clear.
                float L = input[i * channels], R = channels > 1 ? input[i * channels + 1] : L, diff = (L - R) * 0.5f;
                middle = (L + R) * 0.5f;
                frame[0] = diff * 0.7f; frame[1] = -diff * 0.7f; frame[2] = 0; frame[3] = 0;
                frame[4] = diff * 0.2f; frame[5] = -diff * 0.2f; frame[6] = diff * 0.35f; frame[7] = -diff * 0.35f;
            }
            float outL = Lfe(frame[3]) + middle * 1.2f, outR = outL, sendL = frame[2] * 0.5f + middle * 0.5f, sendR = sendL;
            for (int c = 0; c < 8; c++)
            {
                if (c == 3) continue;
                line[c][pos & 63] = frame[c];
                if (Azimuth[c] < 0) sendL += frame[c]; else if (Azimuth[c] > 0) sendR += frame[c];
                for (int ear = 0; ear < 2; ear++)
                {
                    float x = line[c][(pos - delay[c, ear]) & 63];
                    lp[c, ear] += coef[c, ear] * (x - lp[c, ear]);
                    if (ear == 0) outL += lp[c, ear] * gain[c, ear]; else outR += lp[c, ear] * gain[c, ear];
                }
            }
            float roomL = 0, roomR = 0;
            for (int k = 0; k < 8; k++)
            {
                int len = (int)(CombLen[k] * Scale[size]);
                if (combPos[k] >= len) combPos[k] = 0;
                float y = comb[k][combPos[k]];
                damp[k] += (y - damp[k]) * 0.35f; // walls absorb treble
                comb[k][combPos[k]++] = (k < 4 ? sendL : sendR) * 0.5f + damp[k] * fb;
                if (k < 4) roomL += y; else roomR += y;
            }
            roomL = Smear(diffuse[1], Smear(diffuse[0], roomL)); roomR = Smear(diffuse[3], Smear(diffuse[2], roomR));
            pos++;
            output[i * 2] = (outL + roomL * wet) * 0.7f;
            output[i * 2 + 1] = (outR + roomR * wet) * 0.7f;
        }
    }

    /// The bass channel is mixed 10 dB low on purpose, and players are meant to turn it up. Its own limiter keeps a big
    /// explosion from turning everything else down with it.
    float Lfe(float x)
    {
        x = deep[1].Run(deep[0].Run(x)) * 3.16f;
        lfeGain = Math.Min(1, lfeGain + 0.00005f);
        if (Math.Abs(x) * lfeGain > 1) lfeGain = 1 / Math.Abs(x);
        return x * lfeGain;
    }

    /// All-pass filter: blurs separate echoes into a smooth room sound.
    float Smear(float[] line, float x)
    {
        int at = pos % line.Length; float old = line[at], v = x + old * 0.5f;
        line[at] = v;
        return old - v * 0.5f;
    }
}

/// Microphone noise reduction in two stages:
/// 1. A spectral filter removes steady noise (fans, hum, hiss), even while you talk.
/// 2. A voice gate closes between words. It opens only for sound with a voice's regular pitch (or a sustained "s" or "sh")
///    that is about as loud as you, so key clicks and distant voices stay out. A short delay lets it open before the word starts.
public sealed class NoiseReducer
{
    const int N = 1024, Hop = 256, Bins = N / 2 + 1, Ahead = 2560, Blocks = 6, BlockHops = 40, HoldHops = 56;
    readonly float[] window = new float[N], inBuf = new float[N], outBuf = new float[N], re = new float[N], im = new float[N];
    readonly float[] smooth = new float[Bins], noise = new float[Bins], clean = new float[Bins], small = new float[N / 4];
    readonly float[][] lows = new float[Blocks][];
    readonly float[] delay = new float[Ahead];
    int fill, hops, delayPos, voicedRun, hissRun, hold, strongRun, sinceStrong = 10000;
    const int StayHops = 90; // ~0.5 s
    const float MinBass = -9;
    float gate, talker = -40;
    public volatile float Strength;
    /// The user's measured voice level in dB, or 0 if not measured. Without it, ENC estimates one as it goes.
    public volatile float VoiceLevel;
    /// How much bass the user's voice has against the rest of it, in dB, or 0 if not measured. A phone, a clap or a click
    /// has far less, so with this known only sound with enough bass opens the gate.
    public volatile float VoiceBass;
    float lowEnergy, midEnergy, hissTop, quiet; int sinceVoice = 10000; bool snap, known;
    volatile List<(float Level, float Bass)>? lesson;

    public void StartLesson() => lesson = new(2000);
    /// Returns the user's level in dB, or 0 if it didn't hear about a second of voice.
    public float EndLesson()
    {
        var l = lesson; lesson = null;
        if (l == null) return 0;
        lock (l)
        {
            if (l.Count < 150) return 0;
            float bass = l.Select(v => v.Bass).Order().ElementAt(l.Count / 4);
            VoiceBass = bass > MinBass ? bass : 0; // a mic without bass can't be judged this way
            return l.Select(v => v.Level).Order().ElementAt(l.Count * 7 / 10);
        }
    }
    /// 0 when the gate is shut, 1 when it is open.
    public float Gate => gate;
    /// Latest loudness (dB), pitch strength (0-1) and learned voice level (dB), for tests.
    public (float Level, float Pitch, float Talker) Heard;

    public NoiseReducer()
    {
        for (int i = 0; i < N; i++) window[i] = (float)Math.Sqrt(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N));
        for (int b = 0; b < Blocks; b++) { lows[b] = new float[Bins]; Array.Fill(lows[b], float.MaxValue); }
    }

    static float Gain(float db) => MathF.Pow(10, db / 20);

    public void Process(float[] x, int frames)
    {
        float s = Strength, shut = Gain(-60 * s);
        for (int i = 0; i < frames; i++)
        {
            inBuf[N - Hop + fill] = x[i];
            float y = delay[delayPos];
            delay[delayPos] = outBuf[fill];
            delayPos = (delayPos + 1) % Ahead;
            float want = hold > 0 ? 1 : 0;
            gate += (want - gate) * (want > gate || snap ? 0.004f : 0.0006f); // opens in ~5 ms, closes in ~35 ms, or at once for a clap
            x[i] = y * (shut + (1 - shut) * gate);
            if (++fill == Hop) { fill = 0; Block(s); }
        }
    }

    void Block(float strength)
    {
        for (int i = 0; i < N; i++) { re[i] = inBuf[i] * window[i]; im[i] = 0; }
        Fft(re, im);

        // Noise = the quietest each frequency has been in the last ~1.3 s. Speech always has gaps; noise doesn't.
        int slot = hops / BlockHops % Blocks;
        if (hops % BlockHops == 0) Array.Fill(lows[slot], float.MaxValue);
        float floor = Gain(-32 * strength), over = 1 + 0.7f * strength;
        for (int k = 0; k < Bins; k++)
        {
            float p = re[k] * re[k] + im[k] * im[k];
            smooth[k] = hops == 0 ? p : smooth[k] * 0.8f + p * 0.2f;
            if (smooth[k] < lows[slot][k]) lows[slot][k] = smooth[k];
            float low = float.MaxValue;
            for (int b = 0; b < Blocks; b++) low = Math.Min(low, lows[b][k]);
            noise[k] = low * 2f * over + 1e-12f;

            // Blending in the previous frame's result keeps leftover noise smooth instead of "watery".
            float now = Math.Max(p / noise[k] - 1, 0), snr = 0.94f * clean[k] / noise[k] + 0.06f * now;
            snr = Math.Max(snr, 0.25f * now);
            float g = strength == 0 ? 1 : Math.Max(floor, snr / (1 + snr));
            if (k < 2 && strength > 0) g = floor; // rumble below any voice
            clean[k] = g * g * p;
            re[k] *= g; im[k] *= g;
            if (k > 0 && k < N / 2) { re[N - k] = re[k]; im[N - k] = -im[k]; }
        }
        float low2 = 0, mid2 = 0;
        for (int k = 2; k < 86; k++) if (k < 7) low2 += clean[k]; else mid2 += clean[k]; // 90-300 Hz, then up to 4 kHz
        lowEnergy = lowEnergy * 0.85f + low2; midEnergy = midEnergy * 0.85f + mid2;
        hops++;
        for (int i = 0; i < N; i++) im[i] = -im[i];
        Fft(re, im);
        Array.Copy(outBuf, Hop, outBuf, 0, N - Hop);
        Array.Clear(outBuf, N - Hop, Hop);
        for (int i = 0; i < N; i++) { re[i] /= N; outBuf[i] += re[i] * window[i] / 2; }
        Array.Copy(inBuf, Hop, inBuf, 0, N - Hop);
        Listen(strength);
    }

    /// Decide from the cleaned sound whether the user is talking.
    void Listen(float strength)
    {
        float energy = 0;
        for (int i = 0; i < small.Length; i++) { small[i] = (re[i * 4] + re[i * 4 + 1] + re[i * 4 + 2] + re[i * 4 + 3]) / 4; energy += small[i] * small[i]; }
        float level = 10 * MathF.Log10(energy / small.Length + 1e-12f), pitch = 0;
        for (int lag = 30; lag <= 160; lag++) // 75-400 Hz
        {
            float xy = 0, xx = 1e-12f, yy = 1e-12f;
            for (int i = lag; i < small.Length; i++) { xy += small[i] * small[i - lag]; xx += small[i] * small[i]; yy += small[i - lag] * small[i - lag]; }
            pitch = Math.Max(pitch, xy / MathF.Sqrt(xx * yy));
        }
        Heard = (level, pitch, talker);
        float full = 1e-12f, edges = 0;
        for (int i = 1; i < N; i++) { full += re[i] * re[i]; float d = re[i] - re[i - 1]; edges += d * d; }
        bool treble = edges / full > 0.1f; // most energy above ~2.5 kHz
        full = 10 * MathF.Log10(full / N + 1e-12f);

        float bass = 10 * MathF.Log10((lowEnergy + 1e-9f) / (midEnergy + 1e-9f));
        float missing = VoiceBass == 0 ? 0 : Math.Max(0, Math.Min(VoiceBass, -2) - bass);
        bool close = missing < 8;
        if (lesson is { } notes && pitch > 0.55f && level > -60) lock (notes) notes.Add((level, bass));
        if (VoiceLevel < 0) { talker = VoiceLevel; known = true; }
        else if (known) { talker = -40; known = false; } // changed to a mic it wasn't taught on: start guessing afresh
        // When the level was measured: only sound close to it opens the gate. Quieter words pass for half a second after
        // that, but can't extend it themselves, or a TV in the next room would keep the gate open for good.
        float open = 10 - 4 * strength, margin = VoiceLevel < 0 ? (sinceStrong < StayHops ? 17 : open) : 19 - 5 * strength;
        float needed = Math.Max(-62, talker - margin);
        // The less bass, the louder it must be. A voice that has started may go on for a moment without.
        bool pitched = pitch > 0.55f && (close || sinceVoice < 30), voice = pitched && level > needed + (sinceVoice < 30 ? 0 : missing / 2);
        sinceVoice = voice && level > needed + missing / 2 && close ? 0 : sinceVoice + 1;
        voicedRun = voice ? voicedRun + 1 : 0;
        strongRun = pitched && level > talker - open ? strongRun + 1 : 0;
        sinceStrong = strongRun >= 3 ? 0 : sinceStrong + 1;
        // "s", "sh" and "f" have no pitch, but they last longer than a key click.
        // A clap lasts too, as an echo, but fades from the start.
        hissRun = treble && full > needed - 6 ? hissRun + 1 : 0;
        hissTop = hissRun <= 1 ? full : Math.Max(hissTop, full);
        bool hiss = hissRun >= 7 && (VoiceBass == 0 || full > hissTop - 8);
        quiet = sinceVoice < 12 ? full : Math.Min(quiet, full);
        if (voicedRun >= 3)
        {
            hold = HoldHops; // keeps soft word endings and short pauses
            talker += (level - talker) * (level > talker ? 0.12f : 0.01f);
        }
        else if (hiss) hold = Math.Max(hold, HoldHops / 2);
        // Something new, loud and almost without bass soon after a word is a clap. Quieter ones may be the user's own "t" or "k".
        else if (VoiceBass != 0 && missing > 12 && sinceVoice > 20 && full > talker - 12 && full > quiet + 9) { hold = 0; snap = true; }
        else if (hold > 0) hold--;
        // A voice that keeps being rejected may be the user speaking softly: slowly let it in.
        if (pitched && !voice && level > -62) talker = Math.Max(-55, talker - 0.0005f);
        if (strength == 0) hold = HoldHops;
        if (hold > 0) snap = false;
    }

    static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            float wr = MathF.Cos(-2 * MathF.PI / len), wi = MathF.Sin(-2 * MathF.PI / len);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                for (int k = i; k < i + len / 2; k++)
                {
                    int m = k + len / 2;
                    float tr = re[m] * cr - im[m] * ci, ti = re[m] * ci + im[m] * cr;
                    re[m] = re[k] - tr; im[m] = im[k] - ti; re[k] += tr; im[k] += ti;
                    (cr, ci) = (cr * wr - ci * wi, cr * wi + ci * wr);
                }
            }
        }
    }
}

/// Brings a quiet mic up to a normal speaking level, rounding off peaks instead of clipping them.
public static class MicLevel
{
    const float Normal = -24, MaxBoost = 18;
    /// measured: the user's voice level in dB, or 0 if unknown.
    public static float BoostFor(float measured) => measured < 0 ? Math.Clamp(Normal - measured, 0, MaxBoost) : 0;
    public static void Apply(float[] x, int frames, float db)
    {
        if (db <= 0) return;
        float g = MathF.Pow(10, db / 20);
        for (int i = 0; i < frames; i++)
        {
            float y = x[i] * g, a = Math.Abs(y);
            x[i] = a <= 0.6f ? y : Math.Sign(y) * (0.6f + 0.38f * MathF.Tanh((a - 0.6f) / 0.38f));
        }
    }
}

/// Settings for one voice effect. Zero means "off" for every field.
public record VoicePreset(string Name, float Semitones = 0, float RingHz = 0, float BassDb = 0, float LowCut = 0,
    float HighCut = 0, float Drive = 0, float EchoMs = 0, float EchoMix = 0, float ChorusMix = 0)
{
    /// Extra voices this many semitones from yours, and how loud they are.
    public float Harmony { get; init; }
    public float Harmony2 { get; init; }
    public float HarmonyMix { get; init; }
    /// Replaces the sound of the voice but keeps the words: a buzz at this pitch, or whispering if negative.
    public float BuzzHz { get; init; }
    public bool Chord { get; init; }
    /// Fast changes in loudness (0 to 1 deep) and in pitch.
    public float TremHz { get; init; }
    public float TremDepth { get; init; }
    public float WobbleHz { get; init; }
    public float WobbleMs { get; init; }
    /// Old game sound: repeat each sample this many times, and keep only this many bits.
    public int CrushHold { get; init; }
    public int CrushBits { get; init; }
    /// A very short echo fed back into itself, which rings like a pipe or a metal can.
    public float CombMs { get; init; }
    public float CombMix { get; init; }
    public float Reverb { get; init; }
    public float RoomSize { get; init; } = 1;
    /// Crackle that is only there while you talk.
    public float Hiss { get; init; }
}

/// Changes pitch by reading a delay line faster or slower. When the read point has to jump, it jumps by whole
/// periods of the voice (found by matching waveforms), so the splice can't be heard.
public sealed class PitchShifter
{
    const int Size = 8192, Mask = Size - 1, Near = 320, MinLag = 96, MaxLag = 960, Fade = 256;
    readonly float[] buf = new float[Size];
    int pos; double delay = Near + MaxLag / 2, oldDelay; int fade;

    float At(double d)
    {
        double at = pos - d; int n = (int)Math.Floor(at); float t = (float)(at - n);
        float a = buf[(n - 1) & Mask], b = buf[n & Mask], c = buf[(n + 1) & Mask], e = buf[(n + 2) & Mask];
        return b + 0.5f * t * (c - a + t * (2 * a - 5 * b + 4 * c - e + t * (3 * (b - c) + e - a)));
    }

    public float Run(float x, double ratio)
    {
        buf[++pos & Mask] = x;
        delay += 1 - ratio;
        if (fade > 0)
        {
            oldDelay += 1 - ratio;
            float w = (float)fade-- / Fade; w = w * w * (3 - 2 * w);
            return At(oldDelay) * w + At(delay) * (1 - w);
        }
        if (delay < Near) Jump(1, ratio); else if (delay > Near + MaxLag) Jump(-1, ratio);
        return At(delay);
    }

    void Jump(int direction, double ratio)
    {
        // Jump farther than the read point drifts during the cross-fade, or it would run out of room.
        int min = Math.Max(MinLag, (int)(Fade * Math.Abs(1 - ratio)) + 64);
        int from = pos - (int)delay, best = MaxLag / 2; float bestScore = -2;
        float Score(int lag, int step)
        {
            float xy = 0, xx = 1e-9f, yy = 1e-9f;
            for (int i = 0; i < Fade; i += step) { float a = buf[(from + i) & Mask], b = buf[(from + i - direction * lag) & Mask]; xy += a * b; xx += a * a; yy += b * b; }
            return xy / MathF.Sqrt(xx * yy);
        }
        for (int lag = min; lag <= MaxLag; lag += 4) { float q = Score(lag, 4); if (q > bestScore) { bestScore = q; best = lag; } }
        int mid = best; bestScore = -2;
        for (int lag = Math.Max(min, mid - 4); lag <= Math.Min(MaxLag, mid + 4); lag++) { float q = Score(lag, 1); if (q > bestScore) { bestScore = q; best = lag; } }
        oldDelay = delay; delay += direction * best; fade = Fade;
    }
}

/// Measures how loud the voice is in 16 bands and gives a buzz or a hiss that same shape, so it seems to talk.
sealed class Vocoder
{
    const int Bands = 16;
    static readonly double[] Notes = [1, 1.2599, 1.4983]; // a major chord
    readonly Biquad[] voice = new Biquad[Bands * 2], tone = new Biquad[Bands * 2];
    readonly float[] level = new float[Bands];
    readonly double[] turn = new double[3];
    readonly Random rnd = new(1);

    public Vocoder()
    {
        for (int b = 0; b < Bands * 2; b++) { double f = 110 * Math.Pow(7500 / 110.0, b / 2 / (Bands - 1.0)); voice[b].BandPass(f, 3.2); tone[b].BandPass(f, 3.2); }
    }

    public float Run(float x, float hz, bool chord)
    {
        float noise = (float)rnd.NextDouble() * 2 - 1, source = noise;
        if (hz > 0)
        {
            source = noise * 0.12f; // a little hiss, or "s" and "t" would vanish
            for (int k = 0; k < (chord ? 3 : 1); k++)
            {
                double step = hz * Notes[k] / Audio.Rate, t = turn[k] = (turn[k] + step) % 1, saw = 2 * t - 1;
                if (t < step) { double u = t / step; saw -= u + u - u * u - 1; } else if (t > 1 - step) { double u = (t - 1) / step; saw -= u * u + u + u + 1; } // round off the jump, which would whistle
                source += (float)saw * 0.7f;
            }
        }
        float sum = 0;
        for (int b = 0; b < Bands; b++)
        {
            float v = Math.Abs(voice[b * 2 + 1].Run(voice[b * 2].Run(x)));
            level[b] += (v - level[b]) * (v > level[b] ? 0.006f : 0.0016f);
            sum += tone[b * 2 + 1].Run(tone[b * 2].Run(source)) * level[b];
        }
        return sum * 8;
    }
}

public sealed class VoiceChanger
{
    static readonly int[] RoomLen = [1557, 1617, 1491, 1422];
    readonly PitchShifter pitch = new(), second = new(), third = new();
    readonly Random rnd = new(2);
    readonly float[] echo = new float[48000], chorus = new float[4096], wobble = new float[4096], comb = new float[4096], damp = new float[4];
    readonly float[][] room = [new float[4096], new float[4096], new float[4096], new float[4096]];
    Vocoder vocoder = new();
    Biquad bass, lowCut, highCut, highCut2;
    int ep, cp, at; double ring, lfo, tremble, sway;
    bool plain; float held, talk, gain = 1; double loudIn, loudOut;
    volatile VoicePreset preset = new("Normal");
    VoicePreset? applied;
    public void Set(VoicePreset p) => preset = p;

    public void Process(float[] x, int frames)
    {
        var p = preset;
        if (p != applied)
        {
            bass = default; lowCut = default; highCut = default; highCut2 = default; vocoder = new();
            foreach (var line in new[] { echo, chorus, wobble, comb, damp }.Concat(room)) Array.Clear(line);
            if (p.BassDb != 0) bass.LowShelf(220, p.BassDb);
            if (p.LowCut != 0) lowCut.HighPass(p.LowCut);
            if (p.HighCut != 0) { highCut.LowPass(p.HighCut); highCut2.LowPass(p.HighCut); }
            gain = 1; loudIn = loudOut = 1e-9; applied = p; plain = p == new VoicePreset(p.Name);
        }
        if (plain) { for (int i = 0; i < frames; i++) x[i] = Math.Clamp(x[i], -0.98f, 0.98f); return; }

        double before = Power(x, frames), ratio = Math.Pow(2, p.Semitones / 12), ratio2 = Math.Pow(2, p.Harmony / 12), ratio3 = Math.Pow(2, p.Harmony2 / 12);
        for (int i = 0; i < frames; i++, at++)
        {
            float s = x[i], own = s;
            if (p.Semitones != 0) s = pitch.Run(own, ratio);
            if (p.Harmony != 0) s += second.Run(own, ratio2) * p.HarmonyMix;
            if (p.Harmony2 != 0) s += third.Run(own, ratio3) * p.HarmonyMix;
            if (p.BuzzHz != 0) s = vocoder.Run(s, p.BuzzHz, p.Chord);
            if (p.RingHz != 0) { ring = (ring + p.RingHz / Audio.Rate) % 1; s *= (float)Math.Sin(2 * Math.PI * ring) * 1.3f; }
            if (p.WobbleMs != 0) { sway = (sway + p.WobbleHz / Audio.Rate) % 1; wobble[at & 4095] = s; s = Read(wobble, at - 2 - p.WobbleMs * 48 * (1 + Math.Sin(2 * Math.PI * sway))); }
            if (p.CombMix != 0) { s += Read(comb, at - p.CombMs * 48) * p.CombMix; comb[at & 4095] = s; }
            if (p.LowCut != 0) s = lowCut.Run(s);
            if (p.HighCut != 0) s = highCut2.Run(highCut.Run(s));
            if (p.BassDb != 0) s = bass.Run(s);
            if (p.CrushHold != 0) { if (at % p.CrushHold == 0) held = s; s = held; }
            if (p.CrushBits != 0) { float q = 1 << p.CrushBits; s = MathF.Round(s * q) / q; }
            if (p.Drive != 0) s = MathF.Tanh(s * p.Drive) / MathF.Sqrt(p.Drive);
            if (p.TremDepth != 0) { tremble = (tremble + p.TremHz / Audio.Rate) % 1; s *= 1 - p.TremDepth * (0.5f + 0.5f * (float)Math.Sin(2 * Math.PI * tremble)); }
            if (p.ChorusMix != 0) { chorus[cp & 4095] = s; lfo = (lfo + 0.9 / Audio.Rate) % 1; s += Read(chorus, cp - 900 - 250 * Math.Sin(2 * Math.PI * lfo)) * p.ChorusMix; cp++; }
            if (p.EchoMix != 0)
            {
                int d = (int)(p.EchoMs * 48); float e = echo[(ep - d + 48000) % 48000];
                echo[ep] = s + e * 0.45f; ep = (ep + 1) % 48000; s += e * p.EchoMix;
            }
            if (p.Reverb != 0)
            {
                float wet = 0;
                for (int k = 0; k < 4; k++) { float y = room[k][(at - (int)(RoomLen[k] * p.RoomSize)) & 4095]; damp[k] += (y - damp[k]) * 0.4f; room[k][at & 4095] = s * 0.5f + damp[k] * 0.8f; wet += k % 2 == 0 ? y : -y; }
                s = s * (1 - p.Reverb * 0.5f) + wet * p.Reverb;
            }
            if (p.Hiss != 0) { float a = Math.Abs(own); talk += (a - talk) * (a > talk ? 0.01f : 0.0002f); s += ((float)rnd.NextDouble() - 0.5f) * talk * p.Hiss * (rnd.Next(400) == 0 ? 25 : 1); }
            x[i] = s;
        }

        // Match the loudness of the plain voice, so no effect is a shock or a whisper. Learn only while there is speech.
        if (before > 1e-5) { double k = 1 - Math.Exp(-frames / (0.4 * Audio.Rate)); loudIn += (before - loudIn) * k; loudOut += (Power(x, frames) - loudOut) * k; }
        float want = (float)Math.Clamp(Math.Sqrt(loudIn / loudOut), 0.2, 6);
        for (int i = 0; i < frames; i++)
        {
            gain += (want - gain) * 0.0003f; float y = x[i] * gain, a = Math.Abs(y);
            x[i] = a <= 0.6f ? y : Math.Sign(y) * (0.6f + 0.38f * MathF.Tanh((a - 0.6f) / 0.38f));
        }
    }

    static double Power(float[] x, int n) { double e = 0; for (int i = 0; i < n; i++) e += x[i] * x[i]; return e / Math.Max(1, n); }
    static float Read(float[] line, double at) { int n = (int)Math.Floor(at); float t = (float)(at - n); return line[n & 4095] * (1 - t) + line[(n + 1) & 4095] * t; }
}
