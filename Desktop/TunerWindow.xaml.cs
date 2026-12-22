using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Fretline.Audio;
using Fretline.Music;
using static Fretline.Paint;

namespace Fretline;

public partial class TunerWindow : Window
{
    readonly NoteNames names;
    readonly Instrument instrument;
    readonly Func<string> start;
    readonly Border needle = new() { Width = 5, Height = 54, CornerRadius = new(2.5) };
    int? target;
    int? lastMidi;
    double filtered;
    int empty;
    bool listening;

    public TunerWindow(Instrument instrument, NoteNames names, string? device, Func<string> start)
    {
        InitializeComponent();
        this.instrument = instrument;
        this.names = names;
        this.start = start;
        Tuning.Text = $"{instrument.Name}   ·   {names.Pitch(69)} = 440 Hz";
        for (int i = -10; i <= 10; i++)
        {
            double x = 235 + i * 23.5;
            double height = i == 0 ? 38 : i % 5 == 0 ? 30 : 15;
            Scale.Children.Add(new Line { X1 = x, X2 = x, Y1 = 27 - height / 2, Y2 = 27 + height / 2,
                Stroke = Color(Math.Abs(i) <= 1 ? "#74E3B7" : "#8193A9"), StrokeThickness = 2 });
        }
        Scale.Children.Add(needle);
        foreach (int midi in new[] { -1 }.Concat(instrument.Open))
        {
            var button = new Button { Content = midi < 0 ? "Auto" : names.Pitch(midi),
                Margin = new(3, 0, 3, 0), Padding = new(3, 10, 3, 10), Tag = midi };
            button.Click += (_, _) => SelectTarget(midi < 0 ? null : midi);
            Targets.Children.Add(button);
        }
        SelectTarget(null);
        SetInput(device);
    }

    void SetInput(string? device)
    {
        listening = device != null;
        StartInput.Visibility = listening ? Visibility.Collapsed : Visibility.Visible;
        Source.Text = device == null ? "   Input off" : device + "   ·   Scoring paused";
        ResetReading();
    }

    void Start(object sender, RoutedEventArgs e)
    {
        try { SetInput(start()); }
        catch (Exception ex) { Hint.Text = ex.Message; }
    }

    void SelectTarget(int? midi)
    {
        target = midi;
        foreach (Button b in Targets.Children)
        {
            bool selected = (int)b.Tag == (midi ?? -1);
            b.SetResourceReference(Button.BackgroundProperty, selected ? "Action" : "Surface");
            b.SetResourceReference(Button.ForegroundProperty, selected ? "ActionText" : "Ink");
        }
        Hint.Text = midi is int m
            ? $"Target {names.Pitch(m)}  ·  {440 * Math.Pow(2, (m - 69) / 12d):F2} Hz. Pluck that open string and move the needle to the center."
            : "Pluck one string at a time. Auto finds the closest note. Choose an open string above to hold its target while you tune.";
        ResetReading();
    }

    void ResetReading()
    {
        lastMidi = null;
        empty = 0;
        Pitch.Text = "—";
        Reading.Text = "In tune within ±5 cents";
        Direction.Text = listening ? "Pluck a string" : "Ready to tune";
        Direction.Foreground = Color("#D6E2EE");
        needle.Visibility = Visibility.Hidden;
    }

    public void Display(PitchFrame? frame)
    {
        if (frame == null)
        {
            if (lastMidi.HasValue && ++empty >= 6) ResetReading();
            return;
        }
        empty = 0;
        int goal = target ?? frame.Midi;
        double cents = (frame.Midi - goal) * 100d + frame.Cents;
        filtered = lastMidi == frame.Midi ? filtered * .6 + cents * .4 : cents;
        lastMidi = frame.Midi;
        bool centered = Math.Abs(filtered) <= 5;
        var accent = Color(centered ? "#74E3B7" : "#FF996D");
        Pitch.Text = names.Pitch(frame.Midi);
        Reading.Text = $"{frame.Frequency:F2} Hz    ·    {filtered:+0.0;-0.0;0.0} cents";
        Direction.Text = centered ? "In tune" : filtered < 0 ? "Flat  ·  Tune up" : "Sharp  ·  Tune down";
        Direction.Foreground = needle.Background = accent;
        Canvas.SetLeft(needle, 235 + Math.Clamp(filtered, -50, 50) * 4.7 - needle.Width / 2);
        needle.Visibility = Visibility.Visible;
    }

    void Done(object sender, RoutedEventArgs e) => Close();
}

public partial class MainWindow
{
    TunerWindow? tuner;

    void OpenTuner(object sender, RoutedEventArgs e)
    {
        if (playing) StopPreview();
        bool wasConnected = Connected;
        modal = true;
        Arm();
        try
        {
            tuner = new(instrument, Names, engine.Diagnostics?.Device, () =>
            {
                var input = engine.Open(profile.Audio);
                Arm();
                return input.Device;
            }) { Owner = this };
            tuner.ShowDialog();
        }
        finally
        {
            tuner = null;
            modal = false;
            if (!wasConnected && Connected) Disconnect();
            else Ready();
        }
    }
}
