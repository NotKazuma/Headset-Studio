using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.Win32;
namespace HeadsetStudio;

public static class Installer
{
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int length, char[]? name);

    /// True when started by a Store-style app. Windows then hides anything written to AppData from the rest of the PC.
    public static bool InsideAnotherApp()
    {
        int n = 0;
        return Paths.TestRoot == null && GetCurrentPackageFullName(ref n, null) != 15700; // 15700 = not in a package
    }

    /// Ask a running copy to close, so its sound settings are restored first. False if it is still open.
    public static bool CloseRunningApp()
    {
        if (EventWaitHandle.TryOpenExisting(Paths.Signal("Quit"), out var quit)) using (quit) quit.Set();
        for (int i = 0; i < 50; i++)
        {
            if (!Mutex.TryOpenExisting(Paths.Signal("SingleInstance"), out var m)) return true;
            m.Dispose(); Thread.Sleep(100);
        }
        return false;
    }

    public static void Install(bool desktop, bool startup)
    {
        var self = Environment.ProcessPath!;
        Directory.CreateDirectory(Paths.InstallDir);
        CopyWhenFree(self, Paths.InstalledExe);

        // Bring settings along from the version that ran out of a plain folder.
        if (!File.Exists(Paths.SettingsFile))
        {
            var here = Path.GetDirectoryName(self)!;
            var old = new[] { Path.Combine(here, "settings.json"), Path.Combine(here, "..", "app", "settings.json") }.FirstOrDefault(File.Exists);
            if (old != null) { Directory.CreateDirectory(Paths.SettingsDir); File.Copy(old, Paths.SettingsFile); }
        }

        Link(Paths.StartMenuLink);
        if (desktop) Link(Paths.DesktopLink); else File.Delete(Paths.DesktopLink);
        Paths.SetStartWithWindows(startup, Paths.InstalledExe);

        using var k = Registry.CurrentUser.CreateSubKey(Paths.UninstallKey);
        k.SetValue("DisplayName", "Headset Studio");
        k.SetValue("DisplayVersion", typeof(Installer).Assembly.GetName().Version!.ToString(3));
        k.SetValue("Publisher", "Headset Studio");
        k.SetValue("DisplayIcon", Paths.InstalledExe);
        k.SetValue("InstallLocation", Paths.InstallDir);
        if (!self.Equals(Paths.DownloadedSetup, StringComparison.OrdinalIgnoreCase)) k.SetValue("InstallSource", self); // where Updater looks for the next version
        k.SetValue("UninstallString", $"\"{Paths.InstalledExe}\" --uninstall");
        k.SetValue("QuietUninstallString", $"\"{Paths.InstalledExe}\" --uninstall --quiet");
        k.SetValue("EstimatedSize", (int)(new FileInfo(Paths.InstalledExe).Length / 1024), RegistryValueKind.DWord);
        k.SetValue("NoModify", 1, RegistryValueKind.DWord);
        k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
    }

    /// Started by the app's own Update button: keep the choices already made, then open the app again, new or old.
    public static void Update()
    {
        string? problem = null;
        try { if (CloseRunningApp()) Install(File.Exists(Paths.DesktopLink), Paths.StartsWithWindows); else problem = "Headset Studio is still open. Quit it from the tray, then try again."; }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or COMException) { problem = x.Message; }
        if (problem != null) MessageBox.Show("The update didn't work. " + problem, "Headset Studio");
        Process.Start(new ProcessStartInfo(Paths.InstalledExe) { UseShellExecute = false })?.Dispose();
    }

    /// A program that just closed can stay locked for a moment.
    static void CopyWhenFree(string from, string to)
    {
        for (int i = 0; ; i++)
            try { File.Copy(from, to, true); return; }
            catch (IOException) when (i < 20) { Thread.Sleep(150); }
    }

    static void Link(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(path);
        link.TargetPath = Paths.InstalledExe;
        link.WorkingDirectory = Paths.InstallDir;
        link.Description = "Headset volume, EQ, surround and mic effects";
        link.Save();
    }

    public static void Uninstall(bool quiet)
    {
        if (!quiet && MessageBox.Show("Uninstall Headset Studio?\n\nVB-CABLE and the 7.1 speaker are separate and stay installed. To remove them, run VB-CABLE's setup again, and uninstall FxSound Audio Enhancer in Device Manager.",
                "Headset Studio", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        if (!CloseRunningApp()) { if (!quiet) MessageBox.Show("Headset Studio is still open. Close it, then uninstall again.", "Headset Studio"); return; }
        if (Paths.TestRoot == null)
        {   // If the app crashed, give the user their normal sound and mic back before removing it.
            var engine = new Engine(Settings.Load());
            try { engine.FindDevices(); engine.GiveBack(); engine.EndReroute(); } catch (COMException) { }
        }
        File.Delete(Paths.StartMenuLink); File.Delete(Paths.DesktopLink); Updater.CleanUp();
        Paths.SetStartWithWindows(false, "");
        Registry.CurrentUser.DeleteSubKeyTree(Paths.UninstallKey, false);
        if (!quiet && File.Exists(Paths.SettingsFile) && MessageBox.Show("Delete your saved settings, custom EQs and voice recording too?", "Headset Studio", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        {
            File.Delete(Paths.SettingsFile); File.Delete(Paths.VoiceFile);
            if (!Directory.EnumerateFileSystemEntries(Paths.SettingsDir).Any()) Directory.Delete(Paths.SettingsDir);
        }
        // A running program can't delete itself, so a hidden command does it a moment later. It removes only this
        // file, and the folder only if nothing else is in it.
        Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c ping -n 3 127.0.0.1 >nul & del /q \"{Paths.InstalledExe}\" & rmdir \"{Paths.InstallDir}\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() })?.Dispose();
        if (!quiet) MessageBox.Show("Headset Studio was uninstalled.", "Headset Studio");
    }
}

/// Finds newer versions in two places: the setup file this copy was installed from, and the releases on GitHub.
public static class Updater
{
    public const string Releases = "https://github.com/NotKazuma/Headset-Studio/releases";
    /// Null while testing, unless the test brings its own site.
    static readonly string? Site = Paths.TestRoot == null ? Releases : Environment.GetEnvironmentVariable("HEADSETSTUDIO_TEST_SITE");
    static readonly Lazy<HttpClient> Web = new(() =>
    {
        var web = new HttpClient { Timeout = TimeSpan.FromMinutes(3), MaxResponseContentBufferSize = 200_000_000 };
        web.DefaultRequestHeaders.UserAgent.ParseAdd("HeadsetStudio");
        return web;
    });

    public static readonly Version Current = typeof(Updater).Assembly.GetName().Version!;
    public static bool CanGoOnline => Site != null;
    public static string? SetupFile { get { using var k = Registry.CurrentUser.OpenSubKey(Paths.UninstallKey); return k?.GetValue("InstallSource") as string; } }

    /// The version waiting in the setup file, or null if the file is missing or isn't this app's setup.
    public static Version? Waiting() => SetupFile is { } file ? VersionOf(file) : null;

    static Version? VersionOf(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var v = FileVersionInfo.GetVersionInfo(file);
            return v.ProductName == "Headset Studio" && v.FileVersion != null ? new(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart) : null;
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return null; }
    }

    /// The newest version on GitHub, or null if it can't be reached. The "latest" page forwards to one named after its
    /// version, so nothing has to be downloaded to find out.
    public static async Task<Version?> Online()
    {
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var ask = new HttpRequestMessage(HttpMethod.Head, Site + "/latest");
            using var page = await Web.Value.SendAsync(ask, stop.Token);
            return page.IsSuccessStatusCode && Version.TryParse(page.RequestMessage!.RequestUri!.Segments[^1].TrimStart('v'), out var v) && v is { Build: >= 0, Revision: < 0 } ? v : null;
        }
        catch (Exception x) when (x is HttpRequestException or OperationCanceledException) { return null; }
    }

    /// Downloads that version's setup and makes sure it arrived whole. Nothing is saved to disk before its checksum matches.
    public static async Task<string> Download(Version version)
    {
        var from = $"{Site}/download/v{version}/";
        var setup = await Web.Value.GetByteArrayAsync(from + "HeadsetStudio-Setup.exe");
        var sum = await Web.Value.GetStringAsync(from + "SHA256.txt");
        if (!sum.StartsWith(Convert.ToHexString(SHA256.HashData(setup)), StringComparison.OrdinalIgnoreCase)) throw new IOException("The download was damaged.");
        Directory.CreateDirectory(Paths.InstallDir);
        await File.WriteAllBytesAsync(Paths.DownloadedSetup, setup);
        if (VersionOf(Paths.DownloadedSetup) != version) throw new IOException("The download is a different version than expected.");
        return Paths.DownloadedSetup;
    }

    /// Removes the last downloaded setup. Right after an update it may still be running, so a later call gets it.
    public static void CleanUp()
    {
        try { if (File.Exists(Paths.DownloadedSetup)) File.Delete(Paths.DownloadedSetup); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }

    /// The setup closes this app once it is running, so a broken setup file leaves everything as it was.
    public static void Start(string setup) => Process.Start(new ProcessStartInfo(setup, "--update") { UseShellExecute = false })?.Dispose();
}
