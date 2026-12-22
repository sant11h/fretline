using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Fretline.Audio;

// The ASIO callback never waits for the Windows playback thread. Bound the
// backlog if the two audio clocks drift or Windows stalls.
public sealed class StereoQueue(int rate) : IWaveProvider
{
    readonly float[] samples = new float[rate / 2];
    long written, read;
    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, 2);

    public void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        long end = written;
        if (end - Volatile.Read(ref read) + left.Length * 2 > samples.Length) return;
        for (int i = 0; i < left.Length; i++)
        {
            samples[end++ % samples.Length] = left[i];
            samples[end++ % samples.Length] = right[i];
        }
        Volatile.Write(ref written, end);
    }

    public int Read(Span<byte> buffer)
    {
        var output = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(buffer);
        long end = Volatile.Read(ref written);
        // Keep at most one request plus 12 ms of audio in the queue.
        long start = Math.Max(read, end - output.Length - (rate * 12 / 1000) * 2);
        int length = (int)Math.Min(output.Length, end - start);
        for (int i = 0; i < length; i++) output[i] = samples[start++ % samples.Length];
        output[length..].Clear();
        Volatile.Write(ref read, start);
        return buffer.Length;
    }
}

internal sealed class WindowsOutput : IDisposable
{
    readonly WasapiPlayer player;
    public StereoQueue Queue { get; }
    public string Id { get; }
    public event Action<string>? Stopped;

    public WindowsOutput(string id, int rate)
    {
        using var devices = new MMDeviceEnumerator();
        using var endpoint = devices.GetDevice(id);
        Id = id;
        Queue = new(rate);
        player = new WasapiPlayerBuilder().WithDevice(endpoint).WithSharedMode().WithLatency(20)
            .WithLowLatency(required: false).WithMmcssThreadPriority("Pro Audio").Build();
        try
        {
            player.Init(Queue);
            player.PlaybackStopped += (_, e) => Stopped?.Invoke(e.Exception?.Message ?? "The output device stopped.");
            player.Play();
        }
        catch { player.Dispose(); throw; }
    }

    public void Dispose() => player.Dispose();
}
