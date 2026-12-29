using System.IO;
using Microsoft.Win32;
namespace HeadsetStudio;

/// Every place the installed app touches. Setting HEADSETSTUDIO_TEST to a folder redirects all of it there,
/// so installing and uninstalling can be tested without affecting the real app.
public static class Paths
{
    public static readonly string? TestRoot = Environment.GetEnvironmentVariable("HEADSETSTUDIO_TEST");
    static readonly string Suffix = TestRoot == null ? "" : ".Test";
    static string Folder(Environment.SpecialFolder f) => TestRoot == null ? Environment.GetFolderPath(f) : Path.Combine(TestRoot, f.ToString());

    public static string InstallDir => Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs", "Headset Studio");
    public static string InstalledExe => Path.Combine(InstallDir, "HeadsetStudio.exe");
    /// An update from GitHub, on its way to being installed.
    public static string DownloadedSetup => Path.Combine(InstallDir, "HeadsetStudio-Setup.exe");
    public static string SettingsDir => Path.Combine(Folder(Environment.SpecialFolder.ApplicationData), "Headset Studio");
    public static string SettingsFile => Path.Combine(SettingsDir, "settings.json");
    /// Recorded by earlier versions for their voice AI. Only kept so uninstalling can remove it.
    public static string VoiceFile => Path.Combine(SettingsDir, "my-voice.wav");
    public static string StartMenuLink => Path.Combine(Folder(Environment.SpecialFolder.Programs), "Headset Studio.lnk");
    public static string DesktopLink => Path.Combine(Folder(Environment.SpecialFolder.DesktopDirectory), "Headset Studio.lnk");
    public static string UninstallKey => @"Software\Microsoft\Windows\CurrentVersion\Uninstall\HeadsetStudio" + Suffix;
    public static string Signal(string name) => "HeadsetStudio." + name + Suffix;

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string RunName => "Headset Studio" + Suffix;
    public static bool StartsWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunName) != null; }
    }
    public static void SetStartWithWindows(bool on, string exe)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(RunName, $"\"{exe}\" --tray"); else k.DeleteValue(RunName, false);
    }
}
