using System.IO;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
namespace HeadsetStudio;

public partial class App : Application
{
    Mutex? single;
    EventWaitHandle? show, quit;
    Forms.NotifyIcon? tray;
    MainWindow? main;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        bool Has(string a) => e.Args.Contains(a);

        if (Has("--uninstall")) { Installer.Uninstall(Has("--quiet")); Shutdown(); return; }
        if (Has("--install") && Has("--quiet")) { bool ok = Installer.CloseRunningApp(); if (ok) Installer.Install(true, true); Shutdown(ok ? 0 : 1); return; }
        if (Has("--update")) { Installer.Update(); Shutdown(); return; }
        int shots = Array.IndexOf(e.Args, "--screenshots");
        if (shots < 0 && (Has("--install") || Path.GetFileName(Environment.ProcessPath!).Contains("Setup")))
        {
            ShutdownMode = ShutdownMode.OnLastWindowClose; new SetupWindow().Show(); return;
        }

        if (shots < 0)
        {
            single = new Mutex(true, Paths.Signal("SingleInstance"), out bool first);
            if (!first)
            {   // Already running, probably in the tray: bring that one up instead.
                if (EventWaitHandle.TryOpenExisting(Paths.Signal("Show"), out var other)) using (other) other.Set();
                else MessageBox.Show("Another copy of Headset Studio is already open. Close it first.", "Headset Studio");
                Shutdown(); return;
            }
        }

        main = new MainWindow(preview: shots >= 0 || (Paths.TestRoot != null && Environment.GetEnvironmentVariable("HEADSETSTUDIO_TEST_AUDIO") == null));
        if (shots >= 0)
        {
            main.Show();
            main.Dispatcher.InvokeAsync(() => { main.SavePages(e.Args[shots + 1]); Shutdown(); }, DispatcherPriority.ApplicationIdle);
            return;
        }
        main.Closed += (_, _) => Quit();
        main.HiddenToTray += () => tray?.ShowBalloonTip(5000, "Headset Studio is still running", "Your EQ and mic keep working. Right-click this icon to quit.", Forms.ToolTipIcon.None);
        main.Notice += (title, text) => tray?.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.None);
        show = Listen("Show", main.BringUp);
        quit = Listen("Quit", main.Quit);
        SessionEnding += (_, _) => main.Quit(); // restores the normal sound device before Windows shuts down
        AddTray();
        if (main.MicMuted) tray!.ShowBalloonTip(5000, "Your microphone is still muted", "Turn it on in Headset Studio, or with your shortcut.", Forms.ToolTipIcon.None);
        if (!Has("--tray")) main.Show();
    }

    EventWaitHandle Listen(string name, Action act)
    {
        var h = new EventWaitHandle(false, EventResetMode.AutoReset, Paths.Signal(name));
        ThreadPool.RegisterWaitForSingleObject(h, (_, _) => Dispatcher.BeginInvoke(act), null, Timeout.Infinite, false);
        return h;
    }

    void AddTray()
    {
        using var icon = GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Headset Studio", null, (_, _) => main!.BringUp());
        menu.Items.Add("Quit", null, (_, _) => main!.Quit());
        tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(icon, Forms.SystemInformation.SmallIconSize), Text = "Headset Studio", ContextMenuStrip = menu, Visible = true };
        tray.BalloonTipClicked += (_, _) => main!.BringUp();
        tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) main!.BringUp(); };
    }

    void Quit()
    {
        if (tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
        Shutdown();
    }
}
