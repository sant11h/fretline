using Fretline.Audio;
using Fretline.Music;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        int checks = 0;
        void Assert(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            checks++;
        }

        var fixedDo = new NoteNames(true);
        Assert("C D E F G A B".Split().Select(fixedDo.Format)
            .SequenceEqual("Do Re Mi Fa Sol La Si".Split()), "Fixed Do syllables");
        Assert(fixedDo.Pitch(23) == "Si0" && fixedDo.Pitch(28) == "Mi1", "Low strings");
        Assert(fixedDo.Format("F♯2") == "Fa♯2" && fixedDo.Format("G♭♭") == "Sol♭♭", "Accidentals and octave");
        Assert(new NoteNames().Format("B♭1") == "B♭1", "Letter naming is default");
        Assert(fixedDo.Expand("A [B] to [C] step") == "A Si to Do step", "Only explicit pitches change");
        using (var monitor = new InstrumentMonitor(48000, 256))
        {
            var input = Enumerable.Repeat(.4f, 256).ToArray();
            float[] l = new float[256], r = new float[256];
            float[] reference = [.2f, -.1f];
            monitor.Render(input, l, r, reference);
            Assert(monitor.InputPeak == .4f && monitor.OutputPeak == .2f, "Input and output meters are independent");
            Assert(!monitor.Enabled && l[0] == .2f && l[1] == -.1f && l.Skip(2).All(x => x == 0) &&
                l.SequenceEqual(r), "Muted at start, reference still audible");
            monitor.SetVolume(-6);
            monitor.Enable(false);
            monitor.Render(input, l, r, default);
            Assert(l[0] < l[^1] && Math.Abs(l[^1] - .200475f) < .00001 && r.SequenceEqual(l), "Stereo gain ramp");
            monitor.Render(input, l, r, reference);
            Assert(Math.Abs(l[0] - l[2] - .2f) < .00001 && r.SequenceEqual(l) && input.All(x => x == .4f),
                "Mix after volume, original input intact");
            input[0] = float.NaN;
            input[1] = -4;
            input[2] = 4;
            monitor.Render(input, l, r, default);
            Assert(l[0] == 0 && l[1] == -1 && r[2] == 1, "Bounded monitor output");
            monitor.Mute();
            monitor.Render(input, l, r, default);
            Assert(l.All(x => x == 0) && r.SequenceEqual(l), "Immediate mute clears both channels");
        }

        {
            var queue = new StereoQueue(44100);
            float[] left = [.1f, .2f], right = [.3f, .4f], stereo = new float[6];
            var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(stereo.AsSpan());
            for (int i = 0; i < 6000; i++)
            {
                queue.Write(left, right);
                Assert(queue.Read(bytes) == bytes.Length && stereo[0] == .1f && stereo[1] == .3f &&
                    stereo[2] == .2f && stereo[3] == .4f && stereo[4] == 0 && stereo[5] == 0, "Stereo routing and underrun");
            }
            queue.Write(new float[4096], new float[4096]);
            queue.Write(left, right);
            bool recovered = false;
            for (int i = 0; i < 180; i++)
            {
                queue.Read(bytes);
                recovered |= stereo.Contains(.4f);
            }
            Assert(recovered, "Resume near the most recent audio after a stall");
        }

        if (args.Contains("--gateway"))
        {
            var signal = ToneGenerator.Phrase(44100, 33);
            float[] left = new float[64], right = new float[64];
            var originalSignal = (float[])signal.Clone();
            using (var monitor = new InstrumentMonitor(44100, 64))
            {
                monitor.SetVolume(-18);
                monitor.Enable(true);
                for (int start = 0; start + 64 <= signal.Length; start += 64)
                    monitor.Render(signal.AsSpan(start, 64), left, right, default);
                Assert(monitor.UsingGateway && signal.SequenceEqual(originalSignal) && monitor.Failure == null,
                    "Gateway monitor keeps detection input clean");
                monitor.Mute();
                monitor.SetEditing(true);
                monitor.Render(signal.AsSpan(0, 64), left, right, [.1f]);
                Assert(monitor.Failure == null && left[0] == .1f && left.Skip(1).All(x => x == 0) && right.SequenceEqual(left), "Gateway mute");
            }
            byte[]? state = null;
            for (int pass = 0; pass < 2; pass++)
            {
                using var effect = new GatewayEffect(44100, 64, state);
                Console.WriteLine(effect.Description);
                double energy = 0;
                for (int start = 0; start + 64 <= signal.Length; start += 64)
                {
                    effect.Process(signal.AsSpan(start, 64), left, right);
                    for (int j = 0; j < 64; j++) energy += left[j] * left[j] + right[j] * right[j];
                }
                state = effect.SaveState();
                Console.WriteLine($"Gateway pass {pass + 1}, output energy {energy}, state {state.Length} bytes");
                Assert(double.IsFinite(energy) && energy > 0 && state.Length > 0, "Gateway processing");
                using var view = effect.CreateView();
                Console.WriteLine(view.GetSize());
            }
        }

        foreach (var instrument in Instrument.Library)
            for (int key = 0; key < 12; key++)
            {
                var lessons = Course.Build(instrument, key, 7000 + key);
                Assert(lessons.Select(x => x.Title).Distinct().Count() == lessons.Length, "Unique lessons");
                Assert(lessons.Select(l => l.DisplayTitle(fixedDo)).Distinct().Count() == lessons.Length, "Unique fixed Do titles");
                Assert(lessons.All(l => l.Title == l.DisplayTitle(default) && !l.Title.Contains('[')), "Canonical title");
                Assert(lessons.Where(l => l.Recall).SelectMany(l => l.Steps).Select(t => t.Place).ToHashSet()
                    .SetEquals(instrument.Positions), "Every position in recall");
                Assert(lessons.Count(l => l.Group == "Modes") == 7, "Seven modes");
                int stringCount = instrument.Open.Length;
                Assert(lessons[stringCount * 4].Title == "Open strings", "String work precedes mixed practice");
                for (int s = 0; s < stringCount; s++)
                {
                    var stages = lessons.Skip(s * 4).Take(4).ToArray();
                    Assert(stages.All(l => l.Group == "Foundations" && l.FoundationString == s && l.Steps.All(t => t.Place.String == s))
                        && stages[0].Steps.Length == 8 && !stages[1].Recall && stages[2].Recall && stages[2].Speed == null
                        && stages[3].Recall && stages[3].Speed != null, "Guided, recall, speed on one string");
                    Assert(stages.Skip(1).All(l => l.Steps.Select(t => t.Place.Fret).Order().SequenceEqual(Enumerable.Range(0, 13))),
                        "Every fret in first octave");
                }
                foreach (var lesson in lessons)
                {
                    var rec = new Record();
                    var run = new Practice(instrument, lesson, rec);
                    Assert(lesson.Steps.Length > 0, "No empty lesson");
                    foreach (var t in lesson.Steps)
                    {
                        Assert(t.Place.Fret >= 0 && t.Place.Fret <= instrument.Frets, "Valid position");
                        Assert(run.Midi == instrument.Pitch(t.Place), "Expected pitch");
                        if (t.Spelling is string name)
                        {
                            int natural = "C D EF G A B".IndexOf(name[0]);
                            int accidental = name.Count(c => c == '♯') - name.Count(c => c == '♭');
                            Assert((natural + accidental + 12) % 12 == run.Midi % 12, "Spelling " + name);
                        }
                        if (lesson.Ear)
                        {
                            Assert(run.Hidden && run.Play(run.Midi) == Result.Ignored, "Requires playback");
                            run.Listened();
                        }
                        Assert(run.Play(run.Midi + 12) == Result.Wrong, "Reject octave errors");
                        Assert(run.Play(run.Midi) == (run.Finished ? Result.Finished : Result.Correct), "Advance");
                    }
                    Assert(run.Finished && rec.Completions == (lesson.Speed == null ? 1 : 0) && run.Unaided == 0 && run.Play(0) == Result.Ignored, "Finish once");
                    run.Restart(true);
                    Assert(run.Count == lesson.Steps.Length && !run.Finished, "Restart misses");
                }
            }
        var bass = Instrument.Library[0];
        var library = Course.Build(bass, 0, 13);
        var lowString = library.Single(l => l.Title == "E string · natural notes");
        Assert(lowString.DisplayTitle(fixedDo) == "Mi string · natural notes" &&
            lowString.DisplayGuide(fixedDo).Contains("Si to Do and Mi to Fa"), "Fixed Do lesson text");
        var timed = library.First(l => l.Speed != null);
        var scores = new Record();
        var check = new Practice(bass, timed, scores);
        check.Play(check.Midi + 1, 50);
        check.Play(check.Midi, 4500);
        check.Reveal();
        check.Play(check.Midi, 1);
        check.Play(check.Midi, 4001);
        while (!check.Finished) check.Play(check.Midi, 4000);
        Assert(!check.Passed && check.Score == 10 && scores.Completions == 0 && scores.BestOnTime == 10, "Ten on time does not pass");
        check.Restart(true);
        Assert(check.Count == 3 && check.Goal == null, "Review includes late answers once and has no deadline");
        while (!check.Finished) check.Play(check.Midi);
        Assert(!check.Passed && scores.Completions == 0, "Review cannot unlock");
        check.Restart();
        check.Play(check.Midi);
        check.Play(check.Midi, 4001);
        while (!check.Finished) check.Play(check.Midi, 4000);
        Assert(check.Passed && check.Score == 11 && scores.BestOnTime == 11 && scores.Completions == 1, "Pass at exact time and score boundary");
        check.Restart();
        while (!check.Finished) check.Play(check.Midi);
        Assert(!check.Passed && scores.BestOnTime == 11 && scores.Completions == 1, "Missing times never count or erase past success");
        var major = library.Single(l => l.Title == "Major triad");
        var trial = new Practice(bass, major, new());
        Assert(major.Steps.Select(t => t.Spelling).SequenceEqual(["C", "E", "G", "E", "C"]), "C major");
        trial.Play(trial.Midi);
        trial.Play(0);
        trial.Play(0);
        trial.Reveal();
        trial.Play(trial.Midi);
        trial.Play(trial.Midi);
        trial.Reveal();
        while (!trial.Finished) trial.Play(trial.Midi);
        Assert(trial.Unaided == 3, "Hints and retries count once");
        trial.Restart(true);
        Assert(trial.Count == 2 && trial.Midi % 12 == 4, "Review subset");
        var q = new AudioRing(3);
        q.Write([1, 2], 0, 1000);
        q.Write([3, 4], 2, 1000);
        Assert(q.DroppedPackets == 1, "Overflow");
        q.TryRead(out _, out _);
        q.Write([3, 4], 2, 1000);
        for (int i = 2; i <= 4; i++) Assert(q.TryRead(out float x, out double stamp) && x == i && stamp == i - 1, "Wraparound");

        Scoring.Check(Assert);
        var random = new Random(57);
        List<double> delays = [];
        foreach (int rate in new[] { 44100, 48000 })
            foreach (int midi in Enumerable.Range(23, 66))
                foreach (int shape in new[] { 0, 1, 2 })
                {
                    var detector = new PitchProcessor(rate, 2048, Math.Pow(10, -36 / 20d));
                    detector.Reset(0, true, 0, midi);
                    var found = new List<DetectionEvent>();
                    int onset = rate / 10 + shape * 61;
                    for (int i = 0; i < rate * .32; i++)
                    {
                        double t = (i - onset) / (double)rate;
                        double p = Math.Tau * 440 * Math.Pow(2, (midi - 69) / 12d) * t + .71 * shape;
                        double value = .17 * Math.Sin(p);
                        if (shape > 0) value += .09 * Math.Sin(p * 2) + .04 * Math.Sin(p * 3);
                        if (shape == 2) value = value * Math.Exp(-5 * t) + .008 * (random.NextDouble() - .5);
                        var e = detector.Push(i < onset ? 0 : (float)value, i * 1000d / rate);
                        if (e is { Stable: true }) found.Add(e);
                        if (i == rate / 4) detector.Reset(1, true, 250, midi);
                    }
                    Assert(found.Count == 1 && found[0].Frame?.Midi == midi,
                        $"{midi} at {rate}, shape {shape}, heard {string.Join(',', found.Select(e => e.Frame?.Midi))}");
                    Assert(Math.Abs(found[0].TimestampMs - onset * 1000d / rate) < 5, $"Onset timestamp {midi} {shape} {rate} {found[0].TimestampMs - onset * 1000d / rate}");
                    delays.Add(found[0].ConfirmedMs - onset * 1000d / rate);
                }
        Console.WriteLine($"{delays.Count} synthetic attacks, mean confirmation {delays.Average():F2} ms, p95 {delays.Order().ElementAt((int)(.95 * delays.Count)):F2} ms");
        var gate = new PitchProcessor(48000, 2048, .04);
        int hits = 0;
        for (int i = 0; i < 96000; i++)
        {
            double t = i / 48000d;
            float x = (float)(t switch
            {
                < .15 => 0,
                < .5 => random.NextDouble() * .15 - .075,
                < .8 => .024 * Math.Sin(2 * Math.PI * 110 * t),
                < 1.2 => .2 * Math.Sin(2 * Math.PI * 110 * t),
                < 1.6 => 0,
                _ => .2 * Math.Sin(2 * Math.PI * 110 * t)
            });
            if (gate.Push(x, t * 1000) is { Stable: true })
            {
                Assert(t >= .8, "Silence, white noise, and quiet note rejection");
                hits++;
            }
        }
        Assert(hits == 2, "Replucked note");
        var tone = ToneGenerator.Phrase(44100, 28, 40);
        Assert(tone.All(s => Math.Abs(s) < .3) && tone.Max() > .05, "Reference rendering");
        Console.WriteLine($"{checks} assertions passed");

        if (args.Length >= 2 && args[0] == "--device")
        {
            var list = AudioEngine.ListDevices();
            foreach (var device in list.Where(d => d.Label.Contains(args[1], StringComparison.OrdinalIgnoreCase))) Console.WriteLine(device);
            var match = list.Where(d => d.Label.Contains(args[1], StringComparison.OrdinalIgnoreCase) &&
                !d.Label.Contains("loopback", StringComparison.OrdinalIgnoreCase)).OrderByDescending(d => d.Label.StartsWith("Input")).DistinctBy(d => d.Backend).ToList();
            Assert(match.Count != 0, "Device missing");
            foreach (var device in match)
            {
                using var audio = new AudioEngine();
                int frames = 0;
                string? failure = null;
                audio.Detection += e => Interlocked.Increment(ref frames);
                audio.Error += text => failure = text;
                var diag = audio.Open(new(device.DeviceId));
                Thread.Sleep(1200);
                audio.SetAttemptThresholdDb(-30);
                audio.Control(new(2, true, false, true));
                Thread.Sleep(1200);
                Console.WriteLine($"{audio.Diagnostics}, updates {frames}");
                Assert(frames > 25 && audio.Diagnostics?.DroppedPackets == 0 && failure == null, failure ?? "No capture");
                audio.Close();
            }
        }
    }
}
