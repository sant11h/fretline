namespace Fretline.Audio;

/// <summary>One capture writer, one DSP reader. Allocated before capture; overflow drops complete packets.</summary>
public sealed class AudioRing(int capacity = 262144)
{
    readonly float[] samples = new float[capacity];
    readonly double[] timestamps = new double[capacity];
    long write, read, dropped;
    public long DroppedPackets => Interlocked.Read(ref dropped);
    public void Write(ReadOnlySpan<float> source, double startMs, int rate)
    {
        long currentWrite = write;
        if (source.Length > capacity - (currentWrite - Volatile.Read(ref read))) { Interlocked.Increment(ref dropped); return; }
        for (int i = 0; i < source.Length; i++)
        {
            int index = (int)((currentWrite + i) % capacity);
            samples[index] = source[i]; timestamps[index] = startMs + i * 1000d / rate;
        }
        Volatile.Write(ref write, currentWrite + source.Length);
    }
    public bool TryRead(out float sample, out double timestamp)
    {
        long currentRead = read;
        if (currentRead == Volatile.Read(ref write)) { sample = 0; timestamp = 0; return false; }
        int index = (int)(currentRead % capacity);
        sample = samples[index]; timestamp = timestamps[index];
        Volatile.Write(ref read, currentRead + 1); return true;
    }
}
