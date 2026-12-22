namespace Fretline.Audio;

/// <summary>Owned by one duplex stream. Load and dispose on the UI thread, render on ASIO.</summary>
public sealed class InstrumentMonitor(int sampleRate, int frames, string? stateFile = null) : IDisposable
{
    enum Route { Muted, Clean, Gateway }
    volatile Route route;
    volatile float volume = .125f;
    volatile GatewayEffect? gateway;
    readonly object pluginGate = new();
    GatewayEffect? renderedEffect;
    volatile Exception? fault;
    volatile bool editing;
    float gain;
    readonly float decay = MathF.Pow(10f, -1.5f * frames / sampleRate);
    volatile float inputPeak, outputPeak;
    public float InputPeak => inputPeak;
    public float OutputPeak => outputPeak;

    public bool Enabled => route != Route.Muted;
    public bool UsingGateway => route == Route.Gateway;
    public string? Failure => fault?.Message;
    public void SetVolume(double db) => volume = double.IsFinite(db)
        ? (float)Math.Pow(10, Math.Clamp(db, -60, 0) / 20) : 0;

    public GatewayEffect LoadGateway()
    {
        if (fault != null) throw new InvalidOperationException("Reconnect the input to restart Gateway.", fault);
        if (gateway != null) return gateway;
        byte[]? state = File.Exists(stateFile) ? File.ReadAllBytes(stateFile) : null;
        try { gateway = new GatewayEffect(sampleRate, frames, state); }
        catch (Exception ex) when (state != null)
        {
            throw new InvalidOperationException($"Gateway could not start. To try a fresh setup, move {stateFile} aside. {ex.Message}", ex);
        }
        return gateway;
    }

    public byte[] CapturePreset()
    {
        if (editing) throw new InvalidOperationException("Close the Gateway editor before saving.");
        var effect = LoadGateway();
        lock (pluginGate) return effect.SaveState();
    }

    public void ApplyPreset(byte[] state, double db)
    {
        if (editing) throw new InvalidOperationException("Close the Gateway editor before changing presets.");
        // Prepare the replacement on the UI thread while the old sound still plays.
        var next = new GatewayEffect(sampleRate, frames, state);
        GatewayEffect? old;
        lock (pluginGate)
        {
            old = gateway;
            gateway = next;
            fault = null;
            SetVolume(db);
            if (Enabled) route = Route.Gateway;
        }
        old?.Dispose();
    }

    public void SetEditing(bool value)
    {
        if (value && gateway == null) throw new InvalidOperationException("Load Gateway before editing.");
        editing = value;
    }

    public void Enable(bool useGateway)
    {
        Mute();
        if (useGateway) LoadGateway();
        route = useGateway ? Route.Gateway : Route.Clean;
    }

    public void Mute() => route = Route.Muted;

    // The pitch worker already has its own copy of the dry input. The reference
    // bypasses both the amp and the monitor volume, even in a partial last block.
    public void Render(ReadOnlySpan<float> input, Span<float> left, Span<float> right, ReadOnlySpan<float> reference)
    {
        var current = route;
        float target = volume;
        inputPeak = Math.Max(inputPeak * decay, Peak(input));
        // Let the editor meter input and apply parameter changes while muted.
        // In that case both processed buffers are discarded before mixing.
        if (current == Route.Gateway || (current == Route.Muted && editing && fault == null))
        {
            // Never wait for a preset snapshot on the driver thread.
            if (!Monitor.TryEnter(pluginGate)) current = Route.Muted;
            else
            {
                try
                {
                    var effect = gateway!;
                    target = volume;
                    if (effect != renderedEffect) { gain = 0; renderedEffect = effect; }
                    effect.Process(input, left, right);
                }
                catch (Exception ex)
                {
                    fault = ex;
                    route = current = Route.Muted;
                }
                finally { Monitor.Exit(pluginGate); }
            }
        }
        if (current == Route.Muted || route != current)
        {
            gain = 0;
            left.Clear();
            right.Clear();
            reference.CopyTo(left);
            reference.CopyTo(right);
            outputPeak = Math.Max(outputPeak * decay, Peak(reference));
            return;
        }

        float peak = 0;
        float step = 1f / (.005f * sampleRate);
        for (int i = 0; i < input.Length; i++)
        {
            gain += Math.Clamp(target - gain, -step, step);
            float tone = i < reference.Length ? reference[i] : 0;
            left[i] = Limit((current == Route.Clean ? input[i] : left[i]) * gain + tone);
            right[i] = Limit((current == Route.Clean ? input[i] : right[i]) * gain + tone);
            peak = Math.Max(peak, Math.Max(Math.Abs(left[i]), Math.Abs(right[i])));
        }
        outputPeak = Math.Max(outputPeak * decay, peak);
    }

    static float Peak(ReadOnlySpan<float> block)
    {
        float value = 0;
        foreach (float sample in block)
            if (float.IsFinite(sample)) value = Math.Max(value, Math.Abs(sample));
        return value;
    }

    static float Limit(float sample) => float.IsFinite(sample) ? Math.Clamp(sample, -1f, 1f) : 0;

    // Called only after the driver has stopped and the native editor has closed.
    public void Dispose()
    {
        Mute();
        var effect = gateway;
        gateway = null;
        if (effect == null) return;
        using (effect)
        {
            if (stateFile == null || fault != null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
            File.WriteAllBytes(stateFile + ".tmp", effect.SaveState());
            File.Move(stateFile + ".tmp", stateFile, true);
        }
    }
}
