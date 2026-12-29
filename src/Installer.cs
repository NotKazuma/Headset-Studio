using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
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
        k.SetValue("InstallSource", self); // where Updater looks for the next version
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
        {   // If the app crashed while EQ was on, give the user their normal sound back before removing it.
            var engine = new Engine(Settings.Load());
            try { engine.FindDevices(); engine.EndReroute(); } catch (COMException) { }
        }
        File.Delete(Paths.StartMenuLink); File.Delete(Paths.DesktopLink);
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

/// Finds a newer version in the setup file this copy was installed from. It never goes online.
public static class Updater
{
    public static readonly Version Current = typeof(Updater).Assembly.GetName().Version!;
    public static string? SetupFile { get { using var k = Registry.CurrentUser.OpenSubKey(Paths.UninstallKey); return k?.GetValue("InstallSource") as string; } }

    /// The version waiting in the setup file, or null if the file is missing or isn't this app's setup.
    public static Version? Waiting()
    {
        try
        {
            if (SetupFile is not { } file || !File.Exists(file)) return null;
            var v = FileVersionInfo.GetVersionInfo(file);
            return v.ProductName == "Headset Studio" && v.FileVersion != null ? new(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart, v.FilePrivatePart) : null;
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return null; }
    }

    /// The setup closes this app once it is running, so a broken setup file leaves everything as it was.
    public static void Start() => Process.Start(new ProcessStartInfo(SetupFile!, "--update") { UseShellExecute = false })?.Dispose();
}
