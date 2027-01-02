using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;
namespace HeadsetStudio;

/// A key that works in any program. Mods: 1 Alt, 2 Ctrl, 4 Shift. Key is a Windows key code.
public record Shortcut(int Mods, int Key)
{
    [DllImport("user32")] static extern uint MapVirtualKey(uint code, uint type);

    /// Keys that type nothing, so they can be used alone.
    bool Alone => Key is >= 0x70 and <= 0x87 or >= 0x60 and <= 0x6F or 0x13 or 0x91;

    /// Why it can't be used, or null. A shortcut is taken away from every other program, so it must not be one they need.
    public string? Problem =>
        (Mods & 8) != 0 ? "Windows keeps shortcuts with the Windows key for itself." :
        Key == 0x7B ? "Windows keeps F12 for itself." :
        Key == 0x73 && Mods == 1 ? "Alt+F4 closes programs." :
        Alone || Mods is 1 or 3 or 5 or 6 or 7 ? null :
        $"{this} is needed for typing or by other programs. Use a key like F8, or add Ctrl+Shift.";

    /// A key used alone should also work while Ctrl or Shift is held to crouch or sprint.
    public IEnumerable<int> AllMods => Mods == 0 ? [0, 2, 4, 6] : [Mods];

    public override string ToString()
    {
        var t = new StringBuilder();
        if ((Mods & 2) != 0) t.Append("Ctrl+"); if ((Mods & 1) != 0) t.Append("Alt+"); if ((Mods & 4) != 0) t.Append("Shift+"); if ((Mods & 8) != 0) t.Append("Win+");
        char typed = (char)(MapVirtualKey((uint)Key, 2) & 0x7FFF);
        return t.Append(Key is >= 0x60 and <= 0x69 ? "Num " + (Key - 0x60) : Key is >= 0x6A and <= 0x6F ? "Num " + "*+ -./"[Key - 0x6A] : typed > ' ' ? char.ToUpper(typed) : KeyInterop.KeyFromVirtualKey(Key) switch { System.Windows.Input.Key.Scroll => "Scroll Lock", System.Windows.Input.Key.Next => "Page Down", System.Windows.Input.Key.Prior => "Page Up", System.Windows.Input.Key.Capital => "Caps Lock", var k => k.ToString() }).ToString();
    }
}

/// Registers shortcuts with Windows, which then tells the window when one is pressed. Nothing watches the keyboard.
sealed class Hotkeys(IntPtr window)
{
    public const int Message = 0x0312;
    [DllImport("user32", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint key);
    [DllImport("user32")] static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    readonly Dictionary<int, string> ids = [];

    /// Replaces all shortcuts. Returns the ones another program already has.
    public List<string> Set(IEnumerable<(string Name, Shortcut Keys, bool Repeat)> wanted)
    {
        Clear();
        var taken = new List<string>(); var list = wanted.ToList(); int id = 0;
        // The exact keys of every shortcut first, so a key used alone can't take "Ctrl+" that key from another one.
        foreach (var (name, keys, repeat) in list) if (!Add(name, keys.Mods, keys.Key, repeat)) taken.Add(name);
        foreach (var (name, keys, repeat) in list) if (!taken.Contains(name)) foreach (int m in keys.AllMods.Skip(1)) Add(name, m, keys.Key, repeat);
        return taken;

        bool Add(string name, int mods, int key, bool repeat)
        {
            if (!RegisterHotKey(window, ++id, (uint)mods | (repeat ? 0 : 0x4000u), (uint)key)) return false;
            ids[id] = name; return true;
        }
    }
    public void Clear() { foreach (int id in ids.Keys) UnregisterHotKey(window, id); ids.Clear(); }
    public string? Name(int id) => ids.GetValueOrDefault(id);
}

/// Two short notes in the headset after a shortcut, because the window is hidden behind the game: up is on, down is off.
static class Cue
{
    public static float[] Render(bool on)
    {
        const int Note = Audio.Rate * 9 / 100; var x = new float[Note * 2 * 2];
        for (int i = 0; i < Note * 2; i++)
        {
            bool high = i >= Note == on; double t = i % Note / (double)Note;
            x[i * 2] = x[i * 2 + 1] = (float)(0.12 * Math.Sin(2 * Math.PI * (high ? 880 : 587) * i / Audio.Rate) * Math.Min(1, t * 20) * Math.Min(1, (1 - t) * 4));
        }
        return x;
    }

    public static void Play(string deviceId, bool on)
    {
        var t = new Thread(() =>
        {
            try
            {
                var x = Render(on); int total = x.Length / 2, sent = 0;
                var client = Audio.Open(deviceId, 2, false); var render = Audio.Service<IAudioRenderClient>(client);
                client.GetBufferSize(out var size); client.Start();
                for (int i = 0; i < 100; i++)
                {
                    client.GetCurrentPadding(out var waiting); int n = Math.Min((int)(size - waiting), total - sent);
                    if (n > 0) { render.GetBuffer((uint)n, out var p); Marshal.Copy(x, sent * 2, p, n * 2); render.ReleaseBuffer((uint)n, 0); sent += n; }
                    else if (waiting == 0) break;
                    Thread.Sleep(10);
                }
                client.Stop(); Marshal.ReleaseComObject(render); Marshal.ReleaseComObject(client);
            }
            catch (Exception) { } // unplugged or locked: a beep must never take the app down
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.MTA); t.Start();
    }
}
