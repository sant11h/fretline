using System.Windows;
using System.Windows.Controls;
using Fretline.Audio;
using Fretline.Music;

namespace Fretline;

public partial class ConfigurationWindow : Window
{
    readonly AudioEngine engine;
    readonly Profile profile;
    readonly int[] sizes = [0, 32, 64, 128, 256, 512];

    public ConfigurationWindow(AudioEngine engine, Profile profile, string? message)
    {
        this.engine = engine;
        this.profile = profile;
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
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
            engine.Open(settings);
            profile.Audio = settings;
            Update(true);
        }
        catch (Exception ex) { Failure(ex.Message); }
    }
    void Disconnect(object sender, RoutedEventArgs e)
    {
        try { engine.Close(); Update(false); }
        catch (Exception ex) { Failure(ex.Message); }
    }
    public void Failure(string text) { Update(false); Info.Text = text; }
    void Done(object sender, RoutedEventArgs e) => Close();
}
