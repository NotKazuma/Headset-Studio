using System.Runtime.InteropServices;
namespace HeadsetStudio;

/// Plays footsteps, and a rumble for LFE, to an output as 8-channel sound, the way a game would, so the demo tests the whole 7.1 route.
public sealed class SurroundDemo : IDisposable
{
    /// Once around the listener, clockwise from the front. Two names together means the sound sits between them.
    public static readonly string[][] Around = [["C"], ["FR"], ["SR"], ["RR"], ["RL", "RR"], ["RL"], ["SL"], ["FL"]];
    static readonly string[] Channels = ["FL", "FR", "C", "LFE", "RL", "RR", "SL", "SR"];
    const int Steps = 3, StepGap = Audio.Rate * 36 / 100, StopTime = Steps * StepGap + Audio.Rate * 24 / 100, Lead = Audio.Rate / 5;
    volatile bool stop;

    /// now gets the speakers playing at this moment, then an empty list at the end. It runs on the demo's own thread.
    public SurroundDemo(string deviceId, string[][] stops, Action<string[]> now, float volume = 0.5f)
    {
        var t = new Thread(() =>
        {
            try { Play(deviceId, stops, now, volume); }
            catch (Exception) { } // the speaker changed or was unplugged; a demo must never take the app down
            now([]);
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.MTA); t.Start();
    }

    public static float[] Render(string[][] stops, float volume)
    {
        var x = new float[(Lead + stops.Length * StopTime + Audio.Rate / 2) * 8]; var rnd = new Random(5);
        for (int s = 0; s < stops.Length; s++)
        {
            if (!stops[s].Contains("LFE")) continue;
            double turn = 0;
            for (int i = 0; i < StopTime; i++)
            {   // A distant explosion: footsteps have too little deep bass to test this one.
                double t = i / (double)Audio.Rate; turn += 2 * Math.PI * (45 + 30 * Math.Exp(-t / 0.15)) / Audio.Rate;
                x[(Lead + s * StopTime + i) * 8 + 3] = (float)(volume * 0.4 * Math.Sin(turn) * Math.Min(1, t / 0.01) * Math.Exp(-t / 0.35) * Math.Min(1, (StopTime - i) / 2400.0));
            }
        }
        for (int s = 0; s < stops.Length * Steps; s++)
        {
            if (stops[s / Steps].Contains("LFE")) continue;
            int at = Lead + s / Steps * StopTime + s % Steps * StepGap; double low = 0, mid = 0, turn = 0, force = 0.85 + rnd.NextDouble() * 0.3;
            for (int i = 0; i < Audio.Rate / 4; i++)
            {   // A thump from the heel, then two scuffs of gravel: heel and toe.
                double t = i / (double)Audio.Rate; low += 0.5 * (rnd.NextDouble() * 2 - 1 - low); mid += 0.06 * (low - mid);
                turn += 2 * Math.PI * (90 + 60 * Math.Exp(-t / 0.01)) / Audio.Rate;
                double scuff = Math.Exp(-t / 0.012) + (t > 0.07 ? Math.Exp(-(t - 0.07) / 0.025) * 0.5 : 0);
                float y = (float)(volume * force * (0.45 * Math.Sin(turn) * Math.Exp(-t / 0.03) + 0.9 * (low - mid) * scuff));
                foreach (var name in stops[s / Steps]) x[(at + i) * 8 + Array.IndexOf(Channels, name)] += y;
            }
        }
        return x;
    }

    void Play(string deviceId, string[][] stops, Action<string[]> now, float volume)
    {
        var x = Render(stops, volume); int total = x.Length / 8, sent = 0, shown = -1;
        var client = Audio.Open(deviceId, 8, false); var render = Audio.Service<IAudioRenderClient>(client);
        try
        {
            client.GetBufferSize(out var size); client.Start();
            while (!stop)
            {
                client.GetCurrentPadding(out var waiting); int n = Math.Min((int)(size - waiting), total - sent);
                if (n > 0) { render.GetBuffer((uint)n, out var p); Marshal.Copy(x, sent * 8, p, n * 8); render.ReleaseBuffer((uint)n, 0); sent += n; }
                else if (waiting == 0) return;
                int heard = sent - (int)waiting - Lead, at = heard < 0 ? -1 : Math.Min(heard / StopTime, stops.Length - 1);
                if (at != shown) { shown = at; now(stops[at]); }
                Thread.Sleep(10);
            }
        }
        finally { try { client.Stop(); } catch (COMException) { } Marshal.ReleaseComObject(render); Marshal.ReleaseComObject(client); }
    }

    public void Dispose() => stop = true;
}
