using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Fretline.Audio;
using Fretline.Music;
using static Fretline.Paint;

namespace Fretline;

public partial class MainWindow
{
    Practice? referenceRun;
    void Arm()
    {
        int? target = !Waiting && !playing && !modal && !run.Finished && (!lesson.Ear || run.Heard) ? run.Midi : null;
        engine.Control(new(++epoch, true, playing, true, target));
    }

    void Ready()
    {
        Arm();
        RefreshMonitorAction();
        BeginRound.IsEnabled = Connected && !modal;
        Connect.Content = Label(Connected ? "\uE71A" : "\uE720", Connected ? "Stop listening" : "Start listening");
        if (Connected)
        {
            Connect.Background = Color("#116750");
            Connect.Foreground = Color("#FFFFFF");
        }
        else
        {
            Connect.ClearValue(Button.BackgroundProperty);
            Connect.ClearValue(Button.ForegroundProperty);
        }
        Connect.ToolTip = Connected ? $"{engine.Diagnostics?.Device}  ·  Input {engine.Diagnostics?.Channel}" : "Choose an input and play";
        if (!Connected) Meter(null);
        if (playing) Status("Listen first", "Scoring pauses during playback.");
        else if (run.Goal is { } goal && run.Finished)
        {
            string next = course[Array.IndexOf(course, lesson) + 1].DisplayTitle(Names);
            Status(run.Passed ? "Speed check passed" : "Keep practising",
                run.Passed ? $"Next up  ·  {next}" : $"Aim for {goal.Required} on time. Review the orange notes or try a new shuffle.",
                run.Passed ? 1 : 2);
        }
        else if (run.Finished)
            Status(run.Take.Review == null ? "Lesson complete" : "Review complete",
                $"{run.Count} correct in {run.Take.Attempts} plucks. " +
                (run.NeedsReview ? "Review the notes you missed or revealed." : "Every note on the first try."), 1);
        else if (!Connected)
            Status("Ready when you are", "Select Start listening to practice with your instrument.");
        else if (Waiting) Status(countInEnd == null ? "Ready for the speed check" : "Get ready",
            countInEnd == null ? "Start the round when you’re ready. You’ll get a two-second count-in." : "Watch for the first note.");
        else if (lesson.FoundationString != null && !lesson.Recall && run.Take.Index == 0 && run.Current.Place.Fret == 0)
            Status("Play the open string", "Then press just behind each marked fret. Mute the string between notes.");
        else if (lesson.Ear && !run.Heard) Status("Listen to the reference", "Press Listen, then play your answer.");
        else Status("Listening", "Pluck one note at a time. Mute between notes.");
    }

    void Status(string title, string body, int state = 0)
    {
        Feedback.Text = title;
        Detail.Text = body;
        StatusDisc.SetResourceReference(Border.BackgroundProperty,
            state switch { 1 => "GoodSurface", 2 => "WarmSurface", _ => "QuietSurface" });
        StatusIcon.SetResourceReference(TextBlock.ForegroundProperty,
            state switch { 1 => "Good", 2 => "Rust", _ => "Muted" });
        StatusIcon.Text = state switch { 1 => "\uE73E", 2 => "\uE7BA", _ => playing ? "\uE767" : "\uE720" };
    }

    void Meter(DetectionEvent? input)
    {
        double db = 20 * Math.Log10(Math.Max(input?.Rms ?? 0, .000001));
        for (int i = 0; i < Bars.Children.Count; i++)
        {
            double mark = -60 + (i + .5) * 60 / Bars.Children.Count;
            var bar = (Rectangle)Bars.Children[i];
            if (db < mark) bar.ClearValue(Shape.FillProperty);
            else bar.Fill = Color(mark >= -3 ? "#DA5524" : mark < profile.Audio.AttemptThresholdDb ? "#91A3B8" : "#0AA47A");
        }
        Detected.Text = input?.Frame is { } f ? Names.Pitch(f.Midi) : "—";
        Cents.Text = input?.Frame is { } note ? $"{note.Cents:+0;-0;0} cents" : Connected ? $"{Math.Max(-60, db):F0} dBFS" : "Input off";
    }

    void Receive(DetectionEvent e)
    {
        if (closed) return;
        if (setup != null) { setup.ShowLevel(e); return; }
        if (tuner != null) { if (e.Generation == epoch) tuner.Display(e.Frame); return; }
        if (engine.Monitor is { Failure: not null, Enabled: false } && monitorActive)
            RefreshMonitorAction();
        if (playing || modal || epoch != e.Generation) return;
        Meter(e);
        if (Waiting || e is not { Stable: true, Frame: { } p }) return;
        if (e.TimestampMs < promptStart) return;
        double? response = run.Take.ElapsedMs + (e.TimestampMs - promptStart);
        var expected = run.Midi;
        var previous = run.Current;
        Result result = run.Play(p.Midi, response);
        if (result == Result.Ignored) return;
        if (result == Result.Wrong)
        {
            int delta = expected - p.Midi;
            string adjustment = Math.Abs(delta) == 12 ? "an octave" :
                $"{Math.Abs(delta)} semitone{(Math.Abs(delta) == 1 ? "" : "s")}";
            string hint = run.Hidden ? "Listen again and try a " + (delta > 0 ? "higher" : "lower") + " pitch."
                : $"Go {delta switch { > 0 => "up", _ => "down" }} {adjustment}. " +
                  (run.ShowPosition ? Location(run.Current.Place) : "Try again on the suggested string.");
            Status($"Heard {Names.Pitch(p.Midi)}  ·  Try again", hint, 2);
        }
        else
        {
            if (lesson.Recall) labels = false;
            if (run.Goal != null)
            {
                if (run.Finished)
                {
                    StopClock();
                    if (run.Passed)
                    {
                        UpdateUnlocks();
                        RefreshNoteNames();
                    }
                }
                else promptStart = NativeClock.NowMs;
            }
            Draw();
            Ready();
            string played = NoteName(previous) + Octave(previous);
            if (!run.Finished)
            {
                string tip = lesson.Ear ? "Press Listen for the next sound." : $"Next up  ·  {NoteName(run.Current)}{Octave(run.Current)}";
                if (run.Goal != null)
                {
                    bool scored = run.OnTime(run.Take.Index - 1);
                    Status($"{played}  ·  {response / 1000:F1} s" + (scored ? "  ·  On time" : "  ·  Review later"), tip, scored ? 1 : 0);
                }
                else Status($"Correct  ·  {played}" + (previous.Reference != null ? $"  ·  {previous.Role}" : ""), tip, 1);
            }
            else if (previous.Reference != null) Detail.Text = $"{played}  ·  {previous.Role}.  " + Detail.Text;
        }
        // Let WPF paint the result before writing progress to disk.
        if (run.Finished) Save();
        else Dispatcher.InvokeAsync(Save, System.Windows.Threading.DispatcherPriority.Background);
    }

    void Toggle(object sender, RoutedEventArgs e)
    {
        if (Connected) { Disconnect(); return; }
        if (profile.Audio.DeviceId == null) { Configure(sender, e); return; }
        try { engine.Open(profile.Audio, profile.OutputId); }
        catch (Exception ex) { OpenSettings(ex.Message); return; }

        // Only a deliberate Start listening restores monitoring. Ready also
        // runs after each note and must never undo a manual mute.
        try { profile.StartMonitor(engine.Monitor); }
        catch (Exception ex)
        {
            OpenSettings($"Monitor muted. {ex.Message}", monitor: true);
            return;
        }
        Ready();
    }
    void Disconnect()
    {
        PauseRound();
        try { engine.Close(); }
        catch (Exception ex) { Warning.Text = ex.Message; }
        Ready();
    }
    void Configure(object sender, RoutedEventArgs e) => OpenSettings(null);
    bool monitorActive;
    void RefreshMonitorAction()
    {
        var monitor = engine.Monitor;
        MonitorAction.Visibility = Show(monitor != null);
        monitorActive = monitor?.Enabled == true;
        MonitorAction.Content = monitorActive
            ? Label("\uE74F", monitor!.UsingGateway ? "Mute Gateway" : "Mute monitor")
            : Label("\uE767", monitor?.Failure != null && profile.PreferGateway ? "Gateway muted" : "Monitor");
    }

    void MonitorClick(object sender, RoutedEventArgs e)
    {
        if (engine.Monitor is { Enabled: true } monitor)
        {
            monitor.Mute();
            RefreshMonitorAction();
        }
        else OpenSettings(null, true);
    }

    void OpenSettings(string? message, bool monitor = false)
    {
        modal = true;
        var previousNames = Names;
        setup = new(engine, profile, message) { Owner = this };
        if (monitor)
        {
            setup.MonitorTab.IsSelected = true;
            if (message != null) setup.MonitorInfo.Text = message;
        }
        setup.ShowDialog();
        setup = null;
        RefreshPresets();
        modal = false;
        if (Names != previousNames)
        {
            RefreshNoteNames();
            Draw();
            Meter(null);
        }
        Ready();
        Save();
    }
    void Listen(object sender, RoutedEventArgs e)
    {
        if (run.Current.Reference is int root) Play(true, root, run.Midi);
        else Play(true, run.Midi);
    }

    void Demonstrate(object sender, RoutedEventArgs e)
    {
        if (playing) { StopPreview(); Ready(); return; }
        Play(false, Enumerable.Range(0, run.Count).Select(i => instrument.Pitch(run.Step(i).Place)).ToArray());
        if (!playing) return;
        Demo.Content = Label("\uE71A", "Stop preview");
        Demo.IsEnabled = true;
        Status("Playing the sequence", "Listen to the pattern before playing it back.");
    }

    void StopPreview()
    {
        engine.StopTone();
        referenceRun = null;
        EndPlayback();
    }

    void Play(bool isReference, params int[] notes)
    {
        if (playing) return;
        playing = true;
        referenceRun = isReference ? run : null;
        Arm();
        Hear.IsEnabled = Demo.IsEnabled = false;
        try
        {
            int duration = engine.Play(notes);
            Status(isReference ? "Listen first" : $"Preview  ·  {Names.Pitch(notes[0])}", "Scoring pauses during playback.");
            playback.Interval = TimeSpan.FromMilliseconds(duration + 230);
            playback.Start();
        }
        catch (Exception ex)
        {
            referenceRun = null;
            EndPlayback();
            Status("Playback unavailable", ex.Message, 2);
        }
    }
    void EndPlayback()
    {
        playback.Stop();
        playing = false;
        if (referenceRun == run) run.Listened();
        referenceRun = null;
        Draw();
        Ready();
    }
}
