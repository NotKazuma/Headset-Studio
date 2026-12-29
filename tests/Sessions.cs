using System.Diagnostics;
using System.Runtime.InteropServices;
namespace HeadsetStudio;

static class Sessions
{
    public static void Print(AudioDevice d)
    {
        Audio.Activate<IAudioSessionManager2>(d.Id).GetSessionEnumerator(out var e); e.GetCount(out var n);
        for (int i = 0; i < n; i++)
        {
            e.GetSession(i, out var o); var c = (IAudioSessionControl2)o; c.GetState(out var st); c.GetProcessId(out var pid);
            string name; try { name = Process.GetProcessById((int)pid).ProcessName; } catch (ArgumentException) { name = "(ended)"; }
            if (st != 2) Console.WriteLine($"  {d.Name} <- {name} [{pid}] {(st == 1 ? "ACTIVE" : "idle")}");
        }
    }
}
