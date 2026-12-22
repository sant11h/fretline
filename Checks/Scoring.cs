using Fretline.Audio;

internal static class Scoring
{
    // Start with a loud open D. Simulate the lesson advancing to fret 12
    // without resetting the capture stream or its envelope.
    public static void Check(Action<bool, string> assert)
    {
        foreach (int rate in new[] { 44100, 48000 })
        {
            const int open = 38, octave = 50;
            const double high = 50.08; // D3, eight cents sharp
            double threshold = Math.Pow(10, -36d / 20);
            double Wave(double t, double note, double magnitude) =>
                magnitude * Math.Sin(Math.Tau * 440 * Math.Pow(2, (note - 69) / 12) * t);

            void Sequence(string name, int target, Func<double, double> signal, params int[] expected)
            {
                var detector = new PitchProcessor(rate, 2048, threshold);
                var events = new List<DetectionEvent>();
                detector.Reset(1, true, 0, open);
                for (int i = 0; i < rate * .84; i++)
                {
                    double t = i / (double)rate;
                    if (i == rate / 4) detector.Reset(2, true, 250, target);
                    double x = t < .06 ? 0 : t < .37 ? Wave(t, open, .25) : signal(t);
                    if (detector.Push((float)x, 1000 * t) is { Stable: true } e) events.Add(e);
                }
                var heard = events.Select(e => e.Frame!.Midi).ToArray();
                assert(heard.SequenceEqual(expected.Prepend(open)),
                    $"{name} at {rate} Hz, heard {string.Join(", ", heard)}");
                assert(events[0].Generation == 1 && events.Skip(1).All(e => e.Generation == 2 &&
                    e.TimestampMs >= 370 - 1000d * 128 / rate), $"{name} respects prompt boundary");
            }

            Sequence("Short mute, softer next pluck", octave, t => t < .415 ? 0 : Wave(t, high, .14), octave);
            Sequence("Equal-level string change", octave, t => Wave(t, high, .23), octave);
            Sequence("Octave settles late on one pluck", octave, t =>
                t < .45 ? 0 : t < .52 ? Wave(t, open, .32) : Wave(t, high, .26), octave);
            Sequence("Attack before string settles", octave, t => Wave(t, high, t < .426 ? .09 : .21), octave);
            Sequence("Wrong octave", octave, t => t < .48 ? 0 : Wave(t, open, .22), open);
            Sequence("Wrong pluck followed by correction", octave, t =>
                t < .49 ? 0 : t < .67 ? Wave(t, open, .28) : Wave(t, high, .19), open, octave);
            Sequence("Held note across repeated target", open, t => Wave(t, open, .25));
            Sequence("Repeated target after brief mute", open, t => t < .4 ? 0 : Wave(t, open, .16), open);
            Sequence("Below threshold", octave, t => t < .43 ? 0 : Wave(t, high, .012));
            Sequence("Harmonic takes over without a break", octave, t =>
                Wave(t, open, .25 * Math.Exp(-9 * (t - .37))) + Wave(t, high, .1));
            // Phase is the integral of a linear glide from D2 to D3 over 300 ms.
            double d = 440 * Math.Pow(2, (open - 69) / 12d);
            Sequence("Continuous slide", octave, t => .25 * Math.Sin(Math.Tau * d *
                (t + (t < .67 ? Math.Pow(t - .37, 2) / .6 : t - .52))));
        }
    }
}
