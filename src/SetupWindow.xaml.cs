using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
namespace HeadsetStudio;

public partial class SetupWindow : Window
{
    bool done;
    public SetupWindow()
    {
        InitializeComponent();
        DarkTitle.Apply(this);
        VersionText.Text = "Version " + typeof(SetupWindow).Assembly.GetName().Version!.ToString(3);
        if (File.Exists(Paths.InstalledExe))
        {   // Updating: keep the choices already made.
            Go.Content = "Update"; Startup.IsChecked = Paths.StartsWithWindows; Desktop.IsChecked = File.Exists(Paths.DesktopLink);
        }
        if (Installer.InsideAnotherApp())
        {
            Message.Text = "Setup was opened from inside another app, so Windows would hide the installed files. Open this file from File Explorer instead.";
            Options.Visibility = Go.Visibility = Visibility.Collapsed;
        }
    }

    async void Go_Click(object o, RoutedEventArgs e)
    {
        if (done) { Process.Start(new ProcessStartInfo(Paths.InstalledExe) { UseShellExecute = true })?.Dispose(); Close(); return; }
        Go.IsEnabled = false; Message.Text = "Installing...";
        bool desktop = Desktop.IsChecked == true, startup = Startup.IsChecked == true;
        try
        {
            if (!await Task.Run(Installer.CloseRunningApp)) Message.Text = "Headset Studio is still open. Close it, then click the button again.";
            else
            {
                Installer.Install(desktop, startup);
                done = true; Go.Content = "Open Headset Studio"; Options.Visibility = Visibility.Collapsed;
                Message.Text = "Installed. You can find it in the Start menu, and remove it from Windows Settings > Apps.";
            }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or COMException) { Message.Text = "Couldn't install: " + x.Message; }
        Go.IsEnabled = true;
    }
}

static class DarkTitle
{
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    public static void Apply(Window w) => w.SourceInitialized += (_, _) => { int on = 1; _ = DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(w).Handle, 20, ref on, 4); };
}
