using System.Windows;
using System.Windows.Controls;
using Fretline.Audio;
using Fretline.Music;

namespace Fretline;

public partial class ConfigurationWindow : Window
{
    readonly AudioEngine engine;
    readonly Profile profile;
    readonly DeviceInfo[] windowsOutputs = [];
    readonly int[] sizes = [0, 32, 64, 128, 256, 512];

    public ConfigurationWindow(AudioEngine engine, Profile profile, string? message)
    {
        this.engine = engine;
        this.profile = profile;
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        ThemePicker.ItemsSource = Enum.GetValues<ThemeChoice>();
        ThemePicker.SelectedItem = profile.Theme;
        ThemePicker.SelectionChanged += (_, _) =>
        {
            if (ThemePicker.SelectedItem is not ThemeChoice choice) return;
            profile.Theme = choice;
            ((App)Application.Current).ChooseTheme(choice);
        };
        Letters.Checked += ChooseNames;
        Solfege.Checked += ChooseNames;
        (profile.UseSolfege ? Solfege : Letters).IsChecked = true;
        Channels.ItemsSource = Enumerable.Range(1, 64);
        Channels.SelectedItem = profile.Audio.Channel;
        Buffers.ItemsSource = sizes.Select(x => x == 0 ? "Driver default" : $"{x} frames");
        Buffers.SelectedIndex = Math.Max(0, Array.IndexOf(sizes, profile.Audio.BufferFrames));
        Gate.Value = profile.Audio.AttemptThresholdDb;
        Value.Text = $"{Gate.Value:F0} dBFS";
        Gate.ValueChanged += Adjust;
        (profile.PreferGateway ? Gateway : Clean).IsChecked = true;
        Clean.Checked += SelectSound;
        Gateway.Checked += SelectSound;
        MonitorOnStart.IsChecked = profile.MonitorOnStart;
        MonitorOnStart.Checked += (_, _) => profile.MonitorOnStart = true;
        MonitorOnStart.Unchecked += (_, _) => profile.MonitorOnStart = false;
        Volume.Value = profile.MonitorDb;
        Volume.ValueChanged += (_, _) => AdjustVolume();
        try { windowsOutputs = AudioEngine.ListOutputs(); }
        catch (Exception ex) { message ??= ex.Message; }
        Closing += (_, _) => CloseEditor();
        Update(false);
        try
        {
            var list = AudioEngine.ListDevices().OrderByDescending(d => d.DeviceId.StartsWith("asio:MiniFuse")).ToArray();
            Devices.DisplayMemberPath = nameof(DeviceInfo.Label);
            Devices.ItemsSource = list;
            Devices.SelectedItem = list.FirstOrDefault(d => d.DeviceId == profile.Audio.DeviceId) ??
                list.FirstOrDefault(d => d.Backend == "asio" && d.Label.Contains("MiniFuse")) ??
                list.FirstOrDefault(d => d.Backend == "wasapi" && !d.Label.Contains("Loopback")) ?? list.FirstOrDefault();
            Start.IsEnabled = Devices.SelectedItem != null;
            if (list.Length == 0) message = "No inputs found. Connect a device and reopen Configuration.";
        }
        catch (Exception ex) { message = ex.Message; }
        if (message != null) Info.Text = message;
    }

    void ChooseNames(object sender, RoutedEventArgs e)
    {
        profile.UseSolfege = sender == Solfege;
        var instrument = Instrument.Library.First(i => i.Id == profile.InstrumentId);
        PreviewNotes.Text = string.Join("    ", instrument.Open.Select(midi => profile.Names.Pitch(midi)));
    }

    void Selected(object sender, SelectionChangedEventArgs e) =>
        Buffers.IsEnabled = Devices.SelectedItem is DeviceInfo { Backend: "asio" };
    void Adjust(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Value.Text = $"{e.NewValue:F0} dBFS";
        engine.SetAttemptThresholdDb(e.NewValue);
        profile.Audio = profile.Audio with { AttemptThresholdDb = e.NewValue };
    }
    public void ShowLevel(DetectionEvent e)
    {
        if (engine.Monitor is { Failure: not null, Enabled: false } && MonitorSwitch.IsEnabled && profile.PreferGateway)
            RefreshMonitor();
        if (MonitorTab.IsSelected) UpdateLevels();
        Level.Value = Math.Max(-60, 20 * Math.Log10(Math.Max(e.Rms, .000001)));
        Tuner.Text = $"{Level.Value:F0} dBFS" + (e.Frame is { } p ?
            $"     {profile.Names.Pitch(p.Midi)}    {p.Frequency:F1} Hz    {p.Cents:+0;-0;0} cents" : "     Pluck a string");
        if (engine.Diagnostics is { } d) Info.Text = Diagnostics(d);
    }

    static string Diagnostics(AudioDiagnostics d) =>
        $"{d.Device}  ·  Ch {d.Channel}  ·  {d.SampleRate} Hz\n" +
        (d.BufferFrames is int b ? $"{b} frames  ·  " : "") +
        $"{d.WindowMs:F1} ms pitch window  ·  {d.DroppedPackets} dropped packets";

    void Update(bool applied)
    {
        UpdateOutputs();
        AdjustVolume();
        RefreshMonitor();
        Stop.IsEnabled = engine.Diagnostics != null;
        Info.Text = engine.Diagnostics is { } d ? Diagnostics(d) : "Input disconnected";
        if (!applied) { Level.Value = -60; Tuner.Text = "Waiting for signal"; }
    }
    void Apply(object sender, RoutedEventArgs e)
    {
        if (Devices.SelectedItem is not DeviceInfo device) return;
        try
        {
            var settings = new AudioSettings(device.DeviceId, Channels.SelectedIndex + 1,
                Buffers.IsEnabled ? sizes[Buffers.SelectedIndex] : 0, AttemptThresholdDb: Gate.Value);
            CloseEditor();
            string? id = profile.OutputId;
            if (id?.StartsWith(AudioEngine.PairPrefix, StringComparison.Ordinal) == true &&
                profile.Audio.DeviceId != settings.DeviceId) id = null;
            engine.Open(settings, id);
            profile.OutputId = id;
            profile.Audio = settings;
            Update(true);
        }
        catch (Exception ex) { Failure(ex.Message); }
    }
    void Disconnect(object sender, RoutedEventArgs e)
    {
        try { CloseEditor(); engine.Close(); Update(false); }
        catch (Exception ex) { Failure(ex.Message); }
    }
    public void Failure(string text) { Update(false); AudioTab.IsSelected = true; Info.Text = text; }

    GatewayWindow? editor;
    public void CloseEditor() => editor?.Close();

    void SelectSound(object sender, RoutedEventArgs e)
    {
        engine.Monitor?.Mute();
        profile.PresetName = null;
        profile.PreferGateway = sender == Gateway;
        if (!profile.PreferGateway) CloseEditor();
        RefreshMonitor();
    }

    void AdjustVolume()
    {
        if (profile.MonitorDb != Volume.Value) profile.PresetName = null;
        profile.MonitorDb = Volume.Value;
        VolumeLabel.Text = $"{Volume.Value:F0} dB";
        engine.Monitor?.SetVolume(Volume.Value);
    }

    void UpdateOutputs()
    {
        Outputs.SelectionChanged -= ChangeOutput;
        var outputs = engine.AsioOutputs.ToList();
        if (outputs.Count == 0) outputs.Add(AudioEngine.DefaultOutput);
        var id = profile.OutputId;
        if (engine.Monitor == null && id?.StartsWith(AudioEngine.PairPrefix, StringComparison.Ordinal) == true &&
            int.TryParse(id[(id.LastIndexOf('/') + 1)..], out var first))
            outputs.Add(new(id, $"ASIO {first + 1}–{first + 2}  ·  Saved output", "asio"));
        outputs.AddRange(windowsOutputs);
        Outputs.ItemsSource = outputs;
        Outputs.SelectedItem = outputs.FirstOrDefault(o => o.DeviceId == id) ?? outputs[0];
        if (Outputs.SelectedIndex == 0) profile.OutputId = null;
        Outputs.SelectionChanged += ChangeOutput;
    }

    void ChangeOutput(object sender, SelectionChangedEventArgs e)
    {
        if (Outputs.SelectedItem is not DeviceInfo device) return;
        string? id = device.DeviceId == "" ? null : device.DeviceId;
        try
        {
            if (engine.Monitor != null) engine.SelectOutput(id);
            profile.OutputId = id;
            RefreshMonitor();
        }
        catch (Exception ex)
        {
            Outputs.SelectionChanged -= ChangeOutput;
            Outputs.SelectedItem = Outputs.Items.Cast<DeviceInfo>().First(o => o.DeviceId == (engine.OutputId ?? ""));
            Outputs.SelectionChanged += ChangeOutput;
            RefreshMonitor();
            MonitorInfo.Text = "Could not open playback device. " + ex.Message;
        }
    }

    void TestPlayback(object sender, RoutedEventArgs e)
    {
        if (engine.Monitor == null) return;
        try { engine.TestOutput(); }
        catch (Exception ex) { MonitorInfo.Text = ex.Message; }
    }

    void UpdateLevels()
    {
        static void Show(float peak, ProgressBar meter, TextBlock label)
        {
            meter.Value = 20 * Math.Log10(Math.Max(peak, 0.000001f));
            label.Text = meter.Value <= meter.Minimum ? "—" : $"{meter.Value:F0} dBFS";
        }
        Show(engine.Monitor?.InputPeak ?? 0, InputMeter, InputDb);
        Show(engine.Monitor?.OutputPeak ?? 0, OutputMeter, OutputDb);
    }

    void RefreshMonitor()
    {
        var monitor = engine.Monitor;
        UpdateLevels();
        TestOutput.IsEnabled = monitor != null;
        OutputHint.Text = Outputs.SelectedItem is DeviceInfo { Backend: "wasapi" }
            ? "Bass and lesson notes play through Windows. This adds latency."
            : engine.AsioLatencyMs is double ms
                ? $"Direct ASIO  ·  {engine.Diagnostics!.BufferFrames} frames  ·  {ms:F1} ms driver input + output"
                : "Connect an ASIO device to see its available stereo outputs.";
        SoundHint.Text = profile.PreferGateway ? "Open Gateway to load a .nam amp and optional .wav cabinet IR." :
            "Hear the unprocessed input. The tuner always uses this signal.";
        bool active = monitor?.Enabled == true;
        bool amp = profile.PreferGateway;
        bool missing = amp && !GatewayEffect.Installed;
        bool failed = amp && monitor?.Failure != null;
        MonitorSwitch.Content = active ? "Mute monitor" : "Enable monitor";
        MonitorSwitch.IsEnabled = active || (monitor != null && !missing && !failed);
        EditorButton.IsEnabled = monitor != null && amp && !missing && !failed;
        MonitorInfo.Text = missing ? "Install the 64-bit Gateway VST3 or choose Clean." :
            monitor == null ? "In Audio, select an ASIO device with stereo output and choose Apply and listen." :
            failed ? $"Gateway muted. Reconnect the input to retry. {monitor.Failure}" :
            $"{(active ? "On" : "Muted")}  ·  {engine.Diagnostics!.Device}  ·  Input {engine.Diagnostics.Channel}";
    }

    void ToggleMonitor(object sender, RoutedEventArgs e)
    {
        if (engine.Monitor is not { } monitor) return;
        try
        {
            if (monitor.Enabled) monitor.Mute();
            else monitor.Enable(profile.PreferGateway);
            RefreshMonitor();
        }
        catch (Exception error) { MonitorInfo.Text = error.Message; }
    }

    void EditGateway(object sender, RoutedEventArgs e)
    {
        if (editor != null) { editor.Activate(); return; }
        if (engine.Monitor is not { } monitor) return;
        try
        {
            editor = new GatewayWindow(monitor.LoadGateway()) { Owner = this };
            editor.Closed += (_, _) =>
            {
                monitor.SetEditing(false);
                editor = null;
            };
            monitor.SetEditing(true);
            editor.Open();
            profile.PresetName = null;
            RefreshMonitor();
        }
        catch (Exception error)
        {
            CloseEditor();
            MonitorInfo.Text = error.Message;
        }
    }
    void Done(object sender, RoutedEventArgs e) => Close();
}
