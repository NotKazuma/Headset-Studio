using System.Runtime.InteropServices;
namespace HeadsetStudio;

/// Plays stereo audio to one device, absorbing clock drift between it and the source.
sealed class Sink
{
    const int Size = 1 << 15, Mask = Size - 1, Taps = 16, Phases = 256;
    const int StartTarget = 960, MaxTarget = 3360; // 20 and 70 ms
    static readonly float[] Kernel = BuildKernel();
    readonly int deviceFill;
    readonly IAudioClient client;
    readonly IAudioRenderClient render;
    readonly float[] ring = new float[Size * 2];
    long write; double read, average; bool primed;
    int target = StartTarget; long ranDryAt;
    /// Times any output ran dry or had to skip ahead. Each one is an audible gap.
    public static int Glitches;
    public int TargetFrames => target;

    public Sink(string deviceId)
    {
        // VB-CABLE occasionally drops 10 ms with a 20 ms buffer; real devices don't.
        deviceFill = Audio.List(Audio.Render).Any(d => d.Id == deviceId && d.Name.Contains("CABLE")) ? 1920 : 960;
        client = Audio.Open(deviceId, 2, false);
        render = Audio.Service<IAudioRenderClient>(client);
        client.Start();
    }

    /// Windowed-sinc table for reading between samples without dulling the treble.
    static float[] BuildKernel()
    {
        var k = new float[(Phases + 1) * Taps];
        for (int p = 0; p <= Phases; p++)
        {
            double sum = 0;
            for (int t = 0; t < Taps; t++)
            {
                double x = t - (Taps / 2 - 1) - (double)p / Phases;
                double w = Math.Pow(Math.Cos(Math.PI * x / (Taps + 1)), 2);
                double v = (Math.Abs(x) < 1e-9 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x)) * w;
                k[p * Taps + t] = (float)v; sum += v;
            }
            for (int t = 0; t < Taps; t++) k[p * Taps + t] /= (float)sum;
        }
        return k;
    }

    public void Push(float[] stereo, int frames)
    {
        for (int i = 0; i < frames; i++, write++)
        {
            int k = (int)(write & Mask) * 2;
            ring[k] = stereo[i * 2]; ring[k + 1] = stereo[i * 2 + 1];
        }
        if (write - read > target + 7200) { read = write - target; average = target; Glitches++; }
    }

    public unsafe void Pump()
    {
        client.GetCurrentPadding(out var padding);
        int want = deviceFill - (int)padding;
        if (want <= 0) return;
        double fill = write - read;
        if (!primed && fill >= target)
        {
            // A short dropout means the buffer is too small for this device, so grow it. A long one is just silence.
            if (ranDryAt != 0 && Environment.TickCount64 - ranDryAt < 100) { Glitches++; target = Math.Min(MaxTarget, target + 240); }
            if (fill >= target) { primed = true; average = fill; }
        }
        render.GetBuffer((uint)want, out var p);
        var o = (float*)p;
        // Smooth out the 10 ms packet steps, then read up to 0.3% faster or slower to hold the buffer at its target.
        average += (fill - average) * 0.01;
        double step = 1 + Math.Clamp((average - target) / target * 0.003, -0.003, 0.003);
        for (int i = 0; i < want; i++)
        {
            if (primed && write - read < Taps / 2 + 1) { primed = false; ranDryAt = Environment.TickCount64; }
            if (!primed) { o[i * 2] = o[i * 2 + 1] = 0; continue; }
            long n = (long)read;
            int row = (int)((read - n) * Phases + 0.5) * Taps;
            float l = 0, r = 0;
            for (int t = 0; t < Taps; t++)
            {
                int k = (int)((n + t - (Taps / 2 - 1)) & Mask) * 2; float c = Kernel[row + t];
                l += ring[k] * c; r += ring[k + 1] * c;
            }
            o[i * 2] = l; o[i * 2 + 1] = r;
            read += step;
        }
        render.ReleaseBuffer((uint)want, 0);
    }

    public void Stop() { try { client.Stop(); } catch (COMException) { } Marshal.ReleaseComObject(render); Marshal.ReleaseComObject(client); }
}

/// Capture -> process -> one or more outputs, on its own high-priority thread. Reconnects if a device drops.
public sealed class Pipeline : IDisposable
{
    /// input is interleaved with `channels` channels; output is interleaved stereo.
    public delegate void Processor(float[] input, int channels, float[] output, int frames);

    [DllImport("winmm")] static extern int timeBeginPeriod(int ms);
    [DllImport("winmm")] static extern int timeEndPeriod(int ms);
    [DllImport("avrt", CharSet = CharSet.Unicode)] static extern IntPtr AvSetMmThreadCharacteristicsW(string task, ref int index);

    [DllImport("ucrtbase", CallingConvention = CallingConvention.Cdecl)] static extern uint _controlfp(uint value, uint mask);
    /// Fading filters and echoes end in numbers so tiny that the processor handles them many times slower.
    /// This makes the calling thread treat them as zero.
    public static void TinyIsZero() => _controlfp(0x01000000, 0x03000000);

    readonly Thread thread;
    volatile bool stop;
    public volatile string? Error;
    public volatile bool Running;

    public Pipeline(string sourceId, bool loopback, int channels, string[] outputs, Processor process)
    {
        thread = new Thread(() =>
        {
            timeBeginPeriod(1); TinyIsZero();
            int idx = 0; AvSetMmThreadCharacteristicsW("Pro Audio", ref idx);
            while (!stop)
            {
                try { Run(sourceId, loopback, channels, outputs, process); }
                catch (Exception e) { Error = e.Message; Running = false; for (int i = 0; i < 20 && !stop; i++) Thread.Sleep(50); }
            }
            timeEndPeriod(1);
        }) { IsBackground = true, Priority = ThreadPriority.Highest };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    void Run(string sourceId, bool loopback, int channels, string[] outputs, Processor process)
    {
        const int Max = 4800;
        float[] input = new float[Max * channels], output = new float[Max * 2];
        var sinks = new List<Sink>();
        IAudioClient? client = null;
        try
        {
            foreach (var id in outputs) sinks.Add(new Sink(id));
            client = Audio.Open(sourceId, channels, loopback);
            var capture = Audio.Service<IAudioCaptureClient>(client);
            client.Start();
            Error = null; Running = true;
            while (!stop)
            {
                capture.GetNextPacketSize(out var next);
                while (next > 0)
                {
                    capture.GetBuffer(out var data, out var frames, out var flags, out _, out _);
                    int n = (int)Math.Min(frames, Max);
                    if ((flags & 2) != 0) Array.Clear(input, 0, n * channels);
                    else Marshal.Copy(data, input, 0, n * channels);
                    capture.ReleaseBuffer(frames);
                    process(input, channels, output, n);
                    foreach (var s in sinks) s.Push(output, n);
                    capture.GetNextPacketSize(out next);
                }
                foreach (var s in sinks) s.Pump();
                Thread.Sleep(2);
            }
        }
        finally
        {
            Running = false;
            foreach (var s in sinks) s.Stop();
            if (client != null) { try { client.Stop(); } catch (COMException) { } Marshal.ReleaseComObject(client); }
        }
    }

    public void Dispose() { stop = true; thread.Join(2000); }
}
