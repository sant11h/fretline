namespace Fretline.Audio;

public static class ToneGenerator
{
    public static float[] Phrase(int rate, params int[] notes)
    {
        if (notes.Length is < 1 or > 24) throw new ArgumentOutOfRangeException(nameof(notes));
        int length = (int)(rate * (notes.Length == 1 ? .82 : .56));
        var samples = new float[length * notes.Length];
        for (int n = 0; n < notes.Length; n++)
        {
            double frequency = 440 * Math.Pow(2, (notes[n] - 69d) / 12);
            for (int i = 0; i < length; i++)
            {
                double t = i / (double)rate;
                double phase = Math.Tau * frequency * t;
                double envelope = Math.Min(1, t / .004) * Math.Min(1, (length - i - 1) / (.06 * rate)) * Math.Exp(-4 * t);
                double partials = .52 * Math.Sin(2 * phase) + .28 * Math.Sin(3 * phase) + .1 * Math.Sin(4 * phase);
                samples[n * length + i] = (float)(.13 * envelope * (Math.Sin(phase) + partials * Math.Exp(-3 * t)));
            }
        }
        return samples;
    }
}
