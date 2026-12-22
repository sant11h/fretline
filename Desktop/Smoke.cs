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
            detector.Reset(generation ?? epoch, true, 0);
            for (int i = 0; i < 12000; i++)
            {
                double t = i / 48000d;
                var block = detector.Push((float)(.2 * Math.Sin(Math.Tau * 440 * Math.Pow(2, (midi - 69) / 12d) * t)), t * 1000);
                if (block is { Stable: true }) { Receive(block); return; }
            }
            throw new Exception("No pitch " + midi);
        }

        try
        {
            Directory.CreateDirectory(path);
            Check(profile.InstrumentId == "bass4" && run.Midi == 28, "Default bass");
            Snapshot("practice");
            int initial = epoch;
            Pluck(40);
            Check(run.Take.Index == 0 && Feedback.Text.Contains("E2"), "Wrong octave stays on prompt");
            Pluck(28);
            Pluck(33, initial);
            Check(run.Take.Index == 1, "No stale advance");
            Pluck(33); Pluck(38); Pluck(43);
            Check(run.Finished && run.Unaided == 3 && store.Load().For(lesson).Completions == 1, "Course result persisted");
            Snapshot("complete");
            Review.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(run.Count == 1 && run.Midi == 28, "Review missed");
            Pluck(28);
            nav["Modes"].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Picker.SelectedItem = "Dorian";
            Keys.SelectedIndex = 2;
            Check(lesson.Title == "Dorian" && run.Count == 15 && run.Midi % 12 == 2, "Mode and key");
            Snapshot("mode");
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
            Check(run.Midi == 40 && run.Count == 6, "Guitar");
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
            var settings = new AudioSetup(engine, profile, null) { Owner = this };
            settings.Show();
            Snapshot("settings", settings);
            Check(profile.Audio.AttemptThresholdDb == db && db == -36, "Threshold preserved");
            Check(settings.Devices.Items.Count > 0 || !settings.Start.IsEnabled, "Audio device enumeration");
            log.Add($"Default input: {settings.Devices.SelectedItem}");
            if (Environment.GetCommandLineArgs().Contains("--minifuse"))
            {
                setup = settings;
                settings.Devices.SelectedItem = settings.Devices.Items.Cast<DeviceInfo>()
                    .Single(d => d.DeviceId == "asio:MiniFuse ASIO Driver");
                settings.Start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(800);
                Check(Connected && settings.Tuner.Text.Contains("dBFS"), "Live MiniFuse meter");
                settings.Gate.Value = -30;
                await Task.Delay(450);
                Check(profile.Audio.AttemptThresholdDb == -30 && engine.Diagnostics?.DroppedPackets == 0, "Live threshold without drops");
                settings.Stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!Connected, "Closed MiniFuse");
                setup = null;
            }
            settings.Close();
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
