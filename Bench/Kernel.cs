using System.Runtime.InteropServices;

static class Kernel
{
    [DllImport("period.dll", EntryPoint = "period")]
    public static extern double Cpp(float[] frame, [Out] double[] work);
    [DllImport("period.dll", EntryPoint = "period_rust")]
    public static extern double Rust(float[] frame, [Out] double[] work);

    public static double Managed(float[] samples, double[] x)
    {
        for (int i = 0; i < 256; i++)
        {
            double sum = 0;
            for (int j = 0; j < 8; j++) sum += samples[8 * i + j];
            x[i] = sum;
        }
        double left = 0, mid = 0, best = 0, answer = 0;
        bool positive = true;
        for (int lag = 1; lag <= 222; lag++)
        {
            double ac = 0, power = 0;
            for (int j = lag; j < 256; j++)
            {
                double a = x[j], b = x[j - lag];
                ac += a * b;
                power += a * a + b * b;
            }
            double right = power > 1e-10 ? 2 * ac / power : 0;
            if (right <= 0) positive = false;
            if (!positive && mid >= .90 && mid > left && mid >= right && mid > best)
            {
                if (answer == 0) answer = lag - 1 + .5 * (left - right) / (left - 2 * mid + right);
                best = mid;
            }
            left = mid;
            mid = right;
        }
        return answer;
    }
}
