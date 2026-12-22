using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Fretline.Audio;
using Fretline.Music;

namespace Fretline;

public partial class MainWindow
{
    async void Smoke(string path)
    {
        var log = new List<string>();
        void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
            log.Add("PASS " + name);
        }
        void Snapshot(string name, Window? window = null)
        {
            var root = (FrameworkElement)(window ?? this).Content;
            root.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using var stream = File.Create(System.IO.Path.Combine(path, name + ".png"));
            png.Save(stream);
        }
        void Pluck(int midi, int? generation = null)
        {
            var detector = new PitchProcessor(48000, 2048);
            detector.Reset(generation ?? epoch, true, 0, run.Midi);
            for (int i = 0; i < 12000; i++)
            {
                double t = i / 48000d;
                var block = detector.Push((float)(.2 * Math.Sin(Math.Tau * 440 * Math.Pow(2, (midi - 69) / 12d) * t)), t * 1000);
                if (block is { Stable: true }) { Receive(block); return; }
            }
            throw new Exception("No pitch " + midi);
        }

        async Task SelectNames(bool solfege)
        {
            var interaction = Dispatcher.InvokeAsync(() =>
            {
                var window = setup ?? throw new Exception("Configuration did not open");
                try
                {
                    Check(window.AudioTab.IsSelected && window.AudioActions.IsVisible, "Audio tab opens first");
                    Check(window.Solfege.IsChecked == !solfege, "Reopen with current note naming");
                    window.DisplayTab.IsSelected = true;
                    (solfege ? window.Solfege : window.Letters).IsChecked = true;
                    window.UpdateLayout();
                    Check(!window.AudioActions.IsVisible && window.PreviewNotes.Text.StartsWith(solfege ? "Mi1" : "E1"),
                        "Display preview follows selection");
                    if (solfege) Snapshot("display", window);
                    window.AudioTab.IsSelected = true;
                    window.ShowLevel(new(0, new(28, 41.2, 0, 1, .2), false, 0, 0, .2, "confirmation"));
                    Check(window.Tuner.Text.Contains(solfege ? "Mi1" : "E1"), "Configuration tuner");
                }
                finally { window.Finish.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Setup.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await interaction;
        }

        try
        {
            Directory.CreateDirectory(path);
            Check(profile.InstrumentId == "bass4" && run.Midi == 28, "Default bass");
            Snapshot("practice");
            var app = (App)Application.Current;
            var original = run;
            var themeWindow = new ConfigurationWindow(engine, profile, null) { Owner = this };
            themeWindow.Show();
            themeWindow.DisplayTab.IsSelected = true;
            themeWindow.UpdateLayout();
            var theme = themeWindow.ThemePicker;
            var selectedStep = (Border)Sequence.Children[0];
            bool MatchesTheme(bool dark)
            {
                bool DarkBrush(Brush brush) => ((SolidColorBrush)brush).Color.R < 128;
                return DarkBrush(themeWindow.Background) == dark && DarkBrush(Background) == dark
                    && DarkBrush(TitleText.Foreground) != dark && DarkBrush(selectedStep.Background) == dark;
            }
            Check(theme.SelectedItem is ThemeChoice.System && store.Load().Theme == ThemeChoice.System, "Default theme follows Windows");
            app.ApplyTheme(true);
            Check(MatchesTheme(true), "Windows dark theme reaches open windows and sequence");
            app.ApplyTheme(false);
            Check(MatchesTheme(false), "Windows light theme changes live");
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            theme.IsDropDownOpen = true;
            theme.UpdateLayout();
            Check(theme.Items.Count == 3 && theme.IsDropDownOpen, "Theme menu opens with all three choices");
            theme.SelectedItem = ThemeChoice.Dark;
            theme.IsDropDownOpen = false;
            app.ApplyTheme(false);
            Check(MatchesTheme(true), "Explicit dark overrides Windows light");
            Snapshot("dark");
            Snapshot("dark-display", themeWindow);
            theme.SelectedItem = ThemeChoice.Light;
            app.ApplyTheme(true);
            Check(MatchesTheme(false), "Explicit light overrides Windows dark");
            Snapshot("light");
            Snapshot("light-display", themeWindow);
            themeWindow.Close();
            Save();
            Check(store.Load().Theme == ThemeChoice.Light && run == original, "Appearance saved without replacing practice");
            app.ChooseTheme(profile.Theme = ThemeChoice.System);
            Save();
            Check(lesson.Title == "E string · natural notes" && Picker.Items.Count == 4 && !((Button)StringPath.Children[1]).IsEnabled,
                "Only the lowest string starts unlocked");
            var legacy = new Profile { Lesson = "Octave landmarks" };
            var oldRecord = new Music.Record { Completions = 1, Played = 9, Take = new() { Index = 3 } };
            legacy.History["bass4/Fretboard/E string · natural notes"] = oldRecord;
            legacy.UpgradeFoundations();
            Check(legacy.Lesson == lesson.Title && legacy.For(lesson) == oldRecord && legacy.History.Count == 1, "Keep old string progress");
            LoadLesson("A string · speed check");
            Check(lesson.FoundationString == 0, "Locked lesson cannot be opened by title");
            Picker.SelectedIndex = 3;
            Pluck(run.Midi);
            Check(Waiting && run.Take.Attempts == 0 && Note.Text == "?" && !Next.IsEnabled, "Wait for explicit round start");

            void BeginSyntheticRound()
            {
                CountIn();
                Pluck(run.Midi);
                Check(Waiting && Note.Text == "?", "Hide target during count-in");
                countInEnd = 0;
                TickRound();
            }
            void TimedAnswer(double ms)
            {
                double timestamp = promptStart!.Value + ms;
                Receive(new(epoch, new(run.Midi, 0, 0, 1, .2), true, timestamp, timestamp + 100, .2, "attack"));
            }
            BeginSyntheticRound();
            TimedAnswer(4000);
            promptStart -= 1500;
            modal = true;
            modal = false;
            Save();
            var paused = store.Load().For(lesson).Take;
            Check(paused.Index == 1 && paused.ElapsedMs >= 1500 && !countdown.IsEnabled, "Save elapsed time when a dialog pauses a prompt");
            Check(run.Score == 1 && Waiting && Note.Text == "?", "Use pluck time and hide paused prompt");
            BeginSyntheticRound();
            TimedAnswer(2600);
            Check(run.Take.Late.SequenceEqual([1]) && run.Take.ElapsedMs == 0, "Resuming a prompt preserves time already used");
            Hint(this, new());
            TimedAnswer(100);
            Snapshot("speed");
            TimedAnswer(4010);
            while (!run.Finished) TimedAnswer(500);
            Check(run.Score == 10 && !Next.IsEnabled && Retry.IsVisible && store.Load().For(lesson).Completions == 0,
                "Failed check keeps next string locked");
            Snapshot("retry");
            Review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(run.Count == 3 && run.Goal == null && !Next.IsEnabled, "Review missed and hinted notes without a timer");
            while (!run.Finished) Pluck(run.Midi);
            Check(!Next.IsEnabled && Retry.IsVisible, "Return from review to a full speed check");
            Retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(Waiting && run.Take.Index == 0, "New shuffle waits for start");
            for (int s = 0; s < instrument.Open.Length; s++)
            {
                Picker.SelectedIndex = 4 * s + 3;
                BeginSyntheticRound();
                while (!run.Finished) TimedAnswer(3999);
                Check(run.Passed && Next.IsEnabled && store.Load().For(lesson).Completions == 1, "Pass unlocks stage " + (s + 2));
                Continue.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Check(lesson.Title == "Open strings", "Mixed practice follows all four strings");
            var tuneInteraction = Dispatcher.InvokeAsync(() =>
            {
                var dialog = tuner ?? throw new Exception("Tuner did not open");
                try
                {
                    Pluck(28);
                    Check(dialog.Pitch.Text == "E1" && dialog.Direction.Text == "In tune" &&
                        run.Take.Attempts == 0, "Tuning an open string never scores");
                    ((Button)dialog.Targets.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    dialog.Display(new(33, 54.55, -14.2, 1, .25));
                    Check(dialog.Direction.Text.Contains("Tune up"), "Flat string");
                    dialog.Display(new(34, 58.27, 0, 1, .25));
                    Check(dialog.Direction.Text.Contains("Tune down") && dialog.Reading.Text.Contains("100"),
                        "Locked target measures across semitones");
                    for (int i = 0; i < 6; i++) dialog.Display(null);
                    Check(dialog.Pitch.Text == "—", "Clear stale readings");
                }
                finally { dialog.Close(); }
            }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Tune.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await tuneInteraction;
            Check(!modal && run.Take.Index == 0, "Resume lesson after tuner");
            var five = new TunerWindow(Instrument.Library[1], new NoteNames(true), "Test input", () => "") { Owner = this };
            five.Show();
            five.Display(new(23, 30.87, 0, 1, .2));
            Check(five.Pitch.Text == "Si0" && five.Targets.Children.Count == 6, "Five-string solfège tuner");
            Snapshot("tuner", five);
            five.Close();
            int initial = epoch;
            Pluck(40);
            Check(run.Take.Index == 0 && Feedback.Text.Contains("E2"), "Wrong octave stays on prompt");
            Pluck(28);
            Pluck(33, initial);
            Check(run.Take.Index == 1, "No stale advance");
            var originalRun = run;
            await SelectNames(true);
            Check(run == originalRun && run.Take.Index == 1 && run.Midi == 33 && Note.Text == "La1" &&
                Position.Text.StartsWith("La string"), "Naming switch preserves the active prompt");
            Check(store.Load().UseSolfege && store.Load().For(lesson).Take.Index == 1, "Solfège and progress saved");
            Pluck(40);
            Check(Detected.Text == "Mi2" && Feedback.Text.Contains("Mi2"), "Solfège feedback and tuner");
            Pluck(33);
            Check(Feedback.Text.Contains("La1") && Note.Text == "Re2", "Correct solfège feedback");
            Pluck(38); Pluck(43);
            Check(run.Finished && run.Unaided == 2 && store.Load().For(lesson).Completions == 1, "Course result persisted");
            Snapshot("complete");
            Review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(run.Count == 2 && run.Midi == 28, "Review missed");
            Pluck(28);
            Picker.SelectedItem = "Octave landmarks";
            Check(lesson.Title == "Octave landmarks", "Octave landmarks selected");
            foreach (int midi in new[] { 28, 40, 33, 45 }) Pluck(midi);
            var detector = new PitchProcessor(44100, 2048, Math.Pow(10, -36 / 20d));
            int active = epoch;
            detector.Reset(active, true, 0, run.Midi);
            for (int i = 0; i < 44100 * .7; i++)
            {
                double t = i / 44100d;
                if (active != epoch)
                {
                    active = epoch;
                    detector.Reset(active, true, t * 1000, run.Midi);
                }
                // The second attack first sounds like Re2, then settles at Re3 +8 cents.
                double pitch = t < .52 ? 38 : 50.08;
                double level = t < .06 || t is >= .37 and < .45 ? 0 : t < .37 ? .25 : t < .52 ? .32 : .26;
                var x = (float)(level * Math.Sin(Math.Tau * 440 * Math.Pow(2, (pitch - 69) / 12) * t));
                var reading = detector.Push(x, t * 1000);
                if (reading != null && (reading.Stable || i % 1024 == 127)) Receive(reading);
            }
            Check(run.Take.Index == 6 && run.Take.Attempts == 6 && run.Take.Misses.Count == 0 &&
                run.Midi == 43 && Note.Text == "Sol2", "Re3 +8 cents advances to Sol2 once without a false Re2 miss");
            nav["Modes"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Picker.SelectedItem = "Dorian";
            Keys.SelectedIndex = 2;
            Check(lesson.Title == "Dorian" && run.Count == 15 && run.Midi % 12 == 2, "Mode and key");
            Check(Keys.SelectedItem as string == "Re" && Note.Text.StartsWith("Re"), "Fixed Do key");
            Snapshot("mode");
            Keys.SelectedIndex = 1;
            Check(Note.Text.StartsWith("Re♭"), "Enharmonic target in fixed Do");
            Labels.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Snapshot("solfege-board");
            nav["Foundations"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Snapshot("foundations");
            Check(TitleText.Text == "Mi string · natural notes" && Guide.Text.Contains("Si to Do"), "Translated lesson and guide");
            Picker.SelectedItem = "Mi string · all notes";
            Check(lesson.Title == "E string · all notes" && Guide.Text.Contains("Fa♯ and Sol♭"), "Canonical lesson selection");
            await SelectNames(false);
            Check(!store.Load().UseSolfege && TitleText.Text == lesson.Title && Note.Text == "E1", "Switch back to letters");
            nav["Fretboard"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Picker.SelectedItem = "Find notes · frets 21–24";
            Check(lesson.Recall && !run.ShowPosition, "Hidden fingering");
            Frets.SelectedIndex = 3;
            Check(lesson.Recall && instrument.Frets == 20 && run.Count == 16 && lesson.Steps.All(t => t.Place.Fret <= 20), "20-fret bass");
            Reveal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(run.ShowPosition && run.Revealed, "Hint");
            Snapshot("recall");
            InstrumentPicker.SelectedIndex = 1;
            Check(run.Midi == 23, "Five-string bass");
            InstrumentPicker.SelectedIndex = 2;
            Check(run.Midi == 40 && run.Count == 8 && Picker.Items.Count == 4, "Guitar");
            double originalWidth = Width;
            Width = MinWidth;
            Picker.SelectedIndex = 3;
            Snapshot("small-check");
            Width = originalWidth;
            nav["Ear training"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Picker.SelectedItem = "Descending intervals";
            Pluck(run.Midi);
            Check(run.Hidden && run.Take.Index == 0, "Ear training concealed before playback");
            Snapshot("ear");
            playing = true;
            referenceRun = run;
            Pluck(run.Midi);
            Check(run.Take.Index == 0, "Playback cannot score");
            EndPlayback();
            Pluck(run.Midi);
            Check(run.Take.Index == 1 && run.Hidden && !run.Heard, "Ear answer");
            double db = profile.Audio.AttemptThresholdDb;
            var settings = new ConfigurationWindow(engine, profile, null) { Owner = this };
            settings.Show();
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            Snapshot("settings", settings);
            Check(profile.Audio.AttemptThresholdDb == db && db == -36, "Threshold preserved");
            Check(settings.Devices.Items.Count > 0 || !settings.Start.IsEnabled, "Audio device enumeration");
            log.Add($"Default input: {settings.Devices.SelectedItem}");
            settings.MonitorTab.IsSelected = true;
            settings.Clean.IsChecked = true;
            settings.Volume.Value = -25;
            Check(profile.MonitorDb == -25 && !profile.PreferGateway && !settings.MonitorSwitch.IsEnabled, "Offline monitoring controls");
            Check(settings.MonitorOnStart.IsChecked == true, "Start listening enables monitoring by default");
            settings.MonitorOnStart.IsChecked = false;
            store.Save(profile);
            using (var offline = new InstrumentMonitor(48000, 256))
            {
                store.Load().StartMonitor(offline);
                Check(!offline.Enabled, "Monitor opt-out persists");
                settings.MonitorOnStart.IsChecked = true;
                store.Save(profile);
                store.Load().StartMonitor(offline);
                var samples = Enumerable.Repeat(.5f, 256).ToArray();
                float[] left = new float[256], right = new float[256];
                offline.Render(samples, left, right, default);
                Check(offline.Enabled && !offline.UsingGateway &&
                    Math.Abs(left[^1] - .5 * Math.Pow(10, -25 / 20d)) < .00001,
                    "Start listening restores clean sound and saved gain");
                offline.Mute();
                offline.Render(samples, left, right, default);
                Check(!offline.Enabled && left.All(x => x == 0), "Manual mute after automatic start");
            }
            settings.Gateway.IsChecked = true;
            Check(profile.PreferGateway && !settings.EditorButton.IsEnabled, "Gateway preference");
            Check(!settings.TestOutput.IsEnabled && settings.Outputs.SelectedIndex == 0, "Default ASIO playback");
            if (settings.Outputs.Items.Count > 1)
            {
                settings.Outputs.SelectedIndex = 1;
                Check(profile.OutputId != null && settings.OutputHint.Text.Contains("Windows"), "Windows output selection");
                settings.Outputs.SelectedIndex = 0;
                Check(profile.OutputId == null, "Restore ASIO output");
            }
            Snapshot("monitor", settings);
            if (Environment.GetCommandLineArgs().Contains("--gateway"))
            {
                using (var monitor = new InstrumentMonitor(48000, 64, store.GatewayStateFile))
                {
                    for (int i = 0; i < 2; i++)
                    {
                        var editor = new GatewayWindow(monitor.LoadGateway()) { Owner = settings };
                        try
                        {
                            editor.Open();
                            await Task.Delay(350);
                            Check(editor.IsVisible && editor.ActualWidth > 300 && editor.ActualHeight > 200, "Gateway editor attached");
                        }
                        finally { editor.Close(); }
                    }
                }

                store.Save(profile);
                var saved = store.Load();
                Check(File.Exists(store.GatewayStateFile), "Gateway state available for next start");
                using (var restored = new InstrumentMonitor(48000, 64, store.GatewayStateFile))
                {
                    saved.StartMonitor(restored);
                    Check(restored.UsingGateway && restored.Enabled, "Start listening restores saved Gateway session");
                    var state = restored.CapturePreset();
                    var presets = store.Presets;
                    presets.Save(new("Bright", -15, state), false);
                    presets.Save(new("Warm", -21, state), false);
                    var snapshot = new PresetLibrary(System.IO.Path.Combine(path, "gateway-presets.json")).Read();
                    Check(snapshot.Length == 2 && snapshot[0].State.SequenceEqual(state) && snapshot[1].VolumeDb == -21,
                        "Named Gateway states and levels survive reload");
                    bool duplicate = false;
                    try { presets.Save(new("bright", -13, state), false); }
                    catch (InvalidOperationException) { duplicate = true; }
                    Check(duplicate, "No accidental preset overwrite");
                    presets.Save(new("Bright", -14, state), true);
                    RefreshPresets();
                    var before = run.Take.Attempts;
                    SoundPicker.SelectedIndex = 0;
                    Check(profile.MonitorDb == -14 && profile.PresetName == "Bright" &&
                        File.ReadAllBytes(store.GatewayStateFile).SequenceEqual(state), "Main preset picker");
                    SoundPicker.SelectedIndex = 1;
                    Check(profile.MonitorDb == -21 && profile.PresetName == "Warm" &&
                        run.Take.Attempts == before && store.Load().PresetName == "Warm", "Change sound without scoring");
                    var form = new PresetWindow(presets, profile, CaptureSound) { Owner = this };
                    form.Show();
                    form.PresetName.Text = "New sound";
                    Snapshot("presets", form);
                    form.SavePreset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(presets.Read().Length == 3 && profile.PresetName == "New sound", "Save current preset dialog");
                    presets.Remove("New sound");
                    Check(presets.Read().Length == 2, "Delete just the chosen preset");
                    profile.PresetName = null;
                    RefreshPresets();
                    var samples = ToneGenerator.Phrase(48000, 33);
                    float[] left = new float[64], right = new float[64];
                    foreach (var sound in snapshot)
                    {
                        restored.ApplyPreset(sound.State, sound.VolumeDb);
                        for (int i = 0; i < 8192; i += 64)
                            restored.Render(samples.AsSpan(i, 64), left, right, default);
                        Check(restored.UsingGateway && restored.Failure == null && left.Any(x => x != 0),
                            "Gateway renders after replacement");
                    }
                    restored.Mute();
                    restored.ApplyPreset(state, -30);
                    Check(!restored.Enabled, "Preset selection respects mute");
                }
                string badState = System.IO.Path.Combine(path, "unreadable.state");
                File.WriteAllBytes(badState, [1, 2, 3]);
                using var broken = new InstrumentMonitor(48000, 64, badState);
                bool rejected = false;
                try { saved.StartMonitor(broken); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected && !broken.Enabled, "Failed Gateway restore stays muted");
            }
            settings.AudioTab.IsSelected = true;
            if (Environment.GetCommandLineArgs().Contains("--minifuse"))
            {
                setup = settings;
                settings.Devices.SelectedItem = settings.Devices.Items.Cast<DeviceInfo>()
                    .Single(d => d.DeviceId == "asio:MiniFuse ASIO Driver");
                settings.Start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(800);
                Check(Connected && settings.Tuner.Text.Contains("dBFS"), "Live MiniFuse meter");
                settings.MonitorTab.IsSelected = true;
                settings.Volume.Value = -18;
                Check(engine.Monitor is { Enabled: false } && settings.MonitorSwitch.IsEnabled == GatewayEffect.Installed,
                    "ASIO monitoring starts muted");
                if (Environment.GetCommandLineArgs().Contains("--gateway"))
                {
                    settings.EditorButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(400);
                    Check(settings.OwnedWindows.OfType<GatewayWindow>().Any(w => w.IsVisible) &&
                        engine.Monitor is { Enabled: false, Failure: null }, "Gateway opens muted during capture");
                }
                Snapshot("monitor-asio", settings);
                if (engine.AsioOutputs.Count >= 2)
                {
                    settings.Outputs.SelectedIndex = 1;
                    Check(engine.OutputId == engine.AsioOutputs[1].DeviceId && profile.OutputId == engine.OutputId &&
                        settings.OutputHint.Text.Contains("Direct ASIO") && engine.AsioLatencyMs > 0 &&
                        engine.Monitor is { Enabled: false }, "Direct ASIO 3–4 selection and driver latency");
                    settings.AudioTab.IsSelected = true;
                    settings.Start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(350);
                    Check(Connected && engine.OutputId == profile.OutputId && settings.Outputs.SelectedIndex == 1 &&
                        engine.Monitor is { Enabled: false }, "Reconnect on selected ASIO pair while muted");
                    if (Environment.GetCommandLineArgs().Contains("--gateway"))
                    {
                        var session = engine.Diagnostics!.SessionId;
                        SoundPicker.SelectedIndex = 0;
                        SoundPicker.SelectedIndex = 1;
                        await Task.Delay(250);
                        Check(engine.Diagnostics?.SessionId == session && engine.Diagnostics.DroppedPackets == 0 &&
                            engine.OutputId == engine.AsioOutputs[1].DeviceId && engine.Monitor is { Enabled: false } &&
                            profile.MonitorDb == -21, "Live preset switch preserves ASIO session, route and mute");
                        Snapshot("sound-selection");
                    }
                    settings.MonitorTab.IsSelected = true;
                    settings.Outputs.SelectedIndex = 0;
                    Check(engine.OutputId == null && profile.OutputId == null, "Return to ASIO 1–2");
                }
                settings.AudioTab.IsSelected = true;
                settings.Gate.Value = -30;
                await Task.Delay(450);
                Check(profile.Audio.AttemptThresholdDb == -30 && engine.Diagnostics?.DroppedPackets == 0, "Live threshold without drops");
                settings.Stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!Connected && settings.OwnedWindows.Count == 0 && !settings.MonitorSwitch.IsEnabled, "Closed MiniFuse and editor");
                if (Environment.GetCommandLineArgs().Contains("--gateway"))
                    Check(File.Exists(store.GatewayStateFile), "Saved Gateway state");
                setup = null;
            }
            settings.Close();
            if (Environment.GetCommandLineArgs().Contains("--minifuse"))
            {
                var standalone = Dispatcher.InvokeAsync(() =>
                {
                    var window = tuner ?? throw new Exception("Missing tuner");
                    try
                    {
                        window.StartInput.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(Connected && engine.Monitor is { Enabled: false }, "Standalone tuner opens muted");
                    }
                    finally { window.Close(); }
                }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                Tune.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await standalone;
                Check(!Connected && !modal, "Standalone tuner releases input");
            }
            File.WriteAllLines(System.IO.Path.Combine(path, "passed.txt"), log);
            Close();
        }
        catch (Exception ex)
        {
            File.WriteAllText(System.IO.Path.Combine(path, "failed.txt"), ex.ToString());
            Application.Current.Shutdown(1);
        }
    }
}
