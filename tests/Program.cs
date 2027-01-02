using HeadsetStudio;
int bad = 0;
void Check(string name, bool ok, string detail) { Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}"); if (!ok) bad++; }
const int R = 48000;
float[] Sine(double f, int n, float a = 0.1f) => Enumerable.Range(0, n).Select(i => a * (float)Math.Sin(2 * Math.PI * f * i / R)).ToArray();
float[] Stereo(float[] m) => m.SelectMany(v => new[] { v, v }).ToArray();
double Rms(IEnumerable<float> x) => Math.Sqrt(x.Average(v => (double)v * v));
double Db(double a, double b) => 20 * Math.Log10(a / b);
double Tone(float[] x, double f) { double c = 0, s = 0; for (int i = 0; i < x.Length; i++) { c += x[i] * Math.Cos(2 * Math.PI * f * i / R); s += x[i] * Math.Sin(2 * Math.PI * f * i / R); } return Math.Sqrt(c * c + s * s) * 2 / x.Length; }

{   var g = new float[15]; g[7] = 6; var eq = new Equalizer(); eq.SetGains(g);
    var x = Stereo(Sine(1000, R)); eq.Process(x, R); double at1k = Db(Rms(x.Skip(R)), Rms(Stereo(Sine(1000, R)).Skip(R)));
    var y = Stereo(Sine(100, R)); eq.Process(y, R); double at100 = Db(Rms(y.Skip(R)), Rms(Stereo(Sine(100, R)).Skip(R)));
    Check("EQ +6 dB at 1K", Math.Abs(at1k - 6) < 0.1 && Math.Abs(at100) < 0.3, $"1K {at1k:F2} dB, 100 Hz {at100:F2} dB");
    var flat = new Equalizer(); var z = Stereo(Sine(500, 4800)); var z0 = (float[])z.Clone(); flat.Process(z, 4800); Check("EQ flat is untouched", z.SequenceEqual(z0), "identical"); }
{   var x = Stereo(Sine(200, R, 3f)); new Limiter().Process(x, R); Check("Limiter", x.Max(Math.Abs) <= 0.971, $"peak {x.Max(Math.Abs):F3}"); }
foreach (var (ch, name) in new[] { (0, "front left"), (6, "side left"), (4, "back left") })
{   var x = new float[4800 * 8]; x[ch] = 1; var o = new float[4800 * 2]; new Surround().Process(x, 8, o, 4800);
    int First(int e) { for (int i = 0; i < 4800; i++) if (Math.Abs(o[i * 2 + e]) > 0.01) return i; return -1; }
    float P(int e) => Enumerable.Range(0, 200).Max(i => Math.Abs(o[i * 2 + e]));
    Check($"7.1 {name}", (ch == 0 || First(0) < First(1)) && P(0) > P(1), $"right ear {First(1) - First(0)} samples later, {Db(P(0), P(1)):F1} dB quieter peak"); }
{   // From behind, footsteps (3-7 kHz) must be duller than from the front, and stereo music or voices must stay even.
    double[] At(int[] on) => new[] { 1000.0, 5000 }.Select(f => { var t = Sine(f, R); var x = new float[R * 8]; foreach (int c in on) for (int i = 0; i < R; i++) x[i * 8 + c] = t[i]; var o = new float[R * 2]; new Surround { Size = 0 }.Process(x, 8, o, R); return Db(Rms(o.Skip(R)), Rms(t)); }).ToArray();
    var ahead = At([0]); var back = At([4]); var music = At([0, 1]); double diff = ahead[1] - ahead[0] - (back[1] - back[0]);
    Check("7.1 front and back differ", diff > 6 && Math.Abs(music[0] - music[1]) < 1.5, $"back is {diff:F1} dB duller, stereo music even within {Math.Abs(music[0] - music[1]):F1} dB"); }
for (int size = 0; size < 3; size++)
{   var rnd = new Random(1); var x = Enumerable.Range(0, R * 4).Select(_ => (float)rnd.NextDouble() * 0.4f - 0.2f).ToArray(); var o = new float[R * 4];
    new Surround { Size = size }.Process(x, 2, o, R * 2); Check($"7.1 stereo source, room {size}", o.All(float.IsFinite) && Math.Abs(Db(Rms(o), Rms(x))) < 6, $"level change {Db(Rms(o), Rms(x)):F1} dB"); }
{   var rnd = new Random(2); int n = R * 6; var noise = Enumerable.Range(0, n).Select(_ => (float)(rnd.NextDouble() - 0.5) * 0.02f).ToArray();
    var x = (float[])noise.Clone(); var t = Sine(440, n, 0.2f); bool Talk(int i) => (i / 12000) % 3 == 0 && i > R; for (int i = 0; i < n; i++) if (Talk(i)) x[i] += t[i];
    var before = (float[])x.Clone(); new NoiseReducer { Strength = 1 }.Process(x, n);
    bool Quiet(int i) => i > R * 2 && (i / 12000) % 3 == 2; bool Loud(int i) => i > R * 2 && Talk(i - 3000) && Talk(i + 3000);
    double cut = Db(Rms(x.Where((_, i) => Quiet(i))), Rms(before.Where((_, i) => Quiet(i)))), keep = Db(Rms(x.Where((_, i) => Loud(i))), Rms(before.Where((_, i) => Loud(i))));
    Check("ENC", cut < -10 && keep > -3, $"background {cut:F1} dB, voice {keep:F1} dB");
    var c = Sine(440, R); var c0 = (float[])c.Clone(); new NoiseReducer { Strength = 0 }.Process(c, R); Check("ENC at 0 is transparent", Math.Abs(Db(Rms(c.Skip(9600)), Rms(c0.Skip(9600)))) < 0.1, "level unchanged"); }
{   var v = new VoiceChanger(); v.Set(new("t", Semitones: 12)); var x = Sine(300, R); v.Process(x, R); var tail = x.Skip(4800).ToArray(); int cross = 0; for (int i = 1; i < tail.Length; i++) if (tail[i - 1] < 0 && tail[i] >= 0) cross++; double hz = cross * (double)R / tail.Length; Check("Pitch up one octave", Math.Abs(hz - 600) < 30, $"300 Hz became {hz:F0} Hz"); }
foreach (var p in Presets.Voices.SelectMany(g => g.Voices))
{   var v = new VoiceChanger(); v.Set(p); var x = Sine(220, R, 0.2f).Zip(Sine(880, R, 0.1f), (a, b) => a + b).ToArray(); v.Process(x, R); double r = Rms(x.Skip(9600)); Check($"Voice {p.Name}", x.All(float.IsFinite) && r > 0.02 && x.Max(Math.Abs) <= 0.98, $"rms {r:F3}, peak {x.Max(Math.Abs):F2}"); }
{   // The 7.1 demo, through the effect: each speaker must be heard on its own side, evenly left and right, and duller from behind.
    (double Side, double High) Hear(string name) { var x = SurroundDemo.Render([[name]], 0.5f); int n = x.Length / 8; var o = new float[n * 2]; new Surround { Size = 0 }.Process(x, 8, o, n);
        double l = Rms(o.Where((_, i) => i % 2 == 0)), r = Rms(o.Where((_, i) => i % 2 == 1)); var hp = new Biquad(); hp.HighPass(3500); return (Db(r, l), Db(Rms(o.Where((_, i) => i % 2 == 0).Zip(o.Where((_, i) => i % 2 == 1), (a, b) => hp.Run(a + b))), l + r)); }
    var h = new[] { "FL", "C", "FR", "SL", "SR", "RL", "RR" }.ToDictionary(k => k, Hear);
    Check("7.1 demo sides", h["FR"].Side > 2 && h["SR"].Side > 5 && h["RR"].Side > 2 && Math.Abs(h["C"].Side) < 0.5 && new[] { "F", "S", "R" }.All(k => Math.Abs(h[k + "L"].Side + h[k + "R"].Side) < 1), string.Join(", ", h.Select(k => $"{k.Key} {k.Value.Side:+0.0;-0.0}")) + " dB to the right");
    Check("7.1 demo behind is duller", h["FR"].High - h["RR"].High > 4, $"{h["FR"].High - h["RR"].High:F1} dB less treble"); }

{   // New headsets, with made-up devices so nothing real is switched. Each look is one check, about 3 seconds.
    AudioDevice Usb(string name, string port = "1") => new(name + port, name, true);
    List<AudioDevice> Outs(params string[] on) => [new("r", "Speakers (Realtek High Definition Audio)"), Usb("Speakers (USB2.0 Speaker)"), .. on.Select(n => Usb($"Speakers ({n})"))];
    List<AudioDevice> Ins(params string[] on) => [new("w", "Microphone (Iriun Webcam)"), Usb("Microphone (USB Microphone)"), .. on.Select(n => Usb($"Microphone ({n})"))];
    (Engine E, Settings S, List<string> Switched) New(params string[] taught) { var s = new Settings { NeverSave = true, CableSeen = true }; foreach (var t in taught) s.Voices[$"Microphone ({t})"] = new(-40, 0); var e = new Engine(s); var l = new List<string>(); e.Switched += l.Add; return (e, s, l); }
    void Look(Engine e, int times, params string[] on) { for (int i = 0; i < times; i++) e.FindDevices(Outs(on), Ins(on)); }
    string On(Engine e) => $"{e.Headset?.Name} + {e.Mic?.Name}";
    Check("Headset: names", Headsets.Product("Speakers (5- COSMIC V)") == "COSMIC V" && Headsets.Product("Headset (WH-1000XM4 Hands-Free AG Audio)") == "WH-1000XM4" && Headsets.Product("Headphones (WH-1000XM4 Stereo)") == "WH-1000XM4", "port numbers and Bluetooth endings ignored");
    var (e, s, l) = New(); Look(e, 1); Check("Headset: speakers, webcam and desk mic aren't one", e.Headset == null && e.Offer == null, "no headset, no question");
    Look(e, 12, "A"); Check("Headset: the first one is used by itself", On(e) == "Speakers (A) + Microphone (A)" && e.Offer == null, On(e));
    Look(e, 1, "A", "B"); bool asked = e.Offer?.Name == "B" && On(e) == "Speakers (A) + Microphone (A)"; Look(e, 5, "A", "B"); Check("Headset: a new one is asked about, not taken", asked && e.Offer?.Name == "B" && l.Count == 0, $"still {On(e)}");
    e.Use(e.Offer!); Look(e, 12, "A", "B"); Check("Headset: Use it", On(e) == "Speakers (B) + Microphone (B)" && e.Offer == null, On(e));
    Look(e, 12, "B"); Look(e, 1, "A", "B"); Check("Headset: a known one takes over when plugged in", On(e) == "Speakers (A) + Microphone (A)" && l.SequenceEqual(["A"]), On(e));
    Look(e, 12, "A", "B"); Check("Headset: and stays", On(e) == "Speakers (A) + Microphone (A)" && l.Count == 1, On(e));
    Look(e, 5, "B"); bool lent = On(e) == "Speakers (B) + Microphone (B)"; Look(e, 12, "A", "B"); Check("Headset: unplugging uses the other until it's back", lent && On(e) == "Speakers (A) + Microphone (A)", On(e));
    Look(e, 1, "A"); Look(e, 1, "A", "B"); Check("Headset: a loose cable doesn't switch", On(e) == "Speakers (A) + Microphone (A)", On(e));
    Look(e, 12, "A"); Look(e, 1); Look(e, 1, "B"); Look(e, 3, "A", "B"); Check("Headset: waking from sleep doesn't switch", On(e) == "Speakers (A) + Microphone (A)" && l.Count == 1, On(e));
    Look(e, 12, "A"); Look(e, 1, "A", "C"); e.Decline(e.Offer!); Look(e, 12, "A"); Look(e, 3, "A", "C"); Check("Headset: No thanks is remembered", e.Offer == null && On(e) == "Speakers (A) + Microphone (A)", On(e));
    e.Use(e.HeadsetOf(e.Outputs.First(o => o.Name.Contains("(C)")))!); Look(e, 1, "A", "C"); Check("Headset: can still be picked in Settings", On(e) == "Speakers (C) + Microphone (C)", On(e));
    e.FindDevices([new("new id", "Speakers (3- C)", true)], [new("new mic", "Microphone (3- C)", true)]); Check("Headset: found again in another USB port", e.Headset?.Id == "new id" && e.Mic?.Id == "new mic" && s.HeadsetId == "new id" && s.MicId == "new mic", On(e));
    (e, s, l) = New(); Look(e, 12, "A"); s.MicId = "Microphone (USB Microphone)1"; s.MicName = null; Look(e, 1, "A", "B"); e.Use(e.Offer!); Look(e, 2, "A", "B"); Check("Headset: a desk mic stays chosen", On(e) == "Speakers (B) + Microphone (USB Microphone)", On(e));
    (e, s, l) = New("A", "B"); s.HeadsetId = "Speakers (B)1"; s.MicId = "Microphone (B)1"; Look(e, 12, "A", "B"); Check("Headset: updating keeps the choice and doesn't ask about taught ones", e.Offer == null && On(e) == "Speakers (B) + Microphone (B)" && l.Count == 0, On(e)); }

{   // LFE: 10 dB over the center, only deep sound, and a full-scale boom doesn't turn the rest down.
    float[] Play(params (int Ch, double Hz, float A)[] on) { var x = new float[R * 16]; foreach (var (c, f, a) in on) for (int i = 0; i < R * 2; i++) x[i * 8 + c] += a * (float)Math.Sin(2 * Math.PI * f * i / R); var o = new float[R * 4]; new Surround { Size = 0 }.Process(x, 8, o, R * 2); new Limiter().Process(o, R * 2); return o.Where((_, i) => i % 2 == 0).Skip(R).ToArray(); }
    double over = Db(Rms(Play((3, 50, 0.05f))), Rms(Play((2, 50, 0.05f)))), high = Db(Rms(Play((3, 1000, 0.05f))), Rms(Play((3, 50, 0.05f))));
    Check("LFE is as loud as it should be", over is > 8 and < 11 && high < -30, $"{over:F1} dB over the center, 1K {high:F0} dB");
    double alone = Tone(Play((6, 2000, 0.1f)), 2000), boom = Tone(Play((6, 2000, 0.1f), (3, 50, 1f)), 2000);
    Check("LFE boom leaves footsteps alone", Math.Abs(Db(boom, alone)) < 1, $"{Db(boom, alone):F1} dB");
    var d = SurroundDemo.Render([["LFE"], ["C"]], 0.5f); var heard = new float[d.Length / 4]; new Surround { Size = 1 }.Process(d, 8, heard, d.Length / 8); int half = R * 3 / 2;
    Check("LFE demo", Enumerable.Range(0, half).All(i => Enumerable.Range(0, 8).All(c => c == 3 || d[i * 8 + c] == 0)) && heard.Take(half * 2).Max(Math.Abs) is > 0.25f and < 0.9f, $"peak {heard.Take(half * 2).Max(Math.Abs):F2}, and nothing in the other speakers"); }

{   // Game / Chat, with made-up programs.
    var saved = new Dictionary<string, float>(); int saves = 0; var b = new Balance(saved, () => saves++);
    var game = new FakeApp("game") { Volume = 0.8f }; var chat = new FakeApp("discord", true) { Volume = 1 }; FakeApp[] all = [game, chat];
    b.Apply(all, 0); Check("Balance: even touches nothing", saves == 0 && saved.Count == 0 && game.Volume == 0.8f, "nothing saved");
    b.Apply(all, 4); Check("Balance: chat louder", Math.Abs(Db(game.Volume, 0.8) + 12) < 0.1 && chat.Volume == 1 && saved["game"] == 0.8f, $"game {Db(game.Volume, 0.8):F0} dB, chat untouched");
    b.Apply(all, -2); Check("Balance: game louder", game.Volume == 0.8f && Math.Abs(Db(chat.Volume, 1) + 6) < 0.1 && !saved.ContainsKey("game"), $"chat {Db(chat.Volume, 1):F0} dB, game back to normal");
    for (int i = 0; i < 200; i++) b.Apply(all, i % 21 - 10); b.Apply(all, 0); Check("Balance: always comes back exactly", game.Volume == 0.8f && chat.Volume == 1 && saved.Count == 0, $"{game.Volume} and {chat.Volume} after 200 turns");
    b.Apply(all, 6); float quiet = game.Volume; b.Apply([chat], 0); bool kept = saved.ContainsKey("game"); var again = new FakeApp("game") { Volume = quiet }; b.Apply([again, chat], 0);
    Check("Balance: a program that closed while quiet is put back", kept && again.Volume == 0.8f && saved.Count == 0, $"{quiet:F2} to {again.Volume}");
    b.Apply([again], 6); var afterCrash = new Balance(saved, () => { }); var third = new FakeApp("game") { Volume = again.Volume }; afterCrash.Apply([third], 6); bool same = third.Volume == again.Volume; afterCrash.Apply([third], 0); Check("Balance: put back after a crash", same && third.Volume == 0.8f, $"{third.Volume}");
    var mixer = new FakeApp("music") { Volume = 1 }; b.Apply([mixer], 1); mixer.Volume = 0.3f; b.Apply([mixer], 1); b.Apply([mixer], 0); Check("Balance: a change in Windows is kept", Math.Abs(mixer.Volume - 0.3 / Balance.Gain(1, false)) < 0.01, $"{mixer.Volume:F2}");
    b.Apply([new FakeApp("gone") { Broken = true }, chat], -10); Check("Balance: a closing program doesn't stop the rest", chat.Volume is > 0.02f and < 0.05f, $"chat {Db(chat.Volume, 1):F0} dB at the end, never silent");
    string P(string exe) => @"{0.0.0.00000000}.{x}|\Device\HarddiskVolume3\Apps\" + exe + "%b{00000000-0000-0000-0000-000000000000}";
    Check("Balance: knows chat programs", new[] { "Discord.exe", "DiscordPTB.exe", "ts3client_win64.exe", "ms-teams.exe" }.All(e => AppSound.IsChat(P(e))) && !new[] { "cs2.exe", "brave.exe", "DiscordGame.exe", "Spotify.exe" }.Any(e => AppSound.IsChat(P(e))), "Discord, TeamSpeak, Teams; not games or browsers"); }
{   string? No(int mods, int key) => new Shortcut(mods, key).Problem;
    Check("Shortcut: safe keys", No(0, 0x77) == null && No(0, 0x65) == null && No(6, 'M') == null && No(3, 'M') == null && No(1, 'M') == null, "F8, Num 5, Ctrl+Shift+M, Ctrl+Alt+M, Alt+M");
    Check("Shortcut: keys others need", new[] { (0, (int)'W'), (4, 'W'), (2, 'C'), (0, 0x20), (0, 0x0D), (1, 0x73), (0, 0x7B), (8, 'M') }.All(k => No(k.Item1, k.Item2) != null), "W, Shift+W, Ctrl+C, Space, Enter, Alt+F4, F12, Win+M refused");
    Check("Shortcut: names", $"{new Shortcut(6, 'M')} {new Shortcut(0, 0x77)} {new Shortcut(0, 0x65)} {new Shortcut(2, 0x6B)}" == "Ctrl+Shift+M F8 Num 5 Ctrl+Num +", $"{new Shortcut(6, 'M')}, {new Shortcut(0, 0x77)}, {new Shortcut(0, 0x65)}, {new Shortcut(2, 0x6B)}");
    var kept = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(new Settings { Shortcuts = { ["Mute"] = new(6, 'M') }, AppVolumes = { ["a"] = 0.8f } }))!; Check("Shortcut: saved and loaded", kept.Shortcuts["Mute"] == new Shortcut(6, 'M') && kept.AppVolumes["a"] == 0.8f, $"{kept.Shortcuts["Mute"]}");
    Check("Shortcut: beep", Cue.Render(true).Max(Math.Abs) is > 0.05f and <= 0.121f && Math.Abs(Cue.Render(false)[^1]) < 0.01, $"peak {Cue.Render(true).Max(Math.Abs):F2}"); }

if (args.Contains("--idle"))
{   // Cost of each stage while sound plays and after it stops, before and after TinyIsZero.
    foreach (bool fix in new[] { false, true })
    {   if (fix) Pipeline.TinyIsZero();
        void Cost(string name, Action<float[], int> run, int ch) { var rnd = new Random(3); double[] ms = new double[2]; for (int part = 0; part < 2; part++) { var w = new System.Diagnostics.Stopwatch(); for (int k = 0; k < 600; k++) { var x = new float[480 * ch]; if (part == 0) for (int i = 0; i < x.Length; i++) x[i] = rnd.NextSingle() * 0.2f - 0.1f; w.Start(); run(x, 480); w.Stop(); } ms[part] = w.Elapsed.TotalMilliseconds / 60; } Console.WriteLine($"  {(fix ? "after " : "before")} {name,-14} sound {ms[0]:F1}%  silence {ms[1]:F1}% of one core"); }
        for (int warm = 0; warm < 1; warm++) { var eq = new Equalizer(); eq.SetGains(Enumerable.Repeat(4f, 15).ToArray()); Cost("EQ", (x, n) => eq.Process(x, n), 2); var su = new Surround(); var o = new float[960]; Cost("7.1", (x, n) => su.Process(x, 8, o, n), 8); var ro = new VoiceChanger(); ro.Set(Presets.Voice("Robot")); Cost("Robot voice", (x, n) => ro.Process(x, n), 1); var ca = new VoiceChanger(); ca.Set(Presets.Voice("Cathedral")); Cost("Cathedral", (x, n) => ca.Process(x, n), 1); var nr = new NoiseReducer { Strength = 1 }; Cost("ENC", (x, n) => nr.Process(x, n), 1); } } }
if (args.Contains("--claps"))
{   // Claps, clicks and a phone, at several loudnesses: how often does each get through, in silence, just after talking and during it?
    string dir = args[Array.IndexOf(args, "--claps") + 1]; float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(dir, f)); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); int c = Math.Min(BitConverter.ToInt32(b, at + 4), b.Length - at - 8) / 2; return Enumerable.Range(0, c).Select(i => BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f).ToArray(); }
    foreach (var (who, mine, other) in new[] { ("man", "talk.wav", "tv.wav"), ("woman", "tv.wav", "talk.wav") }) foreach (bool useBass in new[] { false, true })
    {
    var me = Wav(mine); float a = (float)(0.05 / Rms(me.Where(v => Math.Abs(v) > 0.01))); me = me.Take(R * 10).Select(v => v * a).ToArray(); var teach = new NoiseReducer(); teach.StartLesson(); teach.Process((float[])me.Clone(), me.Length); float lvl = teach.EndLesson(), bass = teach.VoiceBass;
    int end = 0; for (int i = 0; i < R * 3; i++) if (Math.Abs(me[i]) > 0.01) end = i; var word = me.Take(end + 480).ToArray();
    var rnd = new Random(12); float[] Peak(float[] x, double p) { float g = (float)(p / x.Max(Math.Abs)); return x.Select(v => v * g).ToArray(); } float top = me.Max(Math.Abs);
    float[] Clap() { int m = R / 3; var o = new float[m]; var f = new Biquad(); f.BandPass(900 + rnd.NextDouble() * 1600, 1.2); double room = 0.05 + rnd.NextDouble() * 0.05; for (int i = 0; i < m; i++) { double t = i / (double)R; o[i] = f.Run((float)((rnd.NextDouble() * 2 - 1) * (Math.Exp(-t / 0.006) + 0.12 * Math.Exp(-t / room)))) ; } return o; }
    float[] Click() { var o = new float[R / 8]; foreach (int s in new[] { 0, (int)(R * (0.06 + rnd.NextDouble() * 0.03)) }) { double f = 2500 + rnd.NextDouble() * 2500; for (int i = 0; s + i < o.Length; i++) { double t = i / (double)R; o[s + i] += (float)((Math.Sin(2 * Math.PI * f * t) * 0.6 + rnd.NextDouble() - 0.5) * Math.Exp(-t / 0.0025)); } } return o; }
    float[] Small(float[] x) { var h = new Biquad(); h.HighPass(500); var l = new Biquad(); l.LowPass(7000); return x.Select(v => l.Run(h.Run(v))).ToArray(); } // a phone's speaker
    var tv = Small(Wav(other)); double[] notes = [262, 330, 392, 523, 440, 349]; var tune = Small(Enumerable.Range(0, R * 4).Select(i => { double t = i / (double)R, f = notes[(int)(t * 4) % 6]; return (float)(Math.Exp(-(t * 4 % 1) * 2) * (Math.Sin(6.283 * f * t) + 0.5 * Math.Sin(6.283 * 2 * f * t) + 0.4 * Math.Sin(6.283 * f / 2 * t)) + (rnd.NextDouble() - 0.5) * Math.Exp(-(t * 2 % 1) * 20)); }).ToArray());
    double meRms = Rms(me.Where(v => Math.Abs(v) > 0.01));
    float[] Piece(float[] x, int len, double db) { int s = rnd.Next(x.Length - len); var p = x.Skip(s).Take(len).ToArray(); float g = (float)(meRms * Math.Pow(10, db / 20) / (Rms(x.Where(v => Math.Abs(v) > 0.01)))); return p.Select(v => v * g).ToArray(); }
    var kinds = new (string, Func<float[]>)[] { ("clap, as loud as you", () => Peak(Clap(), top)), ("clap, 3x louder", () => Peak(Clap(), Math.Min(0.95, top * 3))), ("mouse click", () => Peak(Click(), top * 0.4)), ("phone talking -6 dB", () => Piece(tv, R * 2, -6)), ("phone talking -12 dB", () => Piece(tv, R * 2, -12)), ("phone music -6 dB", () => Piece(tune, R * 2, -6)), ("phone music -12 dB", () => Piece(tune, R * 2, -12)) };
    const int D = 1024 + 2560; { var y = me.Concat(new float[D]).ToArray(); for (int i = 0; i < y.Length; i++) y[i] += (float)(rnd.NextDouble() - 0.5) * 0.0006f; new NoiseReducer { Strength = 1, VoiceLevel = lvl, VoiceBass = useBass ? bass : 0 }.Process(y, y.Length); int sp = 0, lost = 0; for (int i = R; i + 480 < me.Length; i += 480) { double c0 = Rms(me.Skip(i).Take(480)); if (c0 > 0.005) { sp++; if (Rms(y.Skip(i + D).Take(480)) < c0 / 2) lost++; } }
        Console.WriteLine($"  {who}, bass {(useBass ? bass.ToString("F1") : "not used")}: {100.0 * lost / sp:F1}% of speech weakened"); }
    Console.WriteLine($"  taught level {lvl:F0} dB. 'Heard' = comes out less than 20 dB below how it went in.");
    foreach (var (name, make) in kinds)
    {   string line = $"  {name,-22}";
        foreach (var (when, wait) in new[] { ("silence", 1.5), ("0.2 s after talking", 0.2) })
        {   int heard = 0, tries = 12; double kept = 0;
            var jobs = Enumerable.Range(0, tries).Select(_ => { var s = make(); var x = new float[R / 2 + word.Length + (int)(R * wait) + s.Length + D + R / 5]; for (int i = 0; i < x.Length; i++) x[i] = (float)(rnd.NextDouble() - 0.5) * 0.0006f; for (int i = 0; i < word.Length; i++) x[R / 2 + i] += word[i]; int at = R / 2 + word.Length + (int)(R * wait); for (int i = 0; i < s.Length; i++) x[at + i] += s[i]; return (s, x, at); }).ToArray();
            foreach (double db in jobs.AsParallel().WithDegreeOfParallelism(4).Select(q => { var (s, x, at) = q; double pin = Rms(x.Skip(at).Take(s.Length)); new NoiseReducer { Strength = 1, VoiceLevel = lvl, VoiceBass = useBass ? bass : 0 }.Process(x, x.Length); return Db(Rms(x.Skip(at + D).Take(s.Length)) + 1e-9, pin); }).ToArray()) { kept += Math.Pow(10, db / 10); if (db > -20) heard++; }
            if (useBass && (name.StartsWith("clap") || name.StartsWith("mouse"))) Check($"ENC blocks {name}, {when}, {who}", heard <= (name.StartsWith("mouse") && wait < 1 ? 6 : 1), $"{heard} of {tries} got through"); line += $"  {when}: heard {heard,2}/{tries} ({10 * Math.Log10(kept / tries),4:F0} dB)"; }
        Console.WriteLine(line); } } }
if (args.Contains("--voices"))
{   Pipeline.TinyIsZero(); // as on the real audio thread
   // Every mic effect on recorded speech: as loud as the plain voice, silent when you are, light, and not a copy of another one.
    string dir = args[Array.IndexOf(args, "--voices") + 1]; var b = File.ReadAllBytes(Path.Combine(dir, "talk.wav")); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); int cnt = Math.Min(BitConverter.ToInt32(b, at + 4), b.Length - at - 8) / 2;
    var dry = Enumerable.Range(0, Math.Min(cnt, R * 8)).Select(i => BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f).ToArray(); float up = (float)(0.063 / Rms(dry)); dry = dry.Select(v => v * up).ToArray();
    float[] Say(VoicePreset p, out double ms) { var v = new VoiceChanger(); v.Set(p); var x = dry.Concat(new float[R * 8]).ToArray(); var o = new float[x.Length]; var buf = new float[480]; var w = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i + 480 <= x.Length; i += 480) { Array.Copy(x, i, buf, 0, 480); v.Process(buf, 480); Array.Copy(buf, 0, o, i, 480); } ms = w.Elapsed.TotalMilliseconds / (x.Length / (double)R) / 10; return o; }
    // A picture of the sound while there is speech: 40 bands every 10 ms, in dB.
    var talking = Enumerable.Range(0, dry.Length / 480).Select(k => Rms(dry.Skip(k * 480).Take(480)) > 0.01).ToArray();
    double[] Picture(float[] x) { var all = new List<double>(); for (int k = 0; k < 40; k++) { var f = new Biquad(); f.BandPass(80 * Math.Pow(100, k / 39.0), 9); double e = 0; for (int i = 0; i < dry.Length; i++) { float y = f.Run(x[i]); e += y * y; if (i % 480 == 479) { if (talking[i / 480]) all.Add(10 * Math.Log10(e / 480 + 1e-7)); e = 0; } } } return all.ToArray(); }
    double Apart(double[] a, double[] c) => a.Zip(c, (p, q) => Math.Abs(p - q)).Average();
    var pics = new List<(string Name, double[] Pic)> { ("Normal", Picture(Say(Presets.Normal, out _))) }; Say(Presets.Voice("Robot"), out _);
    // How far apart two versions of one effect are that nobody would call different: half a semitone.
    double same = new[] { 4f, 9f, -4f }.Average(st => Apart(Picture(Say(new("a", Semitones: st), out _)), Picture(Say(new("b", Semitones: st + 0.5f), out _)))); Console.WriteLine($"half a semitone is {same:F1} dB apart");
    foreach (var p in Presets.Voices.SelectMany(g => g.Voices))
    {   var o = Say(p, out double cpu); double lvl = Db(Rms(o.Take(dry.Length).Skip(R)), Rms(dry.Skip(R))), rest = 20 * Math.Log10(Rms(o.Skip(dry.Length + R * 7)) + 1e-9); var pic = Picture(o); var near = pics.MinBy(q => Apart(q.Pic, pic)); double gap = Apart(near.Pic, pic); pics.Add((p.Name, pic));
        Check($"Effect {p.Name}", Math.Abs(lvl) < 3.5 && rest < -70 && gap > same * 1.15 && cpu < 3 && o.All(float.IsFinite), $"level {lvl:+0.0;-0.0} dB, after 7 s of silence {rest:F0} dB, CPU {cpu:F2}% of one core, closest to {near.Name} ({gap:F1} dB apart), peak {o.Max(Math.Abs):F2}");
        if (args.Contains("--save")) { using var w = new BinaryWriter(File.Create(Path.Combine(dir, "fx " + p.Name + ".wav"))); int n = dry.Length + R; w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(R); w.Write(R * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2); for (int i = 0; i < n; i++) w.Write((short)(o[i] * 32767)); } } }
if (args.Contains("--demo"))
{   // Plays the demo at volume 0, so nothing is heard, and checks that the speakers light up in order and on time.
    var seen = new List<string>(); var w = System.Diagnostics.Stopwatch.StartNew(); var over = new ManualResetEventSlim(); var times = new List<double>();
    using (new SurroundDemo(Audio.DefaultId(Audio.Render)!, SurroundDemo.Around, now => { lock (seen) { seen.Add(string.Join("+", now)); times.Add(w.Elapsed.TotalSeconds); } if (now.Length == 0) over.Set(); }, 0)) over.Wait(20000);
    Check("Demo plays in order", seen.SequenceEqual(SurroundDemo.Around.Select(a => string.Join("+", a)).Append("")), string.Join(" ", seen) + $"(end {times[^1]:F1} s)");
    over.Reset(); w.Restart(); var d2 = new SurroundDemo(Audio.DefaultId(Audio.Render)!, SurroundDemo.Around, now => { if (now.Length == 0) over.Set(); }, 0); Thread.Sleep(700); d2.Dispose(); over.Wait(3000); Check("Demo stops", w.ElapsedMilliseconds < 1000, $"stopped after {w.ElapsedMilliseconds} ms (asked at 700)");
    over.Reset(); using (new SurroundDemo("no such device", SurroundDemo.Around, now => { if (now.Length == 0) over.Set(); }, 0)) Check("Demo without a speaker", over.Wait(3000), "ends quietly"); }

if (args.Contains("--devices"))
{   // Quiet: a -60 dBFS tone goes to the virtual speaker, and what the pipeline sends to the headset is silence.
    var outs = Audio.List(Audio.Render); var ins = Audio.List(Audio.Capture);
    var fx = outs.First(d => d.Name.Contains("FxSound")); var hs = outs.First(d => d.Name.Contains("WHG05")); var mic = ins.First(d => d.Name.Contains("WHG05"));
    Console.WriteLine($"channels: FxSound {Audio.MixChannels(fx.Id)}, headset {Audio.MixChannels(hs.Id)}, mic {Audio.MixChannels(mic.Id)}; volume fx {Audio.GetVolume(fx.Id):F2} hs {Audio.GetVolume(hs.Id):F2} mic {Audio.GetVolume(mic.Id):F2}");
    long got = 0; float pk = 0;
    using (var p = new Pipeline(fx.Id, true, Audio.MixChannels(fx.Id), [hs.Id], (i, ch, o, n) => { for (int k = 0; k < n; k++) { pk = Math.Max(pk, Math.Abs(i[k * ch])); } got += n; Array.Clear(o, 0, n * 2); }))
    {   var th = new Thread(() => { var s = new Sink(fx.Id); double ph = 0; var b = new float[960]; var sw = System.Diagnostics.Stopwatch.StartNew(); long sent = 0; while (sw.ElapsedMilliseconds < 2000) { while (sent < sw.ElapsedMilliseconds * 48 + 960) { for (int i = 0; i < 480; i++) { ph += 440.0 / R; b[i * 2] = b[i * 2 + 1] = 0.001f * (float)Math.Sin(2 * Math.PI * ph); } s.Push(b, 480); sent += 480; } s.Pump(); Thread.Sleep(2); } s.Stop(); }); th.Start(); th.Join();
        Check("Virtual speaker -> headset stream", p.Error == null && got > R && pk > 0.0002, $"error={p.Error ?? "none"}, {got} frames, input peak {pk:F5} (sent 0.00100)"); }
    var def = Audio.DefaultId(Audio.Render)!; Audio.SetDefault(def); Check("Default-device switch call (set to itself)", Audio.DefaultId(Audio.Render) == def, "accepted, unchanged");
    long m = 0;
    using (var p = new Pipeline(mic.Id, false, 1, [hs.Id], (i, ch, o, n) => { m += n; Array.Clear(o, 0, n * 2); })) { Thread.Sleep(1500); Check("Headset mic stream (audio discarded)", p.Error == null && m > R / 2, $"error={p.Error ?? "none"}, {m} frames"); }
}
if (args.Contains("--sinks"))
{   // Can a muted physical output stand in for a virtual speaker? Plays a -60 dBFS tone and reads it back.
    float Peak(string id, float vol, bool mute)
    {   float pk = 0; bool m0 = Audio.GetMute(id); float v0 = Audio.GetVolume(id);
        try { Audio.SetMute(id, mute); Audio.SetVolume(id, vol);
            using var p = new Pipeline(id, true, 2, [], (i, ch, o, n) => { for (int k = 0; k < n; k++) pk = Math.Max(pk, Math.Abs(i[k * ch])); });
            var th = new Thread(() => { var s = new Sink(id); double ph = 0; var b = new float[960]; var sw = System.Diagnostics.Stopwatch.StartNew(); long sent = 0; while (sw.ElapsedMilliseconds < 700) { while (sent < sw.ElapsedMilliseconds * 48 + 960) { for (int i = 0; i < 480; i++) { ph += 440.0 / R; b[i * 2] = b[i * 2 + 1] = 0.001f * (float)Math.Sin(2 * Math.PI * ph); } s.Push(b, 480); sent += 480; } s.Pump(); Thread.Sleep(2); } s.Stop(); }); th.Start(); th.Join(); if (p.Error != null) Console.WriteLine("   " + p.Error); }
        finally { Audio.SetVolume(id, v0); Audio.SetMute(id, m0); }
        return pk; }
    foreach (var d in Audio.List(Audio.Render).Where(d => !d.Name.Contains("WHG05") && d.Id != Audio.DefaultId(Audio.Render)))
        try { Console.WriteLine($"{d.Name}: channels {Audio.MixChannels(d.Id)}, was muted {Audio.GetMute(d.Id)}; muted@100% {Peak(d.Id, 1, true):F5}, muted@30% {Peak(d.Id, .3f, true):F5}, open@30% {(d.Name.Contains("FxSound") ? Peak(d.Id, .3f, false) : -1):F5}"); } catch (Exception e) { Console.WriteLine($"{d.Name}: {e.Message}"); }
}
if (args.Contains("--livebass"))
{   // Run while the app is processing with the Bass preset: quiet 50 Hz tone into the default device, measured at the headset.
    var hs = Audio.List(Audio.Render).First(d => d.Name.Contains("WHG05")); var def = Audio.DefaultId(Audio.Render)!;
    var rec = new List<float>();
    using (var p = new Pipeline(hs.Id, true, 2, [], (i, ch, o, n) => { lock (rec) for (int k = 0; k < n; k++) rec.Add(i[k * ch]); }))
    {   var th = new Thread(() => { var s = new Sink(def); double ph = 0; var b = new float[960]; var sw = System.Diagnostics.Stopwatch.StartNew(); long sent = 0; while (sw.ElapsedMilliseconds < 2500) { while (sent < sw.ElapsedMilliseconds * 48 + 960) { for (int i = 0; i < 480; i++) { ph += 50.0 / R; b[i * 2] = b[i * 2 + 1] = 0.001f * (float)Math.Sin(2 * Math.PI * ph); } s.Push(b, 480); sent += 480; } s.Pump(); Thread.Sleep(2); } s.Stop(); }); th.Start(); th.Join(); }
    var mid = rec.Skip(R).Take(R).ToArray(); double db = Db(Tone(mid, 50), 0.001);
    Check("Live: tone reaches headset with Bass boost", def != hs.Id && db > 5 && db < 14, $"{db:F1} dB at 50 Hz, route muted {Audio.GetMute(def)}");
    float v0 = Audio.GetVolume(hs.Id); Audio.SetVolume(def, v0 - 0.1f); Thread.Sleep(400); float v1 = Audio.GetVolume(hs.Id); Audio.SetVolume(def, v0); Thread.Sleep(400);
    Check("Live: Windows volume moves the headset", Math.Abs(v1 - v0 + 0.1f) < 0.03 && Math.Abs(Audio.GetVolume(hs.Id) - v0) < 0.02, $"{v0:F2} -> {v1:F2} -> {Audio.GetVolume(hs.Id):F2}");
}
if (args.Contains("--unmute-fx")) { var f = Audio.List(Audio.Render).First(d => d.Name.Contains("FxSound")); Audio.SetMute(f.Id, false); Thread.Sleep(2500); }
if (args.Contains("--mics"))
{   // Loudness only; nothing is stored. Runs every microphone and VB-CABLE's input at once for a few seconds.
    Console.WriteLine($"default mic: {Audio.List(Audio.Capture).FirstOrDefault(d => d.Id == Audio.DefaultId(Audio.Capture))?.Name}");
    var probes = Audio.List(Audio.Capture).Select(d => (d, false)).Concat(Audio.List(Audio.Render).Where(d => d.Name.Contains("CABLE")).Select(d => (d, true))).Select(t =>
    {   var pk = new float[1]; var sum = new double[2]; var p = new Pipeline(t.d.Id, t.Item2, 2, [], (i, ch, o, n) => { for (int k = 0; k < n * ch; k++) { pk[0] = Math.Max(pk[0], Math.Abs(i[k])); sum[0] += i[k] * i[k]; } sum[1] += n * ch; }); return (t.d, loop: t.Item2, pk, sum, p); }).ToList();
    Thread.Sleep(5000);
    foreach (var x in probes) { x.p.Dispose(); Console.WriteLine($"  {(x.loop ? "sent into" : "mic      ")} {x.d.Name}: mute={Audio.GetMute(x.d.Id)} vol={Audio.GetVolume(x.d.Id):F2} frames={x.sum[1] / 2} peak={x.pk[0]:F5} rms={Math.Sqrt(x.sum[0] / Math.Max(1, x.sum[1])):F5} err={x.p.Error}"); }
}
if (args.Contains("--virtualmic"))
{   // The real engine, headset mic -> ENC off, Kid voice -> VB-CABLE. Loudness only; nothing is stored.
    using var en = new Engine(new Settings { Voice = "Kid", CableSeen = true }); en.FindDevices(); en.Update(new float[15]); Thread.Sleep(500); en.FindDevices(); en.Update(new float[15]);
    var outp = Audio.List(Audio.Capture).First(d => d.Name.Contains("CABLE Output")); float pk = 0; double sq = 0; long cnt = 0;
    using (var p = new Pipeline(outp.Id, false, 2, [], (i, ch, o, n) => { for (int k = 0; k < n * ch; k++) { pk = Math.Max(pk, Math.Abs(i[k])); sq += i[k] * i[k]; cnt++; } })) Thread.Sleep(4000);
    Check("Headset mic reaches CABLE Output", pk > 0.0005 && en.MicStatus.Contains("CABLE Output"), $"via {en.VirtualMic?.Name}, peak {pk:F5}, rms {Math.Sqrt(sq / Math.Max(1, cnt)):F5}; status: {en.MicStatus}"); }
if (args.Contains("--reclaim"))
{   var was = Audio.DefaultId(Audio.Render)!;
    using (var en = new Engine(new Settings { EqOn = true, CableSeen = true })) { en.FindDevices(); en.Update(new float[15]); Audio.SetDefault(en.Headset!.Id); en.Update(new float[15]);
        Check("EQ takes the default speaker back", Audio.DefaultId(Audio.Render) == en.VirtualSpeaker!.Id && en.PlayStatus.StartsWith("Processing"), en.PlayStatus); }
    Check("Default speaker restored afterwards", Audio.DefaultId(Audio.Render) == was, "same as before"); }
if (args.Contains("--quality"))
{   // Dropouts: headset mic -> VB-CABLE for 6 s, sending silence so nobody hears the test.
    foreach (var d in Audio.List(Audio.Capture).Where(d => d.Name.Contains("WHG05") || d.Name.Contains("CABLE"))) Console.WriteLine($"  format {d.Name}: {Audio.Format(d.Id)}");
    foreach (var d in Audio.List(Audio.Render).Where(d => d.Name.Contains("WHG05") || d.Name.Contains("CABLE"))) Console.WriteLine($"  format {d.Name}: {Audio.Format(d.Id)}");
    var mic = Audio.List(Audio.Capture).First(d => d.Name.Contains("WHG05")); var cab = Audio.List(Audio.Render).First(d => d.Name.Contains("CABLE In") && Audio.CanPlay(d.Id));
    var re = new List<float>(48000 * 20); int g0 = Sink.Glitches;
    using (var p = new Pipeline(mic.Id, false, 1, [cab.Id], (i, ch, o, n) => { for (int k = 0; k < n; k++) re.Add(i[k]); Array.Clear(o, 0, n * 2); }))
    { Thread.Sleep(5000); int g1 = Sink.Glitches; Thread.Sleep(12000); Check("Mic path has no gaps", Sink.Glitches == g1, $"{g1 - g0} while settling (5 s), then {Sink.Glitches - g1} in 12 s"); }
    foreach (var (lo, hi) in new[] { (50, 300), (300, 3000), (3000, 7500), (8500, 15000), (16000, 22000) })
    {   var h = new Biquad(); var h2 = new Biquad(); var l = new Biquad(); var l2 = new Biquad(); h.HighPass(lo); h2.HighPass(lo); l.LowPass(hi); l2.LowPass(hi); var y = re.Select(v => l2.Run(l.Run(h2.Run(h.Run(v))))).ToArray(); Console.WriteLine($"  raw mic {lo}-{hi} Hz: {20 * Math.Log10(Rms(y.Skip(4800)) + 1e-9):F0} dB"); }
}
if (args.Contains("--speakergaps"))
{   // PC sound path: spare output -> headset, sending silence.
    var from = Audio.List(Audio.Render).First(d => d.Name.Contains("HDMI")); var hs = Audio.List(Audio.Render).First(d => d.Name.Contains("WHG05")); bool run = true;
    var th = new Thread(() => { var c = Audio.Open(from.Id, 2, false); var r = Audio.Service<IAudioRenderClient>(c); c.Start(); while (run) { c.GetCurrentPadding(out var pad); uint w = 1920 - Math.Min(1920, pad); if (w > 0) { r.GetBuffer(w, out _); r.ReleaseBuffer(w, 2); } Thread.Sleep(3); } c.Stop(); }); th.Start();
    using (var p = new Pipeline(from.Id, true, 2, [hs.Id], (i, ch, o, n) => Array.Clear(o, 0, n * 2)))
    { int g0 = Sink.Glitches; Thread.Sleep(5000); int g1 = Sink.Glitches; Thread.Sleep(12000); Check("PC sound path has no gaps", Sink.Glitches == g1 && p.Error == null, $"{g1 - g0} while settling (5 s), then {Sink.Glitches - g1} in 12 s {p.Error}"); }
    run = false; th.Join();
}
if (args.Contains("--mono"))
    for (int size = 0; size < 3; size++)
    {   var lv = new List<double>(); foreach (var f in new[] { 100, 250, 500, 1000, 1800, 2500, 4000, 6000, 9000, 12000 }) { var x = Stereo(Sine(f, R)); var o = new float[R * 2]; new Surround { Size = size }.Process(x, 2, o, R); lv.Add(Db(Rms(o.Skip(R)), Rms(x.Skip(R)))); }
        Check($"7.1 keeps vocals natural, room {size}", lv.Max() - lv.Min() < 3, $"{lv.Min():F1} to {lv.Max():F1} dB across 100 Hz-12 kHz"); }
if (args.Contains("--clean"))
{   // How much junk each stage adds to a voice-like tone (harmonics of 150 Hz with syllables), in dB below the voice. Higher is cleaner.
    int n = R * 6; float[] Voice(double f0) { var x = new float[n]; for (int h = 1; h <= 25; h++) for (int i = 0; i < n; i++) x[i] += (float)(0.12 / h * Math.Sin(2 * Math.PI * f0 * h * i / R + h * h)); return x; }
    double Clean(float[] x, double f0) { var w = x.Skip(R * 2).Take(R * 2).ToArray(); double inTone = 0; for (int h = 1; h <= 25; h++) { double a = Tone(w, f0 * h); inTone += a * a / 2; } double all = Math.Pow(Rms(w), 2); return 10 * Math.Log10(inTone / Math.Max(1e-12, all - inTone)); }
    foreach (float st in new[] { 6f, 4f, -4f, -8f }) { double r = Math.Pow(2, st / 12.0), f0 = 150; var v = new VoiceChanger(); v.Set(new("t", Semitones: st)); var x = Voice(f0); v.Process(x, n); double best = -99; for (double d = -0.004; d <= 0.004; d += 0.0002) best = Math.Max(best, Clean(x, f0 * r * (1 + d))); Console.WriteLine($"  pitch {st:+0;-0}: voice-to-junk {best:F1} dB"); }
    foreach (float str in new[] { 0.5f, 0.7f, 1f })
    {   var rnd = new Random(5); var noise = Enumerable.Range(0, n).Select(_ => (float)(rnd.NextDouble() - 0.5) * 0.02f).ToArray(); var voice = Voice(150); for (int i = 0; i < n; i++) { double syl = Math.Max(0, Math.Sin(2 * Math.PI * 2.5 * i / R)); voice[i] *= (float)(i < R ? 0 : syl * 0.6); }
        float[] Run(float[] a) { var c = (float[])a.Clone(); new NoiseReducer { Strength = str }.Process(c, n); return c; }
        var mix = voice.Zip(noise, (a, b) => a + b).ToArray(); var o = Run(mix); const int D = 512; double best = -99, lvl = 0;
        for (int d = D - 256; d <= D + 256; d += 1) { double e = 0, v2 = 0; for (int i = R * 2; i < n - 1000; i += 7) { double q = o[i + d] - voice[i]; e += q * q; v2 += voice[i] * voice[i]; } double sn = 10 * Math.Log10(v2 / e); if (sn > best) { best = sn; lvl = d; } }
        double inp = 20 * Math.Log10(Rms(voice.Skip(R * 2)) / Rms(noise.Skip(R * 2))); 
        // unevenness of the leftover noise ("watery" sound): spread of 10 ms levels in the silent gaps
        var gaps = new List<double>(); for (int i = R * 2; i < n - 2000; i += 480) if (Enumerable.Range(i - 2400, 2880).All(k => voice[k] == 0)) gaps.Add(20 * Math.Log10(Rms(o.Skip(i).Take(480)) + 1e-9));
        Console.WriteLine($"  ENC {str:P0}: voice accuracy {best:F1} dB (input {inp:F1}), delay {lvl / 48:F1} ms, gap level {gaps.DefaultIfEmpty().Average():F0} dB +-{Math.Sqrt(gaps.Select(q => Math.Pow(q - gaps.Average(), 2)).DefaultIfEmpty().Average()):F1}"); }
}
if (args.Contains("--enc"))
{   // Real (synthesised) speech with 1.5 s pauses, mixed with different backgrounds.
    string dir = args[Array.IndexOf(args, "--enc") + 1];
    float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(dir, f)); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); int len = Math.Min(BitConverter.ToInt32(b, at + 4), b.Length - at - 8) / 2; var o = new float[len]; for (int i = 0; i < len; i++) o[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f; return o; }
    var talk = Wav("talk.wav"); var tv = Wav("tv.wav"); int n = talk.Length + R; talk = new float[R].Concat(talk).ToArray();
    double sp = Rms(talk.Where(v => Math.Abs(v) > 0.01)); float Scale(float[] x, double db) => (float)(sp * Math.Pow(10, db / 20) / Rms(x)); for (int i = 0; i < n; i++) talk[i] *= (float)(0.05 / sp); sp = 0.05;
    var rnd = new Random(3); float lp = 0; var fan = Enumerable.Range(0, n).Select(i => { lp += 0.05f * ((float)rnd.NextDouble() - 0.5f - lp); return lp + 0.02f * (float)Math.Sin(2 * Math.PI * 120 * i / R); }).ToArray();
    var keys = new float[n]; for (int t = R / 2; t < n - 3000; t += 6000 + rnd.Next(5000)) { double fr = 1800 + rnd.Next(2500); for (int i = 0; i < 2400; i++) keys[t + i] += (float)(Math.Exp(-i / 250.0) * (Math.Sin(2 * Math.PI * fr * i / R) + rnd.NextDouble() - 0.5)); }
    var room = Enumerable.Range(0, n).Select(i => tv[i % tv.Length]).ToArray();
    double kp = keys.Max(Math.Abs); var beds = new (string, float[], float)[] { ("quiet room", new float[n], 0), ("fan -15 dB", fan, Scale(fan, -15)), ("keyboard", keys, (float)(0.06 / kp)), ("TV voice -25 dB", room, Scale(room, -25)) };
    foreach (float str in new[] { 0.7f, 1f }) foreach (var (name, bed, k) in beds)
    {   var x = talk.Zip(bed, (p, q) => p + q * k).ToArray(); var o = new float[n + 4000]; Array.Copy(x, o, n); var nr = new NoiseReducer { Strength = str }; nr.Process(o, o.Length);
        const int D = 1024 + 2560; double before = 0, after = 0; int quiet = 0, speech = 0, lost = 0; var where = new List<string>();
        for (int i = R * 4; i + 480 < n - D; i += 480) // after the first phrase, which teaches it the user's level
        {   double Lv(float[] a, int s0) { double e = 0; for (int j = 0; j < 480; j++) e += a[s0 + j] * a[s0 + j]; return Math.Sqrt(e / 480); }
            double c = Lv(talk, i); bool silent = Enumerable.Range(-40, 45).All(q => i + q * 480 < 0 || i + q * 480 + 480 > n || Lv(talk, i + q * 480) < 1e-4);
            if (silent) { before += Math.Pow(Lv(x, i), 2); after += Math.Pow(Lv(o, i + D), 2); quiet++; } else if (c > 0.005) { speech++; if (Lv(o, i + D) < c / 2) { lost++; if (k == 0) where.Add($"{i / (double)R:F2}({Db(c, 0.05):F0}>{Db(Lv(o, i + D), 0.05):F0})"); } } }
        if (k == 0 && where.Count > 0) Console.WriteLine("   weak at s: " + string.Join(" ", where));
        double cut = 10 * Math.Log10((after + 1e-14) / (before + 1e-14)); bool ok = (k == 0 || cut < (str == 1 ? -35 : -28)) && lost < speech * (name.StartsWith("fan") ? 0.08 : 0.05); // a loud fan hides some soft consonants
        if (args.Contains("--dbg") && k > 0 && name.StartsWith("TV")) { var n2 = new NoiseReducer { Strength = str }; var c2 = (float[])x.Clone(); var one = new float[4800]; var line = ""; for (int i = 0; i + 4800 <= n; i += 4800) { Array.Copy(c2, i, one, 0, 4800); n2.Process(one, 4800); line += $"{(Rms(talk.Skip(i).Take(4800)) > 0.003 ? "T" : ".")}{n2.Gate * 9:F0} "; } Console.WriteLine("   dbg " + line); }
        Check($"ENC {str:P0}, {name}", ok, $"{(k == 0 ? "" : $"background {cut:F0} dB in pauses, ")}speech frames weakened {100.0 * lost / speech:F1}% of {speech}"); }
}
{   var x = Sine(300, R, 0.01f * 1.414f); MicLevel.Apply(x, R, MicLevel.BoostFor(-40)); double lv = 20 * Math.Log10(Rms(x)); var loud = Sine(300, R, 0.5f); MicLevel.Apply(loud, R, 16); var same = Sine(300, R); var was = (float[])same.Clone(); MicLevel.Apply(same, R, MicLevel.BoostFor(0));
    Check("Quiet mic is raised", Math.Abs(lv + 24) < 0.5 && loud.Max(Math.Abs) <= 0.981 && same.SequenceEqual(was), $"-40 dB became {lv:F0} dB, loudest peak {loud.Max(Math.Abs):F2}, unknown level left alone"); }
if (args.Contains("--taught"))
{   // After "Teach ENC my voice": a background voice alone must stay out from the start, and the user must still get in.
    string dir = args[Array.IndexOf(args, "--taught") + 1];
    float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(dir, f)); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); int len = (b.Length - at - 8) / 2; var o = new float[len]; for (int i = 0; i < len; i++) o[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f; return o; }
    var me = Wav("talk.wav"); var tv = Wav("tv.wav"); float a = (float)(0.05 / Rms(me.Where(v => Math.Abs(v) > 0.01))), c = (float)(0.05 * Math.Pow(10, -20 / 20.0) / Rms(tv)); me = me.Select(v => v * a).ToArray(); tv = tv.Select(v => v * c).ToArray();
    var t = new NoiseReducer { Strength = 0.7f }; t.StartLesson(); var l = me.Take(R * 5).ToArray(); t.Process(l, l.Length); float lvl = t.EndLesson(), bass = t.VoiceBass;
    foreach (float str in new[] { 0.7f, 1f }) { var nr = new NoiseReducer { Strength = str, VoiceLevel = lvl, VoiceBass = bass }; var x = (float[])tv.Clone(); nr.Process(x, x.Length); double cut = Db(Rms(x.Skip(R)), Rms(tv.Skip(R))); var y = (float[])me.Clone(); nr.Process(y, y.Length); double keep = Db(Rms(y), Rms(me)); int sp2 = 0, lost2 = 0; for (int i = R; i + 480 + 3584 < me.Length; i += 480) { double c0 = Rms(me.Skip(i).Take(480)); if (c0 > 0.005) { sp2++; if (Rms(y.Skip(i + 3584).Take(480)) < c0 / 2) lost2++; } }
        Check($"Taught ENC {str:P0}", lvl < 0 && cut < -25 && keep > -1.5 && lost2 < sp2 * 0.08, $"learned {lvl:F0} dB; TV voice only 20 dB below you {cut:F0} dB, your voice {keep:F1} dB, {100.0 * lost2 / sp2:F1}% of speech weakened"); }
}
if (args.Contains("--room"))
{   // The user's actual room, measured live: loudness before and after ENC. Nothing is stored.
    var mic = Audio.List(Audio.Capture).First(d => d.Name.Contains("WHG05")); foreach (float str in new[] { 0.7f, 1f })
    {   var nr = new NoiseReducer { Strength = str }; double a2 = 0, b2 = 0; long c = 0, open = 0, seen = 0;
        using (var p = new Pipeline(mic.Id, false, 1, [], (i, ch, o, n) => { double a1 = 0; for (int k = 0; k < n; k++) a1 += i[k] * i[k]; nr.Process(i, n); seen += n; if (seen < 2 * R) return; for (int k = 0; k < n; k++) b2 += i[k] * i[k]; a2 += a1; c += n; if (nr.Gate > 0.5) open += n; })) Thread.Sleep(7000);
        Console.WriteLine($"  your room, ENC {str:P0}: {10 * Math.Log10(a2 / c + 1e-14):F0} dB -> {10 * Math.Log10(b2 / c + 1e-14):F0} dB, gate open {100.0 * open / c:F0}% of the time"); }
}
if (args.Contains("--levels"))
{   // Loudness statistics only; nothing is stored. Also checks whether the mic is hearing the headset's own sound.
    var mic = Audio.List(Audio.Capture).First(d => d.Name.Contains("WHG05")); var hs = Audio.List(Audio.Render).First(d => d.Name.Contains("WHG05"));
    var nr = new NoiseReducer { Strength = 1 }; var lv = new List<(float, float, float)>(); var m = new List<double>(); var h = new List<double>(); var raw = new Biquad(); raw.HighPass(90);
    using (var q = new Pipeline(hs.Id, true, 2, [], (i, ch, o, n) => { double e = 0; for (int k = 0; k < n * ch; k++) e += i[k] * i[k]; h.Add(10 * Math.Log10(e / (n * ch) + 1e-12)); }))
    using (var p = new Pipeline(mic.Id, false, 1, [], (i, ch, o, n) => { double e = 0; for (int k = 0; k < n; k++) { var v = raw.Run(i[k]); e += v * v; } m.Add(10 * Math.Log10(e / n + 1e-12)); nr.Process(i, n); lv.Add(nr.Heard); })) Thread.Sleep(15000);
    string Pct(IEnumerable<double> x) { var a = x.Skip(150).Order().ToArray(); return a.Length == 0 ? "no sound" : string.Join(" ", new[] { .05, .25, .5, .75, .95, .995 }.Select(t => $"{a[(int)(t * (a.Length - 1))]:F0}")); }
    Console.WriteLine($"  percentiles 5/25/50/75/95/99.5"); Console.WriteLine($"  mic raw dB:     {Pct(m)}"); Console.WriteLine($"  mic cleaned dB: {Pct(lv.Select(v => (double)v.Item1))}"); Console.WriteLine($"  pitch x100:     {Pct(lv.Select(v => v.Item2 * 100.0))}"); Console.WriteLine($"  headset dB:     {Pct(h)}  ({h.Count} packets)"); Console.WriteLine($"  learned voice:  {lv[^1].Item3:F0} dB");
    int c = Math.Min(m.Count, h.Count); if (c > 500) { double best = 0; int at = 0; for (int d = -30; d <= 30; d++) { var a = m.Skip(100 + d).Take(c - 200).ToArray(); var b = h.Skip(100).Take(c - 200).ToArray(); double ma = a.Average(), mb = b.Average(), ab = 0, aa = 1e-9, bb = 1e-9; for (int i = 0; i < a.Length; i++) { ab += (a[i] - ma) * (b[i] - mb); aa += Math.Pow(a[i] - ma, 2); bb += Math.Pow(b[i] - mb, 2); } double r = ab / Math.Sqrt(aa * bb); if (r > best) { best = r; at = d; } } Console.WriteLine($"  mic follows headset sound: {best:F2} (1 = exactly)"); }
}
if (args.Contains("--cablequality"))
{   // Very quiet steady tone (-60 dB) through VB-CABLE, checked for breaks, distortion and level. Loudness and tone data only.
    var outp = Audio.List(Audio.Capture).First(d => d.Name.Contains("CABLE Output"));
    foreach (var d in Audio.List(Audio.Capture).Concat(Audio.List(Audio.Render)).Where(d => d.Name.Contains("CABLE"))) Console.WriteLine($"  {d.Name}: {Audio.Format(d.Id)}, volume {Audio.GetVolume(d.Id):F2}, mute {Audio.GetMute(d.Id)}, can open {(d.Name.Contains("Output") ? "-" : Audio.CanPlay(d.Id).ToString())}");
    foreach (var into in Audio.List(Audio.Render).Where(d => d.Name.Contains("CABLE In") && Audio.CanPlay(d.Id)))
    {   var rec = new List<float>(R * 9); int g0 = Sink.Glitches; const double F = 1000;
        using (var p = new Pipeline(outp.Id, false, 2, [], (i, ch, o, n) => { lock (rec) for (int k = 0; k < n; k++) rec.Add(i[k * ch]); }))
        {   var th = new Thread(() => { var s = new Sink(into.Id); double ph = 0; var b = new float[960]; var sw = System.Diagnostics.Stopwatch.StartNew(); long sent = 0; while (sw.ElapsedMilliseconds < 7000) { while (sent < sw.ElapsedMilliseconds * 48 + 960) { for (int i = 0; i < 480; i++) { ph += F / R; b[i * 2] = b[i * 2 + 1] = 0.001f * (float)Math.Sin(2 * Math.PI * ph); } s.Push(b, 480); sent += 480; } s.Pump(); Thread.Sleep(2); } s.Stop(); }); th.Start(); th.Join(); }
        // Follow the tone's phase every 10 ms: a jump means samples were lost or repeated.
        double last = 0; int jumps = 0, frames = 0; var amp = new List<double>(); for (int f = R * 2; f + 480 < Math.Min(rec.Count, R * 6); f += 480) { double c = 0, q = 0; for (int i = 0; i < 480; i++) { double w = 2 * Math.PI * F * (f + i) / R; c += rec[f + i] * Math.Cos(w); q += rec[f + i] * Math.Sin(w); } double ph = Math.Atan2(c, q), dph = Math.IEEERemainder(ph - last, 2 * Math.PI); if (frames++ > 0 && Math.Abs(dph) > 0.3) jumps++; last = ph; amp.Add(Math.Sqrt(c * c + q * q) / 240); }
        Console.WriteLine($"  via {into.Name}: {jumps} breaks in {frames / 100.0:F1} s, level {20 * Math.Log10(amp.DefaultIfEmpty(1e-9).Average() / 0.001):F1} dB, own gaps {Sink.Glitches - g0}"); }
}
if (args.Contains("--tonepath"))
{   // Same quiet tone through several routes. The sender writes to the device directly, so only the route itself is judged.
    unsafe List<float> Route(string into, string from, bool loop, int bufMs)
    {   var rec = new List<float>(R * 8); bool run = true;
        var th = new Thread(() => { var c = Audio.Open(into, 2, false); var r = Audio.Service<IAudioRenderClient>(c); double ph = 0; uint fill = (uint)(bufMs * 48); bool started = false; while (run) { c.GetCurrentPadding(out var pad); if (pad < fill) { uint w = fill - pad; r.GetBuffer(w, out var p); var o = (float*)p; for (int i = 0; i < w; i++) { ph += 18000.0 / R; o[i * 2] = o[i * 2 + 1] = 0.001f * (float)Math.Sin(2 * Math.PI * ph); } r.ReleaseBuffer(w, 0); } if (!started) { c.Start(); started = true; } Thread.Sleep(2); } c.Stop(); }) { Priority = ThreadPriority.Highest }; th.Start();
        using (var p = new Pipeline(from, loop, 2, [], (i, ch, o, n) => { for (int k = 0; k < n; k++) rec.Add(i[k * ch]); })) Thread.Sleep(5000);
        run = false; th.Join(); return rec; }
    string Judge(List<float> rec)
    {   var d = new List<double>(); var am = new List<double>(); double last = 0; for (int f = R; f + 480 < Math.Min(rec.Count, R * 4); f += 480) { double c = 0, q = 0; for (int i = 0; i < 480; i++) { double w = 2 * Math.PI * 18000 * (f + i) / R, v = rec[f + i] * (1 - Math.Cos(2 * Math.PI * i / 480)); c += v * Math.Cos(w); q += v * Math.Sin(w); } double ph = Math.Atan2(c, q); d.Add(Math.IEEERemainder(ph - last, 2 * Math.PI)); last = ph; am.Add(20 * Math.Log10(Math.Sqrt(c * c + q * q) / 240 / 0.001 + 1e-6)); }
        if (d.Count < 50) return "no signal"; d.RemoveAt(0); var bad = d.Select((v, i) => (v, i)).Where(t => Math.Abs(t.v) > 0.3).ToArray(); return $"{bad.Length} breaks in {d.Count / 100.0:F1} s, median drift {d.Order().ElementAt(d.Count / 2):F4} rad, level min/median {am.Min():F1}/{am.Order().ElementAt(am.Count / 2):F1} dB, spacing(10 ms units) {string.Join(",", bad.Zip(bad.Skip(1), (x, y) => y.i - x.i).Take(14))} sizes {string.Join(",", bad.Take(8).Select(t => t.v.ToString("F1")))}"; }
    var outs = Audio.List(Audio.Render); var co = Audio.List(Audio.Capture).First(d => d.Name.Contains("CABLE Output")).Id; var hd = outs.First(d => d.Name.Contains("HDMI")).Id;
    Console.WriteLine($"  control (HDMI loopback, 20 ms): {Judge(Route(hd, hd, true, 20))}");
    string App(string id) // the app's own Sink, fed in 10 ms packets like a real mic
    {   var rec = new List<float>(R * 8); bool run = true; var th = new Thread(() => { var s = new Sink(id); double ph = 0; var b = new float[960]; var sw = System.Diagnostics.Stopwatch.StartNew(); long sent = 0; while (run) { while (sent < sw.Elapsed.TotalSeconds * R) { for (int i = 0; i < 480; i++) { ph += 18000.0 / R; b[i * 2] = b[i * 2 + 1] = 0.001f * (float)Math.Sin(2 * Math.PI * ph); } s.Push(b, 480); sent += 480; } s.Pump(); Thread.Sleep(2); } s.Stop(); }) { Priority = ThreadPriority.Highest }; th.Start();
        using (var p = new Pipeline(co, false, 2, [], (i, ch, o, n) => { for (int k = 0; k < n; k++) rec.Add(i[k * ch]); })) Thread.Sleep(5000); run = false; th.Join(); return Judge(rec); }
    foreach (var c in outs.Where(d => d.Name.Contains("CABLE In") && Audio.CanPlay(d.Id))) Console.WriteLine($"  CABLE via the app's Sink: {App(c.Id)}");
    var hp = outs.First(d => d.Name.Contains("WHG05")); Console.WriteLine($"  control (headset, 20 ms): {Judge(Route(hp.Id, hp.Id, true, 20))}");
    foreach (var c in outs.Where(d => d.Name.Contains("CABLE In") && Audio.CanPlay(d.Id))) { foreach (int ms in new[] { 20, 20, 30, 40, 60, 80 }) Console.WriteLine($"  {c.Name} -> CABLE Output, {ms} ms: {Judge(Route(c.Id, co, false, ms))}"); }
}
if (args.Contains("--livecable"))
{   // Statistics on what Discord receives, next to the raw mic. Nothing is stored.
    var co = Audio.List(Audio.Capture).First(d => d.Name.Contains("CABLE Output")); var mc = Audio.List(Audio.Capture).First(d => d.Name.Contains("WHG05"));
    List<float> A = new(R * 14), B = new(R * 14);
    using (var p = new Pipeline(co.Id, false, 1, [], (i, ch, o, n) => { for (int k = 0; k < n; k++) A.Add(i[k]); }))
    using (var q = new Pipeline(mc.Id, false, 1, [], (i, ch, o, n) => { for (int k = 0; k < n; k++) B.Add(i[k]); })) Thread.Sleep(12000);
    foreach (var (name, x) in new[] { ("raw mic", B), ("to Discord", A) })
    {   var lv = new List<double>(); int holes = 0, loudFrames = 0; for (int i = 0; i + 480 <= x.Count; i += 480) { double e = 0; for (int k = 0; k < 480; k++) e += x[i + k] * x[i + k]; lv.Add(10 * Math.Log10(e / 480 + 1e-12)); }
        int run = 0; for (int i = 2400; i + 2400 < x.Count; i++) { if (x[i] == 0) run++; else { if (run is >= 24 and < 4800) { int f = i / 480; if (lv[Math.Max(0, f - run / 480 - 2)] > -45 && lv[Math.Min(lv.Count - 1, f + 1)] > -45) holes++; } run = 0; } }
        loudFrames = lv.Count(v => v > -40); var srt = lv.Order().ToArray(); int flips = 0; bool open = false; foreach (var v in lv) { bool now = v > -50; if (now != open) { flips++; open = now; } }
        Console.WriteLine($"  {name}: {x.Count / (double)R:F1} s, level 5/50/95/max {srt[srt.Length / 20]:F0}/{srt[srt.Length / 2]:F0}/{srt[srt.Length * 95 / 100]:F0}/{srt[^1]:F0} dB, peak {x.Max(Math.Abs):F2}, near-clipped {100.0 * x.Count(v => Math.Abs(v) > 0.9) / x.Count:F2}%, loud {loudFrames / 100.0:F1} s, holes in speech {holes}, on/off switches {flips}"); }
}
if (args.Contains("--bursts"))
{   // Claps and key clicks, alone and during speech, plus a TV during speech. Taught ENC at 100%.
    string dir = args[Array.IndexOf(args, "--bursts") + 1];
    float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(dir, f)); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); var o = new float[(b.Length - at - 8) / 2]; for (int i = 0; i < o.Length; i++) o[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f; return o; }
    var me = Wav("talk.wav"); var tv = Wav("tv.wav"); int n = me.Length; const int D = 1024 + 2560;
    float a = (float)(0.05 / Rms(me.Where(v => Math.Abs(v) > 0.01))); me = me.Select(v => v * a).ToArray(); double tr = Rms(tv.Where(v => Math.Abs(v) > 0.01));
    var t = new NoiseReducer { Strength = 1 }; t.StartLesson(); var l = me.Take(R * 5).ToArray(); t.Process(l, l.Length); float lvl = t.EndLesson(), bass = t.VoiceBass;
    float[] Run(float[] x) { var o = new float[x.Length + D]; Array.Copy(x, o, x.Length); new NoiseReducer { Strength = 1, VoiceLevel = lvl, VoiceBass = bass }.Process(o, o.Length); return o; }
    var hiss = new Random(5); var room = Enumerable.Range(0, n + R * 12).Select(_ => (float)(hiss.NextDouble() - 0.5) * 0.0006f).ToArray();
    // One hit: a noise burst, optionally a low "thock" and a spring ring, then the room's echo.
    float[] Hit(double burst, double body, double echo, double peak, Random r)
    {   var c = new float[R / 2]; double lo = 0, hi = 0, f1 = 220 + r.Next(230), f2 = 2000 + r.Next(2200), wet = 0.18;
        for (int i = 0; i < c.Length; i++) { double sec = i / (double)R, x = r.NextDouble() * 2 - 1; hi += 0.45 * (x - hi); lo += 0.1 * (hi - lo);
            c[i] = (float)((hi - lo) * (Math.Exp(-sec / burst) + wet * Math.Exp(-6.9 * sec / echo)) + body * Math.Exp(-sec / 0.014) * Math.Sin(2 * Math.PI * f1 * sec) + body * 0.4 * Math.Exp(-sec / 0.008) * Math.Sin(2 * Math.PI * f2 * sec)); }
        float m = c.Max(Math.Abs); return c.Select(v => (float)(v / m * peak)).ToArray(); }
    var kinds = new (string Name, Func<double, Random, float[]> Make, double[] Peaks)[] {
        ("clap, dry room", (p, r) => Hit(0.004, 0, 0.05, p, r), [0.1, 0.4, 0.9]), ("clap, some echo", (p, r) => Hit(0.004, 0, 0.3, p, r), [0.1, 0.4, 0.9]), ("clap, echoey room", (p, r) => Hit(0.004, 0, 0.6, p, r), [0.1, 0.4, 0.9]),
        ("key click", (p, r) => Hit(0.002, 0, 0.15, p, r), [0.02, 0.06, 0.2]), ("key click with thock", (p, r) => { var k = Hit(0.002, 0.8, 0.15, p, r); var up = Hit(0.0015, 0.3, 0.15, p * 0.5, r); int gap = R * 7 / 100 + r.Next(1500); for (int i = 0; i + gap < k.Length; i++) k[i + gap] += up[i]; return k; }, [0.02, 0.06, 0.2]) };
    double E(float[] x, int s0, int len) { double e = 0; for (int j = 0; j < len; j++) e += x[s0 + j] * x[s0 + j]; return e; }
    var clean = me.Select((v, i) => v + room[i]).ToArray(); var cleanOut = Run(clean);
    var speech = Enumerable.Range(0, n / 480 - 1).Where(f => Math.Sqrt(E(me, f * 480, 480) / 480) > 0.005).ToArray();
    double worstAlone = 0; var lines = kinds.SelectMany(k => k.Peaks.Select(p => (k, p))).AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(q =>
    {   var r = new Random(11); int through = 0, hits = 0; double loudest = 0;
        // Alone: the first phrase, then a hit every 0.9 s starting 1.2 s after it.
        int end = 0; for (int i = 0; i < R * 3; i++) if (Math.Abs(me[i]) > 0.005) end = i; else if (end > 0 && i - end > R / 2) break;
        var x = room.Take(end + R * 12).ToArray(); for (int i = 0; i < end; i++) x[i] += me[i]; var at = new List<int>();
        for (int s0 = end + R * 6 / 5; s0 + R < x.Length; s0 += R * 9 / 10 + r.Next(2000)) { at.Add(s0); var c = q.k.Make(q.p, r); for (int i = 0; i < c.Length; i++) x[s0 + i] += c[i]; }
        var o = Run(x); foreach (int s0 in at) { double ip = 0, op = 0; for (int i = 0; i < R / 3; i++) { ip = Math.Max(ip, Math.Abs(x[s0 + i])); op = Math.Max(op, Math.Abs(o[s0 + D - 200 + i])); } hits++; if (op > ip * 0.1) through++; loudest = Math.Max(loudest, op); }
        // During speech: how much of the hit is left, comparing with the same speech without it.
        var y = (float[])clean.Clone(); var only = new float[n]; at.Clear(); for (int j = 6; j < speech.Length; j += 17) { int s0 = speech[j] * 480 + r.Next(400); if (s0 + R / 2 >= n) break; at.Add(s0); var c = q.k.Make(q.p, r); for (int i = 0; i < c.Length; i++) { y[s0 + i] += c[i]; only[s0 + i] += c[i]; } }
        var yo = Run(y); double left = 0, was = 0; foreach (int s0 in at) { was += E(only, s0, 2400); for (int i = 0; i < 2400; i++) { double d = yo[s0 + D + i] - cleanOut[s0 + D + i]; left += d * d; } }
        lock (kinds) worstAlone = Math.Max(worstAlone, 100.0 * through / hits);
        return $"  BURST {q.k.Name}, peak {q.p}: gets through {100.0 * through / hits,3:F0}% of the time when you're silent; while you talk {10 * Math.Log10(left / was):F0} dB"; }).ToList();
    lines.ForEach(Console.WriteLine);
    foreach (int below in new[] { 12, 18, 24 })
    {   float c = (float)(0.05 * Math.Pow(10, -below / 20.0) / tr); var bed = Enumerable.Range(0, n).Select(i => tv[(i + R * 2) % tv.Length] * c).ToArray(); int lead = R * 3; var x = new float[n + lead]; for (int i = 0; i < x.Length; i++) x[i] = room[i] + (i < lead ? tv[i % tv.Length] * c : bed[i - lead] + me[i - lead]);
        var o = Run(x); double left = 0, was = 0; int lost = 0, dips = 0; double dl = 0, dw = 0;
        // "Between words": quiet moments within 0.3 s of speech, where a TV is easiest to hear.
        var talk = new HashSet<int>(speech); for (int f = 0; f < n / 480 - 1; f++) { double was1 = E(bed, f * 480, 480), d2 = 0; for (int i = 0; i < 480; i++) { double d = o[lead + f * 480 + D + i] - cleanOut[f * 480 + D + i]; d2 += d * d; }
            if (talk.Contains(f)) { left += d2; was += was1; if (E(o, lead + f * 480 + D, 480) < E(me, f * 480, 480) / 4) lost++; } else if (Enumerable.Range(1, 30).Any(q => talk.Contains(f - q))) { dl += E(o, lead + f * 480 + D, 480); dw += was1; dips++; } }
        Console.WriteLine($"  BED TV {below} dB below you: between words {10 * Math.Log10(dl / dw):F0} dB, during words {10 * Math.Log10(left / was):F0} dB, speech weakened {100.0 * lost / speech.Length:F1}%"); }
    int weak = speech.Count(f => E(cleanOut, f * 480 + D, 480) < E(me, f * 480, 480) / 4); Console.WriteLine($"  BED none: speech weakened {100.0 * weak / speech.Length:F1}%");
}
if (args.Contains("--live"))
{   // The mic's real-time work on a thread like the app's: how much processor does it take, and is a 10 ms packet ever late?
    [System.Runtime.InteropServices.DllImport("winmm")] static extern int timeBeginPeriod(int ms);
    [System.Runtime.InteropServices.DllImport("avrt", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref int index);
    timeBeginPeriod(1); var nr = new NoiseReducer { Strength = 1, VoiceLevel = -29 }; var x = Sine(200, 480); int late = 0; double worst = 0, busy = 0;
    var th = new Thread(() => { int idx = 0; AvSetMmThreadCharacteristicsW("Pro Audio", ref idx); var w = System.Diagnostics.Stopwatch.StartNew(); for (int k = 1; k <= 1500; k++) { while (w.Elapsed.TotalMilliseconds < k * 10) Thread.Sleep(2); double from = w.Elapsed.TotalMilliseconds; nr.Process((float[])x.Clone(), 480); busy += w.Elapsed.TotalMilliseconds - from; double behind = w.Elapsed.TotalMilliseconds - k * 10; worst = Math.Max(worst, behind); if (behind > 20) late++; } }) { Priority = ThreadPriority.Highest };
    th.Start(); th.Join(); Check("ENC live", late <= 2, $"{busy / 150:F1}% of one core, {late} of 1500 packets late, worst {worst:F0} ms");
}
if (args.Contains("--react"))
{   // Laughs, coughs and so on: how much of each gets through?
    string dir = args[Array.IndexOf(args, "--react") + 1]; float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(dir, f)); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); var o = new float[(b.Length - at - 8) / 2]; for (int i = 0; i < o.Length; i++) o[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f; return o; }
    var me = Wav("talk.wav"); float a = (float)(0.05 / Rms(me.Where(v => Math.Abs(v) > 0.01))); var first = me.Take(R * 8).Select(v => v * a).ToArray(); var nr = new NoiseReducer(); nr.StartLesson(); nr.Process((float[])first.Clone(), first.Length); float lvl = nr.EndLesson(), bass = nr.VoiceBass;
    var rnd = new Random(8);
    // A cough: a sharp puff, then breath noise shaped by the throat, sometimes with a short voiced end. Two in a row.
    float[] Breath(double sec, double rise, double fall, double voiced, double f0) { int m = (int)(R * sec); var o = new float[m]; double[] s1 = new double[2], s2 = new double[2], s3 = new double[2]; double Res(double x, double f, double bw, double[] s) { double r = Math.Exp(-Math.PI * bw / R), y = x * (1 - r) + 2 * r * Math.Cos(2 * Math.PI * f / R) * s[0] - r * r * s[1]; s[1] = s[0]; s[0] = y; return y; }
        for (int i = 0; i < m; i++) { double t = i / (double)R, x = rnd.NextDouble() * 2 - 1; if (voiced > 0 && t > sec * 0.5) x = x * (1 - voiced) + voiced * 6 * ((t * f0 % 1) < 0.06 ? 1 : -0.06); o[i] = (float)((Res(x, 700, 250, s1) + 0.8 * Res(x, 1500, 300, s2) + 0.6 * Res(x, 2900, 500, s3)) * Math.Min(1, t / rise) * (t < fall ? 1 : Math.Exp(-(t - fall) / 0.07))); } return o; }
    var pad = new float[R * 2 / 10]; float[] cough = [.. Breath(0.32, 0.004, 0.14, 0, 0), .. pad, .. Breath(0.36, 0.004, 0.16, 0.6, 130)], sigh = Breath(0.9, 0.15, 0.5, 0, 0), sneeze = [.. Breath(0.25, 0.1, 0.2, 0.5, 200), .. Breath(0.4, 0.003, 0.2, 0, 0)];
    var all = new (string N, float[] X)[] { ("laugh", Wav("r_laugh.wav")), ("aah", Wav("r_aah.wav")), ("ugh", Wav("r_ugh.wav")), ("hmm", Wav("r_hmm.wav")), ("cough", cough), ("sneeze", sneeze), ("sigh", sigh) };
    foreach (double loud in new[] { double.Parse(args[Array.IndexOf(args, "--react") + 2]) })
    {   var x = new List<float>(first.Take(R * 3)); x.AddRange(new float[R]); var at = new List<(int S, int L)>();
        foreach (var (_, w) in all) { float top = w.Max(Math.Abs) / 20, g = (float)(0.05 * Math.Pow(10, loud / 20) / Rms(w.Where(v => Math.Abs(v) > top))); at.Add((x.Count, w.Length)); x.AddRange(w.Select(v => v * g)); x.AddRange(new float[R]); }
        var src = x.Concat(new float[R]).Select(v => v + (float)(rnd.NextDouble() - 0.5) * 0.0004f).ToArray();
        const int D = 1024 + 2560; var res = new[] { 1f, 0.7f }.Select(str => { var y = src.Concat(new float[D]).ToArray(); new NoiseReducer { Strength = str, VoiceLevel = lvl, VoiceBass = bass }.Process(y, y.Length); return y; }).ToArray();
        for (int k = 0; k < all.Length; k++) { double Kept(float[] y) { double p = 0, q = 0; for (int i = 0; i < at[k].L; i++) { p += src[at[k].S + i] * src[at[k].S + i]; q += y[at[k].S + i + D] * y[at[k].S + i + D]; } return 10 * Math.Log10(q / p + 1e-9); }
            Console.WriteLine($"  REACT {all[k].N,-6} {loud,2:F0} dB louder than talking: kept {Kept(res[0]),4:F0} dB at ENC 100, {Kept(res[1]),4:F0} dB at ENC 70"); } }
}
if (args.Contains("--teach"))
{   // The Teach button's whole path without a real mic: lesson, saved level, then speech and a TV through the mic code.
    if (Paths.TestRoot == null) throw new Exception("Set HEADSETSTUDIO_TEST first.");
    string dir = args[Array.IndexOf(args, "--teach") + 1]; float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(dir, f)); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); var o = new float[(b.Length - at - 8) / 2]; for (int i = 0; i < o.Length; i++) o[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f; return o; }
    var me = Wav("talk.wav"); float a = (float)(0.05 / Rms(me.Where(v => Math.Abs(v) > 0.01))); me = me.Select(v => v * a).ToArray(); var tv = Wav("tv.wav"); float c = (float)(0.0125 / Rms(tv.Where(v => Math.Abs(v) > 0.01))); tv = tv.Select(v => v * c).ToArray();
    var set = new Settings { EncOn = true, CableSeen = true }; using var eng = new Engine(set); var mic = typeof(Engine).GetMethod("Microphone", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
    double[] Feed(float[] x, int from, int len, bool live) { var w = System.Diagnostics.Stopwatch.StartNew(); var outs = new List<float>(); for (int i = 0; i + 480 <= len; i += 480) { while (live && w.Elapsed.TotalSeconds * R < i) Thread.Sleep(1); var p = new float[480]; for (int j = 0; j < 480; j++) p[j] = x[(from + i + j) % x.Length]; var o = new float[960]; mic.Invoke(eng, [p, 1, o, 480]); for (int j = 0; j < 480; j++) outs.Add(o[j * 2]); } return [Rms(outs.Skip(R / 2)), outs.Max(Math.Abs)]; }
    eng.StartLesson(); Feed(new float[R], 0, R * 8, false); float none = eng.EndLesson(); Check("Teach, silence", none == 0 && set.Voices.Count == 0, "refused, nothing saved");
    eng.StartLesson(); Feed(me, 0, R * 8, false); float lv = eng.EndLesson(); Check("Teach, talking", lv < 0 && Settings.Load().Voices[""] is { Bass: < 0 } saved && saved.Level == lv, $"level {lv:F0} dB, bass {eng.Taught?.Bass:F1} dB");
    eng.Update(new float[15]); Feed(new float[R], 0, R, true); // ENC stays open for half a second after the last word
    var t1 = Feed(tv, 0, R * 5, true); var v1 = Feed(me, 0, R * 6, true); Check("Mic path: TV blocked, voice kept", t1[1] < v1[1] / 30 && v1[0] > 0.02, $"TV peak {20 * Math.Log10(t1[1] / v1[1]):F0} dB below your voice");
    // One voice per headset. The mics are made up, so no real device is touched.
    AudioDevice stellar = new("A", "Microphone (Stellar WHG05)"), moved = new("A2", "Microphone (5- Stellar WHG05)"), second = new("B", "Microphone (Other Headset)");
    File.WriteAllText(Paths.SettingsFile, "{\"MicId\":\"A\",\"VoiceLevel\":-36.5,\"VoiceBass\":-4.5,\"EncOn\":true,\"Enc\":100,\"CableSeen\":true}");
    var s2 = Settings.Load(); using var en2 = new Engine(s2); var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance; var keep = typeof(Engine).GetMethod("KeepOldVoice", flags)!; var nr2 = (NoiseReducer)typeof(Engine).GetField("enc", flags)!.GetValue(en2)!;
    void On(AudioDevice d) { en2.Mic = d; keep.Invoke(en2, null); en2.Update(new float[15]); }
    float Teach(double loud, AudioDevice? swap = null) { en2.StartLesson(); for (int i = 0; i + 480 <= R * 8; i += 480) { if (i > R * 6 && swap != null) en2.Mic = swap; var p = new float[480]; for (int j = 0; j < 480; j++) p[j] = me[(i + j) % me.Length] * (float)loud; mic.Invoke(en2, [p, 1, new float[960], 480]); } return en2.EndLesson(); }
    On(second); Check("Voices: old voice waits for its own mic", en2.Taught == null && nr2.VoiceLevel == 0 && s2.VoiceLevel == -36.5f, "not given to the other headset");
    On(stellar); var disk = Settings.Load(); Check("Voices: old voice is kept", en2.Taught == new TaughtVoice(-36.5f, -4.5f) && nr2.VoiceLevel == -36.5f && disk.Voices.Count == 1 && disk.VoiceLevel == 0, $"moved to {disk.Voices.Keys.First()}");
    On(second); float quietOne = Teach(0.3); On(stellar); bool backToFirst = nr2.VoiceLevel == -36.5f && nr2.VoiceBass == -4.5f; On(second);
    Check("Voices: each mic has its own", quietOne < 0 && backToFirst && nr2.VoiceLevel == quietOne && Settings.Load().Voices.Count == 2, $"first {-36.5:F1} dB, second {quietOne:F1} dB, swapped both ways");
    On(moved); Check("Voices: another USB port", nr2.VoiceLevel == -36.5f && en2.Mic!.Id == "A2", "same voice");
    On(second); float half = Teach(1, stellar); Check("Voices: mic swapped while teaching", half == 0 && s2.Voices[en2.MicKey].Level == -36.5f && s2.Voices["Microphone (Other Headset)"].Level == quietOne && nr2.VoiceLevel == -36.5f, "nothing saved");
    File.WriteAllText(Paths.SettingsFile, "{\"Voices\":null,\"VoiceLevel\":0}"); Check("Voices: empty settings", Settings.Load().Voices.Count == 0, "loads");
}
if (args.Contains("--tvleak"))
{   // Taught ENC, with a TV voice playing the whole time. How much of it gets through in the pauses between the user's phrases?
    string dir = args[Array.IndexOf(args, "--tvleak") + 1];
    float[] Wav(string f) { var b = File.ReadAllBytes(Path.Combine(dir, f)); int at = 12; while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4); int len = (b.Length - at - 8) / 2; var o = new float[len]; for (int i = 0; i < len; i++) o[i] = BitConverter.ToInt16(b, at + 8 + i * 2) / 32768f; return o; }
    var me = Wav("talk.wav"); var tv0 = Wav("tv.wav"); float a = (float)(0.05 / Rms(me.Where(v => Math.Abs(v) > 0.01))); me = me.Select(v => v * a).ToArray(); int n = me.Length; double tr = Rms(tv0.Where(v => Math.Abs(v) > 0.01));
    var t = new NoiseReducer { Strength = 1 }; t.StartLesson(); var l = me.Take(R * 5).ToArray(); t.Process(l, l.Length); float lvl = t.EndLesson(), bass = t.VoiceBass; const int D = 1024 + 2560;
    double L(float[] x, int i) { double e = 0; for (int j = 0; j < 480; j++) e += x[i + j] * x[i + j]; return Math.Sqrt(e / 480); }
    var quiet = Enumerable.Range(0, n / 480).Select(f => Enumerable.Range(-45, 50).All(q => { int z = (f + q) * 480; return z < 0 || z + 480 > n || L(me, z) < 1e-4; })).ToArray();
    double soft = 1;
    (double, double) Try(int below, int from = 0)
    {   float c = below == 99 ? 0 : (float)(0.05 * Math.Pow(10, -below / 20.0) / tr); var x = me.Select((v, i) => v + tv0[(i + from) % tv0.Length] * c).ToArray(); var o = new float[n + D]; Array.Copy(x, o, n); new NoiseReducer { Strength = 1, VoiceLevel = lvl, VoiceBass = bass }.Process(o, o.Length);
        int pause = 0, leak = 0, sp = 0, lost = 0; for (int i = 0; i + 480 <= n; i += 480) { double m = L(me, i); double y = L(o, i + D); if (quiet[i / 480]) { pause++; if (c > 0 && L(x, i) > 1e-3 && y > L(x, i) / 4) leak++; } else if (m > 0.005 * soft) { sp++; if (y < m / 2) lost++; } }
        return (100.0 * leak / Math.Max(1, pause), 100.0 * lost / sp); }
    foreach (var (soft_, below, maxLeak, maxLost) in new[] { (0, 99, 0, 10), (0, 20, 1, 10), (0, 15, 1, 10), (0, 12, 2, 10), (4, 99, 0, 15), (4, 12, 2, 15) })
    {
        soft = Math.Pow(10, -soft_ / 20.0); var loud = me; me = loud.Select(v => v * (float)soft).ToArray();
        var p = Try(below); var q = below == 99 ? p : Try(below, R * 5); me = loud;
        double lk = (p.Item1 + q.Item1) / 2, lo = (p.Item2 + q.Item2) / 2;
        Console.WriteLine($"{(lk <= maxLeak && lo <= maxLost ? "PASS" : "FAIL")}  TV {(below == 99 ? "off" : $"{below} dB below you")}, you {soft_} dB softer than taught: TV heard in {lk:F0}% of pauses, speech weakened {lo:F1}%");
    }
}
if (args.Contains("--tvroom"))
{   // Live room with the user's taught level: loudness and gate decisions only, nothing stored.
    float lvl = float.Parse(args[Array.IndexOf(args, "--tvroom") + 1], System.Globalization.CultureInfo.InvariantCulture); var mic = Audio.List(Audio.Capture).First(d => d.Name.Contains("WHG05")); var nr = new NoiseReducer { Strength = 1, VoiceLevel = lvl }; var h = new List<double>(); int open = 0, tot = 0;
    using (var p = new Pipeline(mic.Id, false, 1, [], (i, ch, o, k) => { nr.Process(i, k); if (++tot < 200) return; if (nr.Gate > 0.5) open++; if (nr.Heard.Pitch > 0.55f) h.Add(nr.Heard.Level); })) Thread.Sleep(15000);
    var q = h.Order().ToArray(); Console.WriteLine($"  room: gate open {100.0 * open / Math.Max(1, tot - 200):F0}%, voice-like {100.0 * q.Length / Math.Max(1, tot - 200):F0}% of time, its level 10/50/90/99: {(q.Length < 10 ? "-" : string.Join("/", new[] { .1, .5, .9, .99 }.Select(z => $"{q[(int)(z * (q.Length - 1))]:F0}")))} dB, your taught level {lvl:F0}");
}
if (args.Contains("--sessions")) foreach (var d in Audio.List(Audio.Render).Concat(Audio.List(Audio.Capture))) Sessions.Print(d);
if (args.Contains("--cable16"))
{   var into = Audio.List(Audio.Render).First(d => d.Name.Contains("CABLE In 16")); var outp = Audio.List(Audio.Capture).First(d => d.Name.Contains("CABLE Output")); float pk = 0;
    using var p = new Pipeline(outp.Id, false, 2, [], (i, ch, o, n) => { for (int k = 0; k < n * ch; k++) pk = Math.Max(pk, Math.Abs(i[k])); });
    var th = new Thread(() => { var s = new Sink(into.Id); double ph = 0; var b = new float[960]; var sw = System.Diagnostics.Stopwatch.StartNew(); long sent = 0; while (sw.ElapsedMilliseconds < 1500) { while (sent < sw.ElapsedMilliseconds * 48 + 960) { for (int i = 0; i < 480; i++) { ph += 440.0 / R; b[i * 2] = b[i * 2 + 1] = 0.001f * (float)Math.Sin(2 * Math.PI * ph); } s.Push(b, 480); sent += 480; } s.Pump(); Thread.Sleep(2); } s.Stop(); }); th.Start(); th.Join();
    Check("CABLE In 16ch reaches CABLE Output", pk > 0.0005, $"peak {pk:F5} (sent 0.00100) {p.Error}"); }
if (args.Contains("--state")) foreach (var d in Audio.List(Audio.Render)) Console.WriteLine($"  {(d.Id == Audio.DefaultId(Audio.Render) ? "*" : " ")} {d.Name} mute={Audio.GetMute(d.Id)} vol={Audio.GetVolume(d.Id):F2}");
Console.WriteLine(bad == 0 ? "ALL PASSED" : $"{bad} FAILED"); return bad;

class FakeApp(string app, bool chat = false) : IAppSound
{
    float volume; public bool Broken; public string App => app; public string Instance { get; } = Guid.NewGuid().ToString(); public bool Chat => chat;
    public float Volume { get => Broken ? throw new System.Runtime.InteropServices.COMException() : volume; set => volume = value; }
}
