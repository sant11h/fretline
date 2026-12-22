using Fretline.Audio;
using NAudio.Wave;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

static class Cable
{
    public static IEnumerable<(string file, int midi, float[] data)> Samples()
    {
        var files = Directory.GetFiles("yr", "*.raw").Order().ToArray();
        if (files.Length != 25) throw new Exception("Run Bench/Samples.ps1 first.");
        foreach (string f in files)
        {
            string id = Path.GetFileNameWithoutExtension(f);
            var audio = MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(f)).ToArray();
            float peak = audio.Max(Math.Abs);
            if (!float.IsFinite(peak) || peak < .0001f) throw new Exception("Bad sample");
            for (int i = 0; i < audio.Length; i++) audio[i] /= peak;
            yield return (id, int.Parse(id.Split('-')[1]), audio);
        }
    }

    // Explicit opt-in. This mode never routes input to output. Use only after
    // confirming the cable and measuring a clean -36 dBFS return near .00065.
    public static void Run(int size)
    {
        const int rate = 44100, slot = 17640, start = 22050, length = 9702;
        const string name = "MiniFuse ASIO Driver";
        if (size is not (32 or 64 or 128 or 256)) throw new ArgumentException();
        var notes = Samples().ToArray();
        var stimulus = new float[start + slot * notes.Length];
        for (int n = 0; n < notes.Length; n++)
            for (int i = 0; i < length; i++)
                stimulus[start + slot * n + i] = notes[n].data[i] * .0158f * Math.Min(1, (length - 1 - i) / 400f);
        if (stimulus.Any(s => !float.IsFinite(s) || Math.Abs(s) > .01585)) throw new Exception("Unsafe stimulus");
        var queue = new AudioRing();
        var detector = new PitchProcessor(rate, 2048, Math.Pow(10, -36 / 20d));
        int sent = 0, read = 0, gaps = 0;
        long last = -1;
        var hits = new List<(int sample, int pitch, double wall)>();
        var starts = new double[notes.Length];
        var device = AsioDevice.Open(name);
        int preferred = 0;
        try
        {
            preferred = device.Capabilities.BufferPreferredSize;
            if (device.CurrentSampleRate != rate || preferred != 256) throw new Exception("Expected 44100 Hz and 256 preferred frames");
            device.InitDuplex(new AsioDuplexOptions
            {
                InputChannels = [1],
                OutputChannels = device.Capabilities.AllOutputChannels,
                BufferSize = size,
                Processor = (in AsioProcessBuffers block) =>
                {
                    int count = Math.Min(block.Frames, stimulus.Length - sent);
                    if (count <= 0) return;
                    if (block.SamplePosition > 0 && last >= 0 && block.SamplePosition != last + block.Frames) gaps++;
                    last = block.SamplePosition;
                    int n = Math.Max(0, (sent - start + slot - 1) / slot);
                    if (n < starts.Length && sent + count > start + slot * n) starts[n] = NativeClock.NowMs;
                    stimulus.AsSpan(sent, count).CopyTo(block.GetOutput(0));
                    queue.Write(block.GetInput(0)[..count], sent * 1000d / rate, rate);
                    sent += count;
                }
            });
            var timeout = Stopwatch.StartNew();
            device.Start();
            while (read < stimulus.Length && timeout.Elapsed.TotalSeconds < 15)
            {
                if (!queue.TryRead(out float s, out double timestamp)) { Thread.Sleep(1); continue; }
                if (Math.Abs(s) > .02) throw new Exception("Return too high for calibration");
                var e = detector.Push(s * 300, timestamp);
                if (e is { Stable: true, Frame: { } note }) hits.Add((read, note.Midi, NativeClock.NowMs));
                read++;
            }
            device.Stop();
        }
        finally
        {
            try { device.Dispose(); }
            finally
            {
                if (preferred == 256 && size != preferred)
                {
                    using var restore = AsioDevice.Open(name);
                    restore.InitRecording(new AsioRecordingOptions { InputChannels = [1], BufferSize = preferred });
                }
            }
        }
        if (read != stimulus.Length || queue.DroppedPackets != 0 || gaps != 0) throw new Exception("Discontinuity");
        var rows = notes.Select((item, i) =>
        {
            int onset = start + i * slot;
            var matches = hits.Where(h => h.sample >= onset && h.sample < onset + slot).ToArray();
            var first = matches.FirstOrDefault();
            return new
            {
                item.file,
                item.midi,
                heard = first.pitch,
                attempts = matches.Length,
                correct = first.pitch == item.midi,
                sampleMs = first.pitch == 0 ? 0 : (first.sample - onset) * 1000d / rate,
                wallMs = first.pitch == 0 ? 0 : first.wall - starts[i]
            };
        }).ToArray();
        var correct = rows.Where(r => r.correct).ToArray();
        var result = new
        {
            size,
            rate,
            gaps,
            queue.DroppedPackets,
            correct = correct.Length,
            attempts = hits.Count,
            meanMs = correct.Select(r => r.sampleMs).DefaultIfEmpty().Average(),
            wallMeanMs = correct.Select(r => r.wallMs).DefaultIfEmpty().Average(),
            rows
        };
        File.WriteAllText($"pitch-cable-{size}.json", JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"{size} frames, {result.correct}/25 correct, {hits.Count} detections, {result.meanMs:F2} ms sample, {result.wallMeanMs:F2} ms wall");
    }
}
