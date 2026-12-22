using NWaves.Transforms;

namespace Fretline.Audio;

internal readonly record struct PitchEstimate(double Frequency, double Clarity);

/// <summary>MPM normalized autocorrelation using NWaves' FFT, with preallocated buffers.</summary>
internal sealed class MpmEstimator(int size)
{
    readonly RealFft fft = new(size * 2);
    readonly float[] padded = new float[size * 2];
    readonly float[] real = new float[size + 1];
    readonly float[] imaginary = new float[size + 1];
    readonly float[] correlation = new float[size * 2];
    readonly double[] nsdf = new double[size];
    readonly int[] peaks = new int[size];

    public PitchEstimate Find(float[] input, int rate)
    {
        input.CopyTo(padded, 0);
        fft.Direct(padded, real, imaginary);
        for (int i = 0; i < real.Length; i++)
        {
            real[i] = real[i] * real[i] + imaginary[i] * imaginary[i];
            imaginary[i] = 0;
        }
        fft.InverseNorm(real, imaginary, correlation);
        double energy = 2 * correlation[0];
        for (int lag = 0; lag < size; lag++)
        {
            // Cauchy-Schwarz bounds NSDF to [-1, 1]. Single-precision FFT
            // cancellation at the tail must not overpower real early peaks.
            nsdf[lag] = energy > 1e-12 ? Math.Clamp(2 * correlation[lag] / energy, -1, 1) : 0;
            energy -= (double)input[lag] * input[lag] + (double)input[size - lag - 1] * input[size - lag - 1];
        }
        int peakCount = 0, candidate = -1;
        bool tracking = false;
        for (int lag = 1; lag < size - 1; lag++)
        {
            if (nsdf[lag - 1] <= 0 && nsdf[lag] > 0) { tracking = true; candidate = lag; }
            else if (nsdf[lag - 1] > 0 && nsdf[lag] <= 0)
            {
                if (tracking && candidate > 0) peaks[peakCount++] = candidate;
                tracking = false;
            }
            else if (tracking && nsdf[lag] > nsdf[candidate]) candidate = lag;
        }
        if (peakCount == 0) return default;
        double strongest = 0;
        for (int i = 0; i < peakCount; i++) strongest = Math.Max(strongest, nsdf[peaks[i]]);
        for (int i = 0; i < peakCount; i++)
        {
            int peak = peaks[i];
            if (nsdf[peak] < strongest * 0.9) continue;
            double left = nsdf[peak - 1], middle = nsdf[peak], right = nsdf[peak + 1];
            double curvature = left - 2 * middle + right;
            double offset = Math.Abs(curvature) > 1e-12 ? (left - right) / (2 * curvature) : 0;
            double clarity = middle - (left - right) * offset / 4;
            return new(rate / (peak + offset), Math.Min(1, clarity));
        }
        return default;
    }
}
