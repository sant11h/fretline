using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Documents;
using System.Windows.Threading;
using Fretline.Music;
using Fretline.Audio;
using static Fretline.Paint;

namespace Fretline;

public partial class MainWindow : Window
{
    readonly ProfileStore store;
    readonly Profile profile;
    readonly AudioEngine engine;
    readonly DispatcherTimer playback = new();
    readonly Dictionary<string, Button> nav = [];
    ConfigurationWindow? setup;
    NoteNames Names => profile.Names;
    Instrument instrument;
    Lesson[] course = [];
    Lesson lesson = null!;
    Practice run = null!;
    bool loading, labels, playing, modal, closed;
    int epoch;
    bool Connected => engine.Diagnostics != null;
    static Visibility Show(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public MainWindow(string? smoke)
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        store = new(smoke ?? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fretline"));
        engine = new() { GatewayStateFile = store.GatewayStateFile };
        try { profile = store.Load(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { profile = new(); Warning.Text = ex.Message; }
        instrument = Instrument.Library.FirstOrDefault(i => i.Id == profile.InstrumentId) ?? Instrument.Library[0];
        loading = true;
        InstrumentPicker.ItemsSource = Instrument.Library.Select(i => i.Name);
        InstrumentPicker.SelectedIndex = Array.IndexOf(Instrument.Library, instrument);
        profile.InstrumentId = instrument.Id;
        instrument = profile.Configure(instrument);
        Tune.Content = Label("\uE9D9", "Tuner");
        RefreshPresets();
        Setup.Content = Label("\uE713", "Configuration");
        Stats.Content = Label("\uE9D2", "Practice history");
        Again.Content = Label("\uE72C", "Restart");
        for (int i = 0; i < 18; i++)
            Bars.Children.Add(new Rectangle { Width = 4, Margin = new(0, 0, 2, 0), RadiusX = 1, RadiusY = 1 });
        Board.Audition += p => Play(false, instrument.Pitch(p));
        Board.Inspect += p => Explore.Text = p is Position place
            ? $"{Names.Pitch(instrument.Pitch(place))}   ·   {Location(place)}" : "Select a fret to hear it";
        playback.Tick += (_, _) => EndPlayback();
        engine.Detection += e => Dispatcher.InvokeAsync(() => Receive(e), DispatcherPriority.Input);
        engine.Error += message =>
        {
            var session = engine.Diagnostics?.SessionId;
            Dispatcher.InvokeAsync(() =>
            {
                if (closed || !Connected || engine.Diagnostics?.SessionId != session) return;
                tuner?.Close();
                setup?.CloseEditor();
                Disconnect();
                if (setup != null) setup.Failure(message);
                else Status("Check audio input", message, 2);
            });
        };
        loading = false;
        LoadLesson(profile.Lesson);
        Track.SizeChanged += (_, _) => Progress();
        Closing += (_, _) => setup?.CloseEditor();
        Closed += (_, _) =>
        {
            closed = true;
            playback.Stop();
            try { engine.Dispose(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Audio shutdown"); }
            Save();
        };
        if (smoke != null) ContentRendered += (_, _) => Smoke(smoke);
    }

    static StackPanel Label(string glyph, string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock
        {
            Text = glyph,
            FontFamily = new("Segoe Fluent Icons"),
            FontSize = 16,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new(0, 0, 10, 0)
        });
        row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    void Save()
    {
        try { store.Save(profile); }
        catch (Exception ex) { Warning.Text = "Could not save practice history. " + ex.Message; }
    }

    void LoadLesson(string title, bool shuffle = false)
    {
        if (playing) StopPreview();
        loading = true;
        string seedId = instrument.Id + "/" + title;
        if (shuffle || !profile.Seeds.TryGetValue(seedId, out _)) profile.Seeds[seedId] = Random.Shared.Next();
        course = Course.Build(instrument, profile.Key, profile.Seeds[seedId]);
        lesson = course.FirstOrDefault(l => l.Title == title) ?? course[0];
        profile.Lesson = lesson.Title;
        run = new(instrument, lesson, profile.For(lesson));
        labels = false;
        GroupTitle.Text = lesson.Group;
        RefreshNoteNames();
        KeyArea.Visibility = Show(lesson.Transposable);
        Frets.Visibility = Show(lesson.Group == "Fretboard");
        int max = Instrument.Library[InstrumentPicker.SelectedIndex].Frets;
        Frets.ItemsSource = Enumerable.Range(17, max - 16).Select(f => $"{f} frets");
        Frets.SelectedIndex = instrument.Frets - 17;
        Counter.Text = $"LESSON {Picker.SelectedIndex + 1:00}  /  {Picker.Items.Count:00}";
        Next.IsEnabled = lesson != course.Last();
        Prev.IsEnabled = lesson != course.First();
        Groups.Children.Clear();
        nav.Clear();
        string[] icons = ["\uE82D", "\uE80A", "\uE945", "\uE81E", "\uE8FD", "\uECA5", "\uE7F6", "\uE8D6"];
        int i = 0;
        foreach (string group in course.Select(l => l.Group).Distinct())
        {
            bool active = group == lesson.Group;
            var row = Label(icons[i++], group);
            var b = new Button
            {
                Style = (Style)FindResource("Flat"),
                Content = row,
                FontSize = 15,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new(13, 12, 4, 12),
                Margin = new(0, 1, 0, 2),
                Background = Color(active ? "#303B4C" : "#00151F30"),
                Foreground = Color(active ? "#FF996D" : "#CCD7E6")
            };
            b.Click += (_, _) =>
            {
                if (group == lesson.Group) { Picker.IsDropDownOpen = true; return; }
                var choices = course.Where(l => l.Group == group);
                LoadLesson((choices.FirstOrDefault(l => !Completed(l)) ?? choices.First()).Title);
            };
            nav[group] = b;
            Groups.Children.Add(b);
        }
        loading = false;
        LessonScroll.ScrollToTop();
        ResetView();
    }

    bool Completed(Lesson l) => profile.History.Any(pair =>
        (pair.Key == $"{instrument.Id}/{l.Group}/{l.Title}" ||
         pair.Key.StartsWith($"{instrument.Id}/{l.Group}/{l.Title}/", StringComparison.Ordinal)) &&
        pair.Value.Completions > 0);

    void Progress()
    {
        int n = course.Count(Completed);
        Total.Text = $"{n} of {course.Length} lessons complete";
        Fill.Width = Track.ActualWidth * n / course.Length;
    }

    void ResetView()
    {
        Draw();
        Ready();
        Save();
    }

    void ChangeInstrument(object sender, SelectionChangedEventArgs e)
    {
        if (loading || InstrumentPicker.SelectedIndex < 0) return;
        instrument = profile.Configure(Instrument.Library[InstrumentPicker.SelectedIndex]);
        profile.InstrumentId = instrument.Id;
        LoadLesson("Open strings");
    }

    void ChangeFrets(object sender, SelectionChangedEventArgs e)
    {
        if (loading || Frets.SelectedIndex < 0) return;
        profile.FretCounts[instrument.Id] = 17 + Frets.SelectedIndex;
        instrument = profile.Configure(Instrument.Library[InstrumentPicker.SelectedIndex]);
        var units = Course.Build(instrument, profile.Key, 0);
        LoadLesson(units.Any(l => l.Title == lesson.Title) ? lesson.Title : units.Last(l => l.Recall).Title);
    }

    // Redraw display text without replacing the active take or ear-training reference.
    void RefreshNoteNames()
    {
        bool previous = loading;
        loading = true;
        Keys.ItemsSource = Notes.Keys.Select(Names.Format);
        Keys.SelectedIndex = profile.Key;
        TitleText.Text = lesson.DisplayTitle(Names);
        Guide.Text = lesson.DisplayGuide(Names);
        var units = course.Where(l => l.Group == lesson.Group).ToArray();
        Picker.ItemsSource = units.Select(u => u.DisplayTitle(Names));
        Picker.SelectedIndex = Array.IndexOf(units, lesson);
        loading = previous;
    }

    void ChangeLesson(object sender, SelectionChangedEventArgs e)
    {
        if (!loading && Picker.SelectedIndex >= 0)
            LoadLesson(course.Where(l => l.Group == lesson.Group).ElementAt(Picker.SelectedIndex).Title);
    }

    void ChangeKey(object sender, SelectionChangedEventArgs e)
    {
        if (loading || Keys.SelectedIndex < 0) return;
        profile.Key = Keys.SelectedIndex;
        LoadLesson(lesson.Title);
    }

    void Advance(object sender, RoutedEventArgs e)
    {
        if (Next.IsEnabled) LoadLesson(course[Array.IndexOf(course, lesson) + 1].Title);
    }

    void Previous(object sender, RoutedEventArgs e)
    {
        if (Prev.IsEnabled) LoadLesson(course[Array.IndexOf(course, lesson) - 1].Title);
    }

    void Restart(object sender, RoutedEventArgs e)
    {
        run.Restart();
        LoadLesson(lesson.Title, true);
    }

    void RepeatMisses(object sender, RoutedEventArgs e) { if (playing) StopPreview(); run.Restart(true); ResetView(); }
    void Hint(object sender, RoutedEventArgs e) { run.Reveal(); Draw(); Save(); }
    void ShowLabels(object sender, RoutedEventArgs e) { labels = !labels; if (labels && lesson.Recall) run.Reveal(); Draw(); Save(); }

    string Location(Position p) => $"{Names.Format(instrument.StringLabel(p.String))} string  ·  " + (p.Fret == 0 ? "Open" : $"Fret {p.Fret}");
    string Spelling(Target step) => step.Spelling ?? Notes.Name(instrument.Pitch(step.Place), false);
    string NoteName(Target step) => Names.Format(Spelling(step));

    string Octave(Target step)
    {
        int midi = instrument.Pitch(step.Place);
        int natural = "C D EF G A B".IndexOf(Spelling(step)[0]);
        return ((int)Math.Round((midi - natural) / 12.0) - 1).ToString();
    }

    void DrawBoard()
    {
        bool shown = run.ShowPosition && !run.Finished;
        var pattern = lesson.Transposable && run.Take.Review == null
            ? lesson.Steps.DistinctBy(t => t.Place).ToDictionary(t => t.Place, NoteName) : [];
        ShapeLabel.Visibility = ShapeDot.Visibility = Show(pattern.Count > 0);
        TargetLabel.Visibility = TargetDot.Visibility = Show(shown);
        Board.Set(instrument, shown ? run.Current.Place : null, labels,
            lesson.Ear && run.Hidden ? 0 : run.Current.Place.Fret, NoteName(run.Current), pattern, Names);
        Labels.Content = Label(labels ? "\uED1A" : "\uE890", labels ? "Hide note names" : "Show note names");
    }

    void Draw()
    {
        var step = run.Current;
        Note.Inlines.Clear();
        Note.Inlines.Add(new Run(run.Finished ? "✓" : run.Hidden ? "?" : NoteName(step)));
        if (!run.Finished && !run.Hidden) Note.Inlines.Add(new Run(Octave(step)) { FontSize = 25 });
        Role.Text = run.Finished ? "SESSION RESULT" : run.Hidden ? "MATCH BY EAR" : step.Role.ToUpperInvariant();
        Position.Text = run.Finished ? $"{run.Unaided} of {run.Count} first try without hints"
            : run.Hidden ? (step.Reference is int r ? $"After {Names.Pitch(r)}, play the second note" : "Match the open string")
            : run.ShowPosition ? Location(step.Place) : $"{Names.Format(instrument.StringLabel(step.Place.String))} string";
        Reveal.Visibility = Show(!run.ShowPosition && !run.Finished);
        Reveal.Content = lesson.Ear ? "Reveal note" : "Show fret";
        Hear.Content = Label("\uE767", lesson.Ear ? run.Heard ? "Replay" : "Listen" : "Hear note");
        Demo.Visibility = Show(!lesson.Ear && !lesson.Recall);
        Demo.Content = Label("\uE768", "Hear sequence");
        Demo.IsEnabled = !playing;
        Hear.IsEnabled = !playing;
        Hear.Visibility = Show(!run.Finished);
        DrawBoard();
        Sequence.Children.Clear();
        StepNumber.Text = (run.Take.Review == null ? "" : "Review   ·   ") + $"{run.Take.Index} / {run.Count} played";
        for (int i = 0; i < run.Count; i++)
        {
            bool done = i < run.Take.Index, current = !run.Finished && i == run.Take.Index;
            bool hidden = lesson.Ear && !done && !(current && run.Revealed);
            var t = run.Step(i);
            string text = hidden ? "?" : NoteName(t) + Octave(t);
            var cell = new Border
            {
                BorderBrush = Color(current ? "#ED7343" : done ? "#A7DBCA" : "#DCE2E9"),
                Background = Color(current ? "#FFF0E7" : done ? "#E0F5EB" : "#FFFFFF"),
                BorderThickness = new(current ? 2 : 1),
                MinWidth = 52,
                Height = 44,
                CornerRadius = new(8),
                Margin = new(0, 0, 7, 7),
                Child = new TextBlock
                {
                    Text = (done ? "✓ " : "") + text,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new(8, 0, 8, 0),
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Color(current ? "#BA3D16" : done ? "#116049" : "#576477")
                }
            };
            if (done || (!lesson.Ear && !lesson.Recall)) cell.ToolTip = Location(t.Place) + "   ·   " + t.Role;
            Sequence.Children.Add(cell);
        }
        Review.Visibility = Show(run.Finished && run.NeedsReview);
        Continue.Visibility = Show(run.Finished && Next.IsEnabled);
        Progress();
    }
}
