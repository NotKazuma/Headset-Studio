using System.Text.RegularExpressions;
namespace HeadsetStudio;

public record FoundHeadset(string Name, AudioDevice Speaker, AudioDevice Mic);

public static class Headsets
{
    /// The product in a device's name: "COSMIC V" for "Speakers (5- COSMIC V)". Windows changes the ID, and adds a number,
    /// when a headset moves to another USB port. Bluetooth headsets show up twice, with an ending for each kind of sound.
    public static string Product(string device)
    {
        var m = Regex.Match(device, @"\((?:\d+- )?(.+)\)$");
        return m.Success ? Regex.Replace(m.Groups[1].Value, " (Hands-Free( AG Audio)?|Stereo)$", "") : device;
    }

    /// Windows calls most headsets "Speakers". What sets them apart from speakers, webcams and built-in sound is a
    /// speaker and a mic with the same name, connected by USB or Bluetooth.
    public static List<FoundHeadset> In(List<AudioDevice> outputs, List<AudioDevice> inputs) =>
        [.. outputs.Where(o => o.External).GroupBy(o => Product(o.Name))
            .Select(g => (Name: g.Key, Speaker: g.OrderBy(o => o.Name.Contains("Hands-Free")).First(), Mic: inputs.FirstOrDefault(i => i.External && Product(i.Name) == g.Key)))
            .Where(h => h.Mic != null).Select(h => new FoundHeadset(h.Name, h.Speaker, h.Mic!))];
}

/// Notices headsets being plugged in. Time is counted in checks, about 3 seconds apart, because those stop while the PC
/// sleeps: waking up reconnects everything in any order, and must not look like the user plugging something in.
public sealed class HeadsetWatch
{
    const int Settled = 10;
    readonly Dictionary<string, int> here = [], gone = [];
    bool started;

    /// The headset that was just plugged in, or null. Only counts while the one in use is steadily there.
    public string? Check(IEnumerable<string> connected, string? inUse)
    {
        var now = connected.ToHashSet();
        bool steady = inUse != null && here.GetValueOrDefault(inUse) >= Settled;
        string? arrived = null;
        foreach (var name in now)
        {
            if (started && !here.ContainsKey(name) && gone.GetValueOrDefault(name, Settled) >= Settled) arrived = name;
            here[name] = here.GetValueOrDefault(name) + 1; gone.Remove(name);
        }
        foreach (var name in here.Keys.Except(now).ToList()) { here.Remove(name); gone[name] = 0; }
        foreach (var name in gone.Keys.ToList()) gone[name]++;
        started = true;
        return steady && arrived != inUse ? arrived : null;
    }
}
