using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Fretline.Audio;
using Fretline.Music;

namespace Fretline;

public partial class MainWindow
{
    Lesson[] choices = [];
    int unlockedString;
    void UpdateUnlocks() =>
        unlockedString = course.FirstOrDefault(l => l.Speed != null && !Completed(l))?.FoundationString ?? instrument.Open.Length;

    bool Available(Lesson unit)
    {
        if (unit.Group != "Foundations" || (unit.FoundationString ?? instrument.Open.Length) <= unlockedString)
            return true;
        // Keep access to exercises already practised before the course was reorganized.
        return profile.History.GetValueOrDefault($"{instrument.Id}/{unit.Group}/{unit.Title}")?.Played > 0;
    }

    void RefreshPath()
    {
        choices = course.Where(l => l.Group == lesson.Group && Available(l)).ToArray();
        var index = Array.IndexOf(course, lesson);
        Next.IsEnabled = index + 1 < course.Length && Available(course[index + 1]) &&
            (lesson.Speed == null || Completed(lesson));
        Prev.IsEnabled = index > 0 && Available(course[index - 1]);
        StringPath.Children.Clear();
        StringPath.Visibility = Show(lesson.Group == "Foundations");
        if (lesson.Group != "Foundations") return;
        var stages = course.Where(l => l.Group == lesson.Group && l.FoundationString == lesson.FoundationString).ToArray();
        Counter.Text = (lesson.FoundationString == null ? "MIXED PRACTICE" : lesson.Speed != null ? "SPEED CHECK"
            : lesson.Recall ? "UNTIMED RECALL" : "GUIDED PRACTICE")
            + $"    /    STEP {Array.IndexOf(stages, lesson) + 1} OF {stages.Length}";
        for (int i = 0; i <= instrument.Open.Length; i++)
        {
            int stage = i;
            bool active = (lesson.FoundationString ?? instrument.Open.Length) == i;
            bool locked = i > unlockedString;
            string name = i == instrument.Open.Length ? "Mix" : Names.Format(instrument.StringLabel(i));
            var button = new Button
            {
                Content = locked ? Label("\uE72E", name) : i < unlockedString ? "✓ " + name : name,
                Padding = new(8, 7, 8, 7), Margin = new(0, 0, 4, 0), MinWidth = 39,
                IsEnabled = !locked,
                ToolTip = locked ? $"Pass the {Names.Format(instrument.StringLabel(i - 1))} string speed check to unlock"
                    : i == instrument.Open.Length ? "Mixed practice" : $"Practice the {name} string"
            };
            button.SetResourceReference(Button.BackgroundProperty, active ? "WarmSurface" : "Surface");
            button.SetResourceReference(Button.ForegroundProperty, active ? "Rust" : i < unlockedString ? "Good" : "Ink");
            button.SetResourceReference(Button.BorderBrushProperty, active ? "WarmLine" : "Line");
            ToolTipService.SetShowOnDisabled(button, true);
            button.Click += (_, _) =>
            {
                var units = choices.Where(l => (l.FoundationString ?? instrument.Open.Length) == stage);
                LoadLesson((units.FirstOrDefault(l => !Completed(l)) ?? units.First()).Title);
            };
            StringPath.Children.Add(button);
        }
    }

    readonly DispatcherTimer countdown = new() { Interval = TimeSpan.FromMilliseconds(50) };
    double? countInEnd, promptStart;
    bool Waiting => run.Goal != null && !run.Finished && promptStart == null;

    void StartRound(object sender, RoutedEventArgs e)
    {
        if (!Connected || modal || !Waiting || countdown.IsEnabled) return;
        CountIn();
    }

    // Keep the prompt concealed and ignore incoming notes until the count-in ends.
    void CountIn()
    {
        countInEnd = NativeClock.NowMs + 2000;
        countdown.Start();
        Draw();
        Ready();
    }

    void TickRound()
    {
        if (countInEnd is double end && NativeClock.NowMs >= end)
        {
            countInEnd = null;
            promptStart = NativeClock.NowMs;
            Draw();
            Ready();
        }
        UpdateClock();
    }

    void PauseRound()
    {
        if (!countdown.IsEnabled) return;
        // Save elapsed time only, since the monotonic clock can change across launches.
        if (promptStart is double start) run.Take.ElapsedMs += Math.Max(0, NativeClock.NowMs - start);
        StopClock();
        Draw();
    }

    void StopClock()
    {
        countdown.Stop();
        promptStart = countInEnd = null;
    }

    void UpdateClock()
    {
        if (run.Goal is not { } goal) return;
        SpeedScore.Text = run.Finished ? $"Goal {goal.Required} / {run.Count}" : $"{run.Score} on time   ·   Goal {goal.Required}";
        double seconds = goal.Seconds - (run.Take.ElapsedMs + (promptStart is double start ? NativeClock.NowMs - start : 0)) / 1000;
        TimeLeft.Text = run.Finished ? $"Best {profile.For(lesson).BestOnTime} / {run.Count}"
            : countInEnd is double end ? $"Starting in {Math.Max(1, Math.Ceiling((end - NativeClock.NowMs) / 1000))}…"
            : seconds <= 0 ? "Keep trying" : $"{seconds:F1} s left";
        Remaining.Visibility = Show(!run.Finished);
        Remaining.Value = Math.Clamp(seconds / goal.Seconds, 0, 1);
        Remaining.Foreground = (System.Windows.Media.Brush)FindResource(seconds < 1 ? "Rust" : "Good");
    }
}
