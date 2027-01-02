using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
namespace HeadsetStudio;

public partial class MainWindow : Window
{
    readonly Settings s;
    readonly Engine engine;
    readonly bool preview;
    readonly Slider[] bands = new Slider[15];
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly List<(string Name, Line Beam, Border Box, TextBlock Label)> speakers = [];
    readonly FrameworkElement[] pages;
    bool loading = true;

    /// preview: draw the pages with default settings and never touch audio routing.
    public MainWindow(bool preview = false)
    {
        this.preview = preview;
        s = preview ? new Settings { NeverSave = true } : Settings.Load();
        engine = new Engine(s);
        InitializeComponent();
        engine.Switched += name => Notice?.Invoke("Now using " + name, SwitchedText());
        pages = [PageVolume, PageEq, PageSurround, PageMic, PageSettings];
        BuildEq(); BuildSurround(); BuildVoices(); BuildShortcuts(); GameChat.Value = s.GameChat; ShowGameChat();
        EqSwitch.IsChecked = s.EqOn; SurroundSwitch.IsChecked = s.SurroundOn; EncSwitch.IsChecked = s.EncOn; EncSlider.Value = s.Enc;
        ShowGains();
        Try(() => { engine.FindDevices(); if (!preview) engine.EndReroute(); FillDevices(); ReadVolumes(); });
        loading = false;
        Apply(save: false);
        timer.Tick += (_, _) => Tick();
        if (!preview) { timer.Start(); Try(() => engine.UpdateBalance(true)); ListenForShortcuts(); }
        Closing += (_, e) =>
        {
            StopDemo();
            if (quitting || !s.CloseToTray) return;
            e.Cancel = true; Hide();
            if (!s.TrayTipShown) { s.TrayTipShown = true; if (!preview) Try(s.Save); HiddenToTray?.Invoke(); }
        };
        Closed += (_, _) => { timer.Stop(); hotkeys?.Clear(); updateTimer.Stop(); if (!preview) Try(s.Save); Try(engine.Dispose); };
        IsVisibleChanged += (_, _) => { if (IsVisible) CheckForUpdate(); };
        updateTimer.Tick += (_, _) => { if (IsVisible) CheckForUpdate(); };
        updateTimer.Start();
        DarkTitle.Apply(this);
        loading = true; TraySwitch.IsChecked = s.CloseToTray; OnlineSwitch.IsChecked = s.CheckOnline; StartupSwitch.IsChecked = Paths.StartsWithWindows; loading = false;
    }

    // ---- Updates
    readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    Version? online;      // the newest version on GitHub
    bool? reached;        // whether GitHub answered; null if it hasn't been asked
    DateTime askAgain;    // when to ask GitHub next
    bool updating;
    async void CheckForUpdate()
    {
        if (updating) return;
        var file = await Task.Run(() => { Updater.CleanUp(); return Updater.Waiting(); }); // a sleeping drive must not freeze the window
        bool ask = s.CheckOnline && Updater.CanGoOnline;
        if (ask && DateTime.UtcNow >= askAgain)
        {
            if (reached == null) ShowUpdate(file);
            askAgain = DateTime.UtcNow.AddHours(6);
            var found = await Updater.Online();
            if (!s.CheckOnline) return; // switched off while waiting
            reached = found != null; online = found ?? online;
            if (found == null) askAgain = DateTime.UtcNow.AddMinutes(10);
        }
        ShowUpdate(file);
    }

    /// The version the button offers, and whether it has to be downloaded.
    (Version Version, bool Download)? offer;
    void ShowUpdate(Version? file)
    {
        if (updating) return;
        bool download = online != null && (file == null || online > file);
        var newest = download ? online : file;
        var current = new Version(Updater.Current.ToString(3));
        offer = newest > current ? (newest, download) : null;
        UpdateButton.Visibility = offer != null ? Visibility.Visible : Visibility.Collapsed;
        UpdateButton.IsEnabled = true;
        UpdateButton.Content = "Update to " + newest;
        UpdateText.Text = $"You have version {current}. " + (offer != null ? $"Version {newest} is ready: click Update at the top."
            : !s.CheckOnline || !Updater.CanGoOnline ? "To update, download the next setup and run it."
            : reached == null ? "Looking for a newer one..." : reached == true ? "It's the newest one." : "GitHub can't be reached right now, so the app will try again later.");
    }

    async void Update_Click(object o, RoutedEventArgs e)
    {
        if (updating || offer is not { } next) return;
        updating = true; UpdateButton.IsEnabled = false;
        try
        {
            if (next.Download) UpdateButton.Content = "Downloading...";
            var setup = next.Download ? await Updater.Download(next.Version) : Updater.SetupFile!;
            UpdateButton.Content = "Updating...";
            Updater.Start(setup);
            await Task.Delay(TimeSpan.FromSeconds(20)); // the setup closes this app long before; if not, bring the button back
        }
        catch (Exception x) when (x is System.Net.Http.HttpRequestException or OperationCanceledException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show("The update didn't work, so nothing was changed. " + (x is OperationCanceledException or System.Net.Http.HttpRequestException ? "The download didn't finish. Check your internet connection, or try again later." : x.Message), "Headset Studio");
        }
        updating = false; CheckForUpdate();
    }

    void Online_Click(object o, RoutedEventArgs e)
    {
        if (loading) return;
        s.CheckOnline = OnlineSwitch.IsChecked == true; online = null; reached = null; askAgain = default;
        Apply(); CheckForUpdate();
    }

    bool quitting;
    public event Action? HiddenToTray;
    public void Quit() { if (quitting) return; quitting = true; Close(); }
    public void BringUp() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }

    void Tray_Click(object o, RoutedEventArgs e) { if (loading) return; s.CloseToTray = TraySwitch.IsChecked == true; Apply(); }
    void Startup_Click(object o, RoutedEventArgs e) { if (!loading && !preview) Try(() => Paths.SetStartWithWindows(StartupSwitch.IsChecked == true, Environment.ProcessPath!)); }

    void Try(Action a)
    {
        try { a(); }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException) { Status.Text = "Problem: " + e.Message; }
    }

    void Apply(bool save = true)
    {
        if (loading) return;
        if (!preview) Try(() => { if (save) s.Save(); engine.Update(Gains(), BoostDb()); });
        ShowStatus();
    }

    string? shownMic; bool teaching;
    /// Says whether ENC knows the voice on this mic. Only when the mic changes, so it doesn't wipe the result of a lesson.
    void ShowTaught()
    {
        if (teaching || shownMic == engine.MicKey) return;
        shownMic = engine.MicKey;
        TeachText.Text = engine.TeachAgain ? "New: ENC can learn how your voice sounds up close, to block claps, clicks and phones. Teach it again to turn that on."
            : engine.Taught != null ? "ENC knows your voice on this mic. Teach it again if it cuts you off."
            : "ENC learns how your voice sounds up close and blocks the rest. Teach it once for each headset: talk for 8 seconds with the TV off.";
    }

    void ShowStatus()
    {
        ShowTaught();
        Status.Text = NavVolume.IsChecked == true || NavMic.IsChecked == true ? engine.MicStatus : engine.PlayStatus;
        Bar71.Text = !s.SurroundOn ? "Off" : engine.Real71 ? "Real" : engine.Live ? "Stereo" : "Waiting";
        BarEq.Text = !s.EqOn ? "Off" : engine.Live ? s.EqPreset : "Waiting";
        BarEnc.Text = s.EncOn ? s.Enc + "%" : "Off";
        BarVoice.Text = MicSwitch.IsChecked == true ? s.Voice : "Muted";
        DeviceName.Text = engine.Headset?.Name ?? "No headset found"; ShowOffer();
        SurroundText.Text = !s.SurroundOn ? "Off. Sound plays in normal stereo." : engine.Real71 ? "Real 7.1 is on. Set your game to 7.1 or surround if it has that option." : engine.Live ? "Only widening stereo right now. The display above says why." : "7.1 isn't running. The display above says why.";
        EqBands.Opacity = s.EqOn ? 1 : 0.45; EncSlider.Opacity = s.EncOn ? 1 : 0.55;
        LightSpeakers();
    }

    /// During the demo, light what is playing. Otherwise light the speakers that really get their own sound.
    void LightSpeakers()
    {
        Brush Res(string key) => (Brush)FindResource(key);
        foreach (var (name, beam, box, label) in speakers)
        {
            bool on = demo != null ? playing.Contains(name) : s.SurroundOn && (engine.Real71 || engine.Live && (name is "FL" or "FR"));
            beam.Stroke = box.BorderBrush = Res(on ? "Glow" : "GlowOff");
            box.Background = Res(demo != null && on ? "Glow" : "Glass"); label.Foreground = Res(demo != null && on ? "Glass" : "Glow");
            if (name == "LFE") { box.IsEnabled = engine.Real71; box.Opacity = box.IsEnabled ? 1 : 0.4; } // Windows drops it from any other kind of sound
        }
        DemoButton.Content = demo != null ? "Stop" : "Play demo";
    }

    // ---- 7.1 demo
    SurroundDemo? demo;
    string[] playing = [];
    void Demo_Click(object o, RoutedEventArgs e) { if (demo != null) StopDemo(); else StartDemo(engine.Real71 ? [.. SurroundDemo.Around, ["LFE"]] : SurroundDemo.Around); }
    void StartDemo(string[][] stops)
    {
        StopDemo();
        if (preview || (engine.Live ? engine.VirtualSpeaker : engine.Headset) is not { } to) return;
        SurroundDemo? mine = null;
        mine = new(to.Id, stops, now => Dispatcher.BeginInvoke(() => { if (demo != mine) return; playing = now; if (now.Length == 0) demo = null; LightSpeakers(); }));
        demo = mine; LightSpeakers();
    }
    void StopDemo() { demo?.Dispose(); demo = null; playing = []; LightSpeakers(); }

    int ticks;
    void Tick() => Try(() =>
    {
        if (++ticks % 3 == 0)
        {
            var before = (engine.Headset, engine.Mic, engine.VirtualSpeaker, engine.VirtualMic, engine.Outputs.Count, engine.Inputs.Count, engine.Offer);
            engine.FindDevices(); engine.UpdateBalance(true);
            if (before != (engine.Headset, engine.Mic, engine.VirtualSpeaker, engine.VirtualMic, engine.Outputs.Count, engine.Inputs.Count, engine.Offer)) { loading = true; FillDevices(); loading = false; }
        }
        loading = true; ReadVolumes(); loading = false;
        engine.Update(Gains(), BoostDb()); ShowStatus();
    });

    // ---- Navigation
    void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (pages == null) return;
        RadioButton[] nav = [NavVolume, NavEq, NavSurround, NavMic, NavSettings];
        for (int i = 0; i < 5; i++) pages[i].Visibility = nav[i] == sender ? Visibility.Visible : Visibility.Collapsed;
        ShowStatus();
    }

    // ---- Volume
    void ReadVolumes()
    {
        if (engine.Headset != null && !HeadVol.IsMouseCaptureWithin) HeadVol.Value = Math.Round(Audio.GetVolume(engine.Headset.Id) * 100);
        if (engine.Mic != null && !MicVol.IsMouseCaptureWithin) MicVol.Value = Math.Round(Audio.GetVolume(engine.Mic.Id) * 100);
        MicSwitch.IsChecked = !engine.Muted; ShowMicVolume();
    }
    void HeadVol_Changed(object o, RoutedPropertyChangedEventArgs<double> e) { if (!loading && engine.Headset != null) Try(() => Audio.SetVolume(engine.Headset.Id, (float)e.NewValue / 100)); }
    void ShowMicVolume() { MicVolText.Text = MicSwitch.IsChecked == true ? $"{MicVol.Value:0}%" : "Muted"; MicVol.Opacity = MicSwitch.IsChecked == true ? 1 : 0.55; }
    void MicSwitch_Click(object o, RoutedEventArgs e) { if (loading) return; if (!preview) Try(() => engine.Muted = MicSwitch.IsChecked != true); ShowMicVolume(); Apply(save: false); }
    void GameChat_Changed(object o, RoutedPropertyChangedEventArgs<double> e) { if (loading) return; s.GameChat = (int)e.NewValue; ShowGameChat(); if (!preview) Try(() => { s.Save(); engine.UpdateBalance(false); }); }
    void ShowGameChat() => GameChatText.Text = s.GameChat == 0 ? "Even" : s.GameChat < 0 ? $"Game +{-s.GameChat}" : $"Chat +{s.GameChat}";
    void MicVol_Changed(object o, RoutedPropertyChangedEventArgs<double> e) { ShowMicVolume(); if (!loading && engine.Mic != null) Try(() => Audio.SetVolume(engine.Mic.Id, (float)e.NewValue / 100)); }
    void EncSlider_Changed(object o, RoutedPropertyChangedEventArgs<double> e) { if (!loading) { s.Enc = (int)e.NewValue; Apply(); } }
    void Enc_Click(object o, RoutedEventArgs e) { if (loading) return; s.EncOn = EncSwitch.IsChecked == true; Apply(); }
    async void Teach_Click(object o, RoutedEventArgs e)
    {
        if (MicSwitch.IsChecked != true) { TeachText.Text = "Your microphone is muted. Turn it on first, then teach it."; return; }
        TeachButton.IsEnabled = false; teaching = true; string on = engine.MicKey;
        Try(engine.StartLesson);
        for (int i = 8; i > 0; i--) { TeachText.Text = $"Keep talking, the way you do in Discord... {i}"; await Task.Delay(1000); }
        float level = 0;
        Try(() => level = engine.EndLesson());
        TeachText.Text = level is < -42 and > -100 ? $"That was very quiet ({level:0} dB), so ENC may cut you off. Raise Microphone or move it closer, then teach it again." : level < 0 ? engine.Taught?.Bass != 0 ? "Learned your voice. ENC now blocks claps, clicks and most sound that isn't close to your mic." : "Learned how loud you are. Your mic picks up little bass, so claps and phones can still get through. Move it closer and try again." : "Didn't hear enough of your voice. Keep talking for the whole 8 seconds and try again.";
        if (level < 0) { EncSwitch.IsChecked = true; Apply(); }
        TeachButton.IsEnabled = true; teaching = false; shownMic = on; ShowTaught();
    }
    void Monitor_Click(object o, RoutedEventArgs e)
    {
        bool on = ((CheckBox)o).IsChecked == true;
        if (on == engine.Monitor) return;
        engine.Monitor = on;
        MonitorSwitch.IsChecked = MonitorSwitch2.IsChecked = engine.Monitor;
        Apply();
    }

    // ---- EQ
    EqPreset? BuiltIn() => Presets.Eq.FirstOrDefault(p => p.Name == s.EqPreset);
    float BoostDb() => BuiltIn()?.BoostDb ?? 0;
    float[] Gains() => BuiltIn()?.Gains ?? s.Custom[s.EqPreset switch { "Custom 2" => 1, "Custom 3" => 2, _ => 0 }];

    readonly ComboBox presetBox = new() { Width = 190, Margin = new(0, 0, 8, 8), Tag = "Choose a preset" };
    void BuildEq()
    {
        if (s.EqPreset == "Bass") s.EqPreset = "Bass Boost"; // name used by earlier versions
        AutomationProperties.SetName(presetBox, "EQ preset");
        presetBox.ItemsSource = Presets.Eq.Select(p => p.Name).ToList();
        presetBox.SelectedItem = BuiltIn()?.Name;
        presetBox.SelectionChanged += (_, _) =>
        {
            if (loading || presetBox.SelectedItem is not string name) return;
            s.EqPreset = name;
            foreach (var b in EqPresets.Children.OfType<RadioButton>()) b.IsChecked = false;
            ShowGains(); Apply();
        };
        EqPresets.Children.Add(presetBox);
        foreach (var name in new[] { "Custom 1", "Custom 2", "Custom 3" })
            EqPresets.Children.Add(Tile(name, "Eq", name == s.EqPreset, () => { s.EqPreset = name; presetBox.SelectedItem = null; ShowGains(); Apply(); }));
        var reset = new Button { Content = "Reset", Style = (Style)FindResource("Push"), Margin = new(0, 0, 8, 8) };
        reset.Click += (_, _) => { EditCustom(); Array.Clear(Gains()); ShowGains(); Apply(); };
        EqPresets.Children.Add(reset);
        for (int i = 0; i < 15; i++)
        {
            int band = i; double f = Equalizer.Freqs[i];
            string label = f >= 1000 ? $"{f / 1000:0.#}K" : $"{f}";
            var slider = bands[i] = new Band { Minimum = -12, Maximum = 12 };
            AutomationProperties.SetName(slider, label + " hertz");
            slider.ValueChanged += (_, e) => { if (loading) return; EditCustom(); Gains()[band] = (float)e.NewValue; Apply(); };
            var value = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Height = 24, Foreground = (Brush)FindResource("Glow") };
            value.SetBinding(TextBlock.TextProperty, new Binding("Value") { Source = slider, StringFormat = "+0;-0;0" });
            var name = new TextBlock { Text = label, HorizontalAlignment = HorizontalAlignment.Center, Height = 26, Padding = new(0, 8, 0, 0), FontSize = 13, Foreground = (Brush)FindResource("GlowDim") };
            DockPanel.SetDock(value, Dock.Top); DockPanel.SetDock(name, Dock.Bottom);
            EqBands.Children.Add(new DockPanel { Children = { value, name, slider } });
        }
    }

    /// Built-in presets are read-only: moving a slider copies the preset into Custom 1 and edits that.
    void EditCustom()
    {
        if (BuiltIn() == null) return;
        s.Custom[0] = (float[])Gains().Clone();
        s.EqPreset = "Custom 1";
        loading = true;
        presetBox.SelectedItem = null;
        foreach (var b in EqPresets.Children.OfType<RadioButton>()) if ((string)b.Content == "Custom 1") b.IsChecked = true;
        loading = false;
    }
    void ShowGains() { bool was = loading; loading = true; var g = Gains(); for (int i = 0; i < 15; i++) bands[i].Value = g[i]; loading = was; }
    void Eq_Click(object o, RoutedEventArgs e) { if (loading) return; s.EqOn = EqSwitch.IsChecked == true; Apply(); }

    // ---- 7.1
    void BuildSurround()
    {
        string[] names = ["Small", "Medium", "Large"];
        for (int i = 0; i < 3; i++) { int size = i; var t = Tile(names[i], "Room", i == s.RoomSize, () => { s.RoomSize = size; Apply(); }); t.Padding = new(2, 0, 2, 0); Rooms.Children.Add(t); }
        Brush off = (Brush)FindResource("GlowOff"), dim = (Brush)FindResource("GlowDim"), glass = (Brush)FindResource("Glass");
        void Add(UIElement el, double x, double y) { Canvas.SetLeft(el, x); Canvas.SetTop(el, y); Stage.Children.Add(el); }
        foreach (int r in new[] { 140, 95 }) Add(new Ellipse { Width = 2 * r, Height = 2 * r, Stroke = off, StrokeThickness = 1.5 }, 220 - r, 165 - r);
        foreach (var (name, deg) in new[] { ("FL", -32.0), ("C", 0), ("FR", 32), ("SL", -90), ("SR", 90), ("RL", -145), ("RR", 145) })
        {
            double a = deg * Math.PI / 180, dx = Math.Sin(a), dy = -Math.Cos(a), x = 220 + 140 * dx, y = 165 + 140 * dy;
            var beam = new Line { X1 = x, Y1 = y, X2 = 220 + 44 * dx, Y2 = 165 + 44 * dy, StrokeThickness = 5, StrokeDashArray = [0.7, 0.7] };
            var label = new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var box = new Border { Width = 42, Height = 30, CornerRadius = new(3), BorderThickness = new(2), Child = label, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Hear this speaker" };
            box.MouseLeftButtonUp += (_, _) => StartDemo([[name]]);
            speakers.Add((name, beam, box, label)); Stage.Children.Add(beam); Add(box, x - 21, y - 15);
        }
        // Deep bass has no direction, so LFE has no beam.
        var lfeText = new TextBlock { Text = "LFE", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var lfe = new Border { Width = 50, Height = 30, CornerRadius = new(3), BorderThickness = new(2), Child = lfeText, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "Hear the deep bass channel. Needs real 7.1." };
        ToolTipService.SetShowOnDisabled(lfe, true);
        lfe.MouseLeftButtonUp += (_, _) => StartDemo([["LFE"]]);
        speakers.Add(("LFE", new Line(), lfe, lfeText)); Add(lfe, 195, 290);
        // You, seen from above: nose to the front, headset on.
        Stage.Children.Add(new Polygon { Points = [new(212, 145), new(220, 133), new(228, 145)], Fill = dim });
        Add(new Ellipse { Width = 42, Height = 46, Fill = glass, Stroke = dim, StrokeThickness = 2 }, 199, 142);
        foreach (int x in new[] { 191, 239 }) Add(new Border { Width = 10, Height = 26, CornerRadius = new(2), Background = (Brush)FindResource("GlowHot") }, x, 152);
    }
    void Surround_Click(object o, RoutedEventArgs e) { if (loading) return; StopDemo(); s.SurroundOn = SurroundSwitch.IsChecked == true; Apply(); }

    // ---- Mic effects
    void BuildVoices()
    {
        RadioButton Voice(VoicePreset v) => Tile(v.Name, "Voice", v == Presets.Voice(s.Voice), () => { s.Voice = v.Name; if (v != Presets.Normal) s.LastVoice = v.Name; Apply(); }, voiceTiles);
        var normal = Voice(Presets.Normal); normal.Width = 150; normal.Margin = new(0); NormalVoice.Content = normal;
        foreach (var (group, voices) in Presets.Voices)
        {
            var keys = new UniformGrid { Columns = 5 };
            foreach (var v in voices) { var k = Voice(v); k.Padding = new(4, 0, 4, 0); keys.Children.Add(k); }
            var title = new TextBlock { Text = group, Style = (Style)FindResource("H2"), FontSize = 16, Width = 100, Margin = new(0, 14, 0, 0) };
            DockPanel.SetDock(title, Dock.Left);
            Voices.Children.Add(new DockPanel { Margin = new(0, 0, 0, 8), Children = { title, keys } });
        }
    }

    readonly Dictionary<string, RadioButton> voiceTiles = [];
    RadioButton Tile(string text, string group, bool on, Action click, Dictionary<string, RadioButton>? keep = null)
    {
        var b = new RadioButton { Content = text, GroupName = group, IsChecked = on, Style = (Style)FindResource("Key") };
        b.Checked += (_, _) => { if (!loading) click(); };
        if (keep != null) keep[text] = b;
        return b;
    }

    // ---- Keyboard shortcuts
    static readonly (string Name, string Text, bool Repeat)[] Actions =
        [("Mute", "Mute my mic", false), ("Effect", "Mic effect on / off", false), ("Surround", "7.1 on / off", false), ("Game", "Game louder", true), ("Chat", "Chat louder", true)];
    const string ShortcutHelp = "These work inside games. Click one, then press the key you want. Backspace removes it.";
    readonly Dictionary<string, Button> shortcutKeys = [];
    Hotkeys? hotkeys;
    string? setting; // the action waiting for a key

    public bool MicMuted => MicSwitch.IsChecked != true;

    void BuildShortcuts()
    {
        ShortcutText.Text = ShortcutHelp;
        foreach (var (name, text, _) in Actions)
        {
            var key = new Button { Style = (Style)FindResource("Push"), Height = 36, Width = 170, Padding = new(8, 0, 8, 0) };
            AutomationProperties.SetName(key, "Shortcut: " + text);
            key.Click += (_, _) => { setting = setting == name ? null : name; if (setting != null) hotkeys?.Clear(); else SetShortcuts(); ShortcutText.Text = ShortcutHelp; ShowShortcuts(); };
            key.LostKeyboardFocus += (_, _) => { if (setting == name) { setting = null; SetShortcuts(); ShowShortcuts(); } };
            DockPanel.SetDock(key, Dock.Right); shortcutKeys[name] = key;
            ShortcutRows.Children.Add(new DockPanel { Margin = new(0, 0, 0, 6), Children = { key, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } });
        }
        PreviewKeyDown += Shortcut_KeyDown;
        ShowShortcuts();
    }
    void ShowShortcuts() { foreach (var (name, key) in shortcutKeys) key.Content = setting == name ? "Press a key..." : s.Shortcuts.GetValueOrDefault(name)?.ToString() ?? "Not set"; }

    void Shortcut_KeyDown(object o, KeyEventArgs e)
    {
        if (setting is not { } name) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key; e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        string said = ShortcutHelp;
        if (key is Key.Back or Key.Delete) s.Shortcuts.Remove(name);
        else if (key != Key.Escape)
        {
            var wanted = new Shortcut((int)Keyboard.Modifiers, KeyInterop.VirtualKeyFromKey(key));
            if (wanted.Problem is { } problem) { ShortcutText.Text = problem; return; } // keep waiting for a better one
            foreach (var other in s.Shortcuts.Where(x => x.Value == wanted).Select(x => x.Key).ToList()) s.Shortcuts.Remove(other);
            s.Shortcuts[name] = wanted;
        }
        setting = null;
        if (SetShortcuts().Contains(name)) { said = $"{s.Shortcuts[name]} is already used by another program. Pick another key."; s.Shortcuts.Remove(name); }
        ShortcutText.Text = said; ShowShortcuts(); Apply();
    }

    List<string> SetShortcuts() => hotkeys?.Set(Actions.Where(a => s.Shortcuts.ContainsKey(a.Name)).Select(a => (a.Name, s.Shortcuts[a.Name], a.Repeat))) ?? [];

    void ListenForShortcuts()
    {
        var window = new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle(); // exists even while hidden in the tray
        System.Windows.Interop.HwndSource.FromHwnd(window).AddHook((IntPtr _, int message, IntPtr id, IntPtr _, ref bool handled) =>
        {
            if (message == Hotkeys.Message && hotkeys?.Name((int)id) is { } name) { handled = true; Shortcut_Pressed(name); }
            return IntPtr.Zero;
        });
        hotkeys = new(window);
        if (SetShortcuts() is { Count: > 0 } taken) ShortcutText.Text = $"Another program has taken {string.Join(" and ", taken.Select(n => s.Shortcuts[n]))}. Pick another key.";
    }

    void Shortcut_Pressed(string name)
    {
        bool on = true;
        switch (name)
        {
            case "Mute": MicSwitch.IsChecked = on = MicSwitch.IsChecked != true; break;
            case "Effect": on = Presets.Voice(s.Voice) == Presets.Normal; (voiceTiles.GetValueOrDefault(on ? s.LastVoice : Presets.Normal.Name) ?? voiceTiles[Presets.Normal.Name]).IsChecked = true; break;
            case "Surround": SurroundSwitch.IsChecked = on = SurroundSwitch.IsChecked != true; break;
            case "Game": GameChat.Value = Math.Max(GameChat.Minimum, GameChat.Value - 1); return;
            case "Chat": GameChat.Value = Math.Min(GameChat.Maximum, GameChat.Value + 1); return;
        }
        if (engine.Headset != null) Cue.Play(engine.Headset.Id, on);
    }

    // ---- Settings
    void FillDevices()
    {
        HeadsetBox.ItemsSource = engine.Outputs; HeadsetBox.SelectedItem = engine.Headset;
        MicBox.ItemsSource = engine.Inputs; MicBox.SelectedItem = engine.Mic;
        var auto = new AudioDevice("", "Automatic (recommended)");
        VirtualBox.ItemsSource = engine.Outputs.Prepend(auto).ToList(); VirtualBox.SelectedItem = engine.Outputs.FirstOrDefault(d => d.Id == s.SpeakerRouteId) ?? auto;
        Speaker71.Visibility = engine.Outputs.Any(d => d.Name.Contains("FxSound")) ? Visibility.Collapsed : Visibility.Visible;
        CableButton.Visibility = engine.VirtualMic == null ? Visibility.Visible : Visibility.Collapsed;
        CableText.Text = engine.VirtualMic != null ? "Ready. Choose \"CABLE Output\" as the microphone in Discord or your game, and keep this app open while you talk."
            : HasCable ? "Not installed. The installer is included with this app. Click the button, allow the Windows prompt, choose Install Driver, then restart your PC."
            : "Not installed. Click the button to open VB-Audio's website, download VB-CABLE, run its setup as administrator, then restart your PC.";
        if (!HasCable) CableButton.Content = "Get VB-CABLE";
        if (!HasSpeaker) { Speaker71Button.Content = "Get FxSound"; Speaker71Text.Text = "Real 7.1 needs an 8-channel speaker, and FxSound's driver adds one. Install FxSound, then quit it and turn off its start with Windows."; }
    }
    void Device_Changed(object o, SelectionChangedEventArgs e)
    {
        if (loading) return;
        if (((ComboBox)o).SelectedItem is not AudioDevice d) return;
        if (o == HeadsetBox && engine.HeadsetOf(d) is { } headset) { Try(() => engine.Use(headset)); Refresh(); return; }
        if (o == HeadsetBox) (s.HeadsetId, s.HeadsetName) = (d.Id, null); else if (o == MicBox) (s.MicId, s.MicName) = (d.Id, null); else s.SpeakerRouteId = d.Id == "" ? null : d.Id;
        Try(engine.FindDevices); Apply();
    }
    void Refresh() { loading = true; FillDevices(); Try(ReadVolumes); loading = false; Apply(); }

    // ---- New headsets
    /// Tells the user something through the tray icon: a title and a text.
    public event Action<string, string>? Notice;
    string SwitchedText() => engine.Taught != null ? "Its mic and your taught voice are ready." : "Open the app and teach it your voice once, so noise reduction knows you.";
    string? offered;
    void ShowOffer()
    {
        var h = engine.Offer;
        OfferBar.Visibility = h != null ? Visibility.Visible : Visibility.Collapsed;
        DeviceName.Visibility = h == null ? Visibility.Visible : Visibility.Collapsed;
        OfferText.Text = "New headset: " + h?.Name;
        if (h != null && h.Name != offered && !IsActive) Notice?.Invoke("New headset: " + h.Name, "Open Headset Studio to use it.");
        offered = h?.Name;
    }
    void Offer_Click(object o, RoutedEventArgs e)
    {
        if (engine.Offer is not { } h) return;
        Try(() => { if (o == OfferYes) engine.Use(h); else engine.Decline(h); engine.FindDevices(); });
        Refresh();
    }

    /// Private builds can carry the drivers; public ones send the user to the official pages.
    static bool Has(string package) => typeof(App).Assembly.GetManifestResourceInfo(package) != null;
    static readonly bool HasCable = Has("vbcable.zip"), HasSpeaker = Has("fxsound.zip");

    void Cable_Click(object o, RoutedEventArgs e) { if (HasCable) InstallDriver("VB-CABLE", "vbcable.zip", "VBCABLE_Setup_x64.exe", _ => ""); else CableSite_Click(o, e); }
    void Speaker71_Click(object o, RoutedEventArgs e) { if (HasSpeaker) InstallDriver("The 7.1 speaker", "fxsound.zip", "fxdevcon64.exe", dir => $"install \"{System.IO.Path.Combine(dir, "fxvad.inf")}\""); else Open("https://www.fxsound.com"); }

    /// Unpacks a driver that came with the app and starts its installer, which needs the Windows admin prompt.
    void InstallDriver(string name, string package, string installer, Func<string, string> arguments)
    {
        try
        {
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "HeadsetStudio-" + Guid.NewGuid().ToString("N"));
            using (var zip = typeof(App).Assembly.GetManifestResourceStream(package)!) System.IO.Compression.ZipFile.ExtractToDirectory(zip, dir);
            Process.Start(new ProcessStartInfo(System.IO.Path.Combine(dir, installer), arguments(dir)) { UseShellExecute = true, Verb = "runas" })?.Dispose();
        }
        catch (IOException x) { Status.Text = $"Couldn't unpack the installer for {name}: {x.Message}"; }
        catch (System.ComponentModel.Win32Exception x) { Status.Text = x.NativeErrorCode == 1223 ? $"{name} was not installed: the Windows prompt was declined." : $"Couldn't start the installer for {name}: {x.Message}"; }
    }
    static void Open(string site) => Process.Start(new ProcessStartInfo(site) { UseShellExecute = true })?.Dispose();
    void FxSoundSite_Click(object o, RoutedEventArgs e) => Open("https://github.com/fxsound2/fxsound-app");
    void CableSite_Click(object o, RoutedEventArgs e) => Open("https://vb-audio.com/Cable/");
    void Releases_Click(object o, RoutedEventArgs e) => Open(Updater.Releases);

    public void SavePages(string dir)
    {
        Directory.CreateDirectory(dir);
        RadioButton[] nav = [NavVolume, NavEq, NavSurround, NavMic, NavSettings];
        foreach (var n in nav)
        {
            n.IsChecked = true; UpdateLayout();
            var bmp = new RenderTargetBitmap((int)Root.ActualWidth, (int)Root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen()) { var r = new Rect(0, 0, Root.ActualWidth, Root.ActualHeight); dc.DrawRectangle(Background, null, r); dc.DrawRectangle(new VisualBrush(Root), null, r); }
            bmp.Render(v);
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(System.IO.Path.Combine(dir, n.Content + ".png")); png.Save(f);
        }
    }
}
