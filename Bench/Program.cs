using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fretline.Audio;

class Program
{
    static readonly double[] scratch = new double[256];
    static readonly double[] yin = new double[480];
    static readonly MpmEstimator fft = new(2048);
    static readonly MpmEstimator shortFft = new(1024);
    static readonly MpmEstimator longFft = new(4096);
    static readonly List<object> report = [];
    static readonly JsonSerializerOptions json = new() { WriteIndented = true };

    static double Mpm(MpmEstimator estimator, float[] data, int rate)
    {
        var v = estimator.Find(data, rate);
        return v.Clarity >= .9 ? v.Frequency : 0;
    }

    // Fixed 512-point difference function, 4:1 box filter, then cumulative
    // mean normalization and parabolic refinement of the first clear trough.
    static double Yin(float[] samples, int rate)
    {
        Span<double> x = stackalloc double[1024];
        for (int i = 0; i < x.Length; i++)
        {
            double sum = 0;
            for (int j = 0; j < 4; j++) sum += samples[i * 4 + j];
            x[i] = sum;
        }
        double total = 0;
        yin[0] = 1;
        for (int lag = 1; lag < yin.Length; lag++)
        {
            double sum = 0;
            for (int j = 0; j < 512; j++)
            {
                double d = x[1023 - j] - x[1023 - j - lag];
                sum += d * d;
            }
            total += sum;
            yin[lag] = total > 1e-10 ? lag * sum / total : 1;
            int k = lag - 1;
            if (k >= 8 && yin[k] < .10 && yin[k] < yin[k - 1] && yin[k] <= yin[k + 1])
                return rate * .25 / (k + .5 * (yin[k - 1] - yin[k + 1]) / (yin[k - 1] - 2 * yin[k] + yin[k + 1]));
        }
        return 0;
    }

    static bool recorded;
    static readonly float[] latest = new float[1024];
    static double Adaptive(float[] data, int rate)
    {
        Array.Copy(data, 1024, latest, 0, 1024);
        var quick = shortFft.Find(latest, rate);
        return quick.Frequency is >= 100 and <= 500 && quick.Clarity >= .96
            ? quick.Frequency : Mpm(fft, data, rate);
    }

    static IEnumerable<(int rate, int midi, string kind, int onset, float[] data)> Notes()
    {
        if (recorded)
        {
            foreach (var item in Cable.Samples())
            {
                var samples = new float[item.data.Length + 5000];
                for (int i = 0; i < item.data.Length; i++) samples[i + 5000] = item.data[i] * .2f;
                yield return (44100, item.midi, item.file, 5000, samples);
            }
            yield break;
        }
        var rng = new Random(105);
        foreach (int rate in new[] { 44100, 48000 })
            foreach (int midi in Enumerable.Range(23, 45))
                foreach (var kind in new[] { "sine", "pluck", "noisy", "weak fundamental" })
                    for (int i = 0; i < 3; i++)
                    {
                        int onset = 5000 + rng.Next(128);
                        var data = new float[onset + rate / 6];
                        double phase = rng.NextDouble() * Math.Tau;
                        for (int j = 0; j < data.Length; j++)
                        {
                            double t = (j - onset) / (double)rate;
                            double p = phase + Math.Tau * 440 * Math.Pow(2, (midi - 69) / 12d) * t;
                            double n = kind == "noisy" ? (rng.NextDouble() - .5) * .024 : 0;
                            double a = kind == "weak fundamental" ? .032 : .15;
                            double signal = kind == "sine" ? .18 * Math.Sin(p) :
                                (a * Math.Sin(p) + .105 * Math.Sin(2 * p) + .052 * Math.Sin(3 * p) + .018 * Math.Sin(4 * p)) *
                                Math.Min(1, t / .003) * Math.Exp(-4 * t);
                            data[j] = (float)(n + (j >= onset ? signal : 0));
                        }
                        yield return (rate, midi, kind, onset, data);
                    }
        foreach (int rate in new[] { 44100, 48000 })
            for (int i = 0; i < 12; i++)
            {
                var data = new float[14000];
                for (int j = 5000; j < data.Length; j++) data[j] = i == 0 ? 0 : (float)((rng.NextDouble() - .5) * .22);
                yield return (rate, -1, "control", 5000, data);
            }
    }

    static void Evaluate(string name, int length, Func<float[], int, double>? estimate)
    {
        int right = 0, wrong = 0, miss = 0, falseAlarm = 0;
        var times = new List<double>();
        var low = new List<double>();
        var failures = new Dictionary<string, int>();
        var frame = new float[length];
        foreach (var (rate, midi, kind, onset, data) in Notes())
        {
            int heard = -1, prev = -1;
            double ms = 0;
            if (estimate == null)
            {
                var processor = new PitchProcessor(rate, 2048, Math.Pow(10, -36 / 20d));
                for (int j = 0; j < data.Length; j++)
                {
                    var e = processor.Push(data[j], j * 1000d / rate);
                    if (e is { Stable: true, Frame: { } note })
                    { heard = note.Midi; ms = e.ConfirmedMs - onset * 1000d / rate; break; }
                }
            }
            else for (int end = length; end <= data.Length; end += 128)
            {
                Array.Copy(data, end - length, frame, 0, length);
                double power = 0;
                foreach (float v in frame) power += v * (double)v;
                if (power < length * .0001) { prev = -1; continue; }
                double hz = estimate(frame, rate);
                if (!double.IsFinite(hz) || hz is < 25 or > 1600) { prev = -1; continue; }
                double note = 69 + 12 * Math.Log2(hz / 440);
                int current = (int)Math.Round(note);
                if (Math.Abs(note - current) > .45) { prev = -1; continue; }
                if (current == prev) { heard = current; ms = (end - 1 - onset) * 1000d / rate; break; }
                prev = current;
            }
            if (midi == -1) { if (heard != -1) falseAlarm++; continue; }
            if (heard == midi)
            {
                right++; times.Add(ms);
                if (midi == 28) low.Add(ms);
            }
            else
            {
                if (heard < 0) miss++; else wrong++;
                failures[kind] = failures.GetValueOrDefault(kind) + 1;
            }
        }
        var stat = new
        {
            name,
            recorded,
            right,
            wrong,
            miss,
            falseAlarm,
            meanMs = times.Average(),
            p95Ms = Percentile(times, .95),
            lowEms = low.Count == 0 ? (double?)null : low.Average(),
            failures
        };
        report.Add(stat); Console.WriteLine(JsonSerializer.Serialize(stat));
    }
    static double Percentile(IEnumerable<double> values, double p)
    {
        var sorted = values.Order().ToArray();
        return sorted[(int)Math.Ceiling(p * sorted.Length) - 1];
    }
    static void Time(string name, float[][] frames, Func<float[], double> compute)
    {
        double checksum = 0;
        for (int i = 0; i < 3000; i++) checksum += compute(frames[i % frames.Length]);
        var times = new double[frames.Length * 12];
        for (int i = 0; i < times.Length; i++)
        {
            var f = frames[i % frames.Length];
            long start = Stopwatch.GetTimestamp();
            double answer = compute(f);
            long end = Stopwatch.GetTimestamp();
            checksum += answer;
            times[i] = (end - start) * 1e6 / Stopwatch.Frequency;
        }
        var stat = new { name, medianUs = Percentile(times, .5), p95Us = Percentile(times, .95), p99Us = Percentile(times, .99), checksum };
        report.Add(stat); Console.WriteLine(JsonSerializer.Serialize(stat));
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--headphones-to-input2", var size]) { Cable.Run(int.Parse(size)); return; }
        var frames = Notes().Where(n => n.midi >= 0).Select(n => n.data[(n.onset + 256)..(n.onset + 2304)]).ToArray();
        using (var raw = File.Create("frames.f32"))
            foreach (var f in frames) raw.Write(MemoryMarshal.AsBytes(f.AsSpan()));
        var answers = frames.Select(f => Kernel.Managed(f, scratch)).ToArray();
        File.WriteAllText("answers.json", JsonSerializer.Serialize(answers));
        for (int i = 0; i < frames.Length; i++)
            if (Math.Abs(answers[i] - Kernel.Rust(frames[i], scratch)) > 1e-7 ||
                Math.Abs(answers[i] - Kernel.Cpp(frames[i], scratch)) > 1e-7) throw new Exception("Native disagreement");
        Time("C# direct", frames, f => Kernel.Managed(f, scratch));
        Time("Rust direct", frames, f => Kernel.Rust(f, scratch));
        Time("C++ direct", frames, f => Kernel.Cpp(f, scratch));
        Time("C# FFT", frames, f => Mpm(fft, f, 48000));
        foreach (bool useRecordings in new[] { false, true })
        {
            recorded = useRecordings;
            if (recorded && !Directory.Exists("yr")) continue;
            Evaluate("Production", 2048, null);
            Evaluate("FFT 1024", 1024, (f, r) => Mpm(shortFft, f, r));
            Evaluate("FFT 2048", 2048, (f, r) => Mpm(fft, f, r));
            Evaluate("FFT 4096", 4096, (f, r) => Mpm(longFft, f, r));
            Evaluate("Direct 2048", 2048, (f, r) => r / (8 * Kernel.Managed(f, scratch)));
            Evaluate("YIN 4096", 4096, Yin);
            Evaluate("Adaptive", 2048, Adaptive);
        }
        File.WriteAllText("measurements.json", JsonSerializer.Serialize(report, json));
    }
}
