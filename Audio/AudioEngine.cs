using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Fretline.Audio;

public sealed class AudioEngine : IDisposable
{
    public string? GatewayStateFile { get; init; }
    public InstrumentMonitor? Monitor { get; private set; }
    sealed record OutputRoute(string? Id = null, int Channel = 0, WindowsOutput? Windows = null);
    OutputRoute output = new();
    public string? OutputId => output.Id;
    public const string PairPrefix = "asio-pair:";
    public static readonly DeviceInfo DefaultOutput = new("", "ASIO 1–2  ·  Main output", "asio");
    public IReadOnlyList<DeviceInfo> AsioOutputs { get; private set; } = [DefaultOutput];
    public double? AsioLatencyMs => asio == null ? null :
        (asio.InputLatencySamples + asio.OutputLatencySamples) * 1000d / asio.CurrentSampleRate;
    AsioDevice? asio;
    WasapiRecorder? wasapi;
    Thread? worker;
    readonly AutoResetEvent ready = new(false);
    volatile bool stopping;
    AudioRing ring = new();
    PitchProcessor? processor;
    AudioControl control = new(0, true, false, true);
    AudioDiagnostics? diagnostics;
    int? originalBuffer;
    string? asioName;
    int inputChannel;
    long lastDropped;
    long session;
    double attemptThreshold;
    double driverInputLatencyMs;
    public event Action<DetectionEvent>? Detection;
    public event Action<string>? Error;
    public AudioDiagnostics? Diagnostics => diagnostics is null ? null : diagnostics with { DroppedPackets = ring.DroppedPackets };

    public static DeviceInfo[] ListDevices()
    {
        var result = AsioDevice.GetDriverNames().Select(n => new DeviceInfo("asio:" + n, n + " (ASIO)", "asio")).ToList();
        using var enumerator = new MMDeviceEnumerator();
        using var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
        result.AddRange(devices.Select(d => new DeviceInfo("wasapi:" + d.ID, d.FriendlyName + " (WASAPI)", "wasapi")));
        return result.ToArray();
    }

    public static DeviceInfo[] ListOutputs()
    {
        using var enumerator = new MMDeviceEnumerator();
        using var devices = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        return devices.Select(d => new DeviceInfo(d.ID, d.FriendlyName, "wasapi")).ToArray();
    }

    // Called from the UI thread. A failed switch leaves the previous device
    // selected and the instrument muted.
    public void SelectOutput(string? id)
    {
        if (OutputId == id) return;
        if (Monitor == null) throw new InvalidOperationException("Connect an ASIO input first.");
        Monitor.Mute();
        StopTone();
        WindowsOutput? next = null;
        int channel = 0;
        if (id?.StartsWith(PairPrefix, StringComparison.Ordinal) == true)
        {
            int index = -1;
            for (int i = 1; i < AsioOutputs.Count; i++)
                if (AsioOutputs[i].DeviceId == id) index = i;
            if (index < 0) throw new ArgumentException("Choose an available output pair for this ASIO driver.");
            channel = index * 2;
            if (inputChannel / 2 == index && AsioOutputs[index].Label.Contains("loopback", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a physical instrument input before routing to loopback.");
        }
        else if (id != null)
        {
            next = new WindowsOutput(id, diagnostics!.SampleRate);
            next.Stopped += message =>
            {
                if (!stopping && Volatile.Read(ref output).Windows == next) Error?.Invoke(message);
            };
        }
        Interlocked.Exchange(ref output, new OutputRoute(id, channel, next)).Windows?.Dispose();
    }

    public AudioDiagnostics Open(AudioSettings settings, string? outputId = null)
    {
        Close();
        session++;
        control = new(0, true, false, true);
        if (settings.Channel < 1 || settings.Channel > 64) throw new ArgumentException("Input channel must be between 1 and 64.");
        if (settings.BufferFrames is not (0 or 8 or 16 or 32 or 64 or 128 or 256 or 512)) throw new ArgumentException("Unsupported buffer selection.");
        if (settings.WindowSamples is not (2048 or 4096 or 8192)) throw new ArgumentException("Unsupported pitch window.");
        if (!double.IsFinite(settings.AttemptThresholdDb) || settings.AttemptThresholdDb is < -60 or > -12) throw new ArgumentException("Attempt threshold must be between -60 and -12 dBFS.");
        string? selected = settings.DeviceId;
        if (string.IsNullOrEmpty(selected))
        {
            var available = ListDevices();
            selected = available.FirstOrDefault(d => d.Backend == "asio" && d.Label.Contains("MiniFuse", StringComparison.OrdinalIgnoreCase))?.DeviceId
                ?? available.FirstOrDefault(d => d.Backend == "wasapi" && !d.Label.Contains("loopback", StringComparison.OrdinalIgnoreCase))?.DeviceId;
        }
        if (selected is null) throw new InvalidOperationException("No audio input is available.");
        ring = new AudioRing(); stopping = false; inputChannel = settings.Channel - 1;
        try
        {
            if (selected.StartsWith("asio:", StringComparison.Ordinal)) OpenAsio(selected[5..], settings);
            else if (selected.StartsWith("wasapi:", StringComparison.Ordinal)) OpenWasapi(selected[7..], settings);
            else throw new ArgumentException("Choose an input from the desktop audio device list.");
            if (asio != null && outputId != null) SelectOutput(outputId);
            int rate = diagnostics!.SampleRate;
            int window = Math.Max(settings.WindowSamples, rate > 96000 ? 8192 : rate > 48000 ? 4096 : 2048);
            diagnostics = diagnostics with { WindowMs = window * 1000d / rate };
            processor = new PitchProcessor(rate, window, Math.Pow(10, settings.AttemptThresholdDb / 20));
            Volatile.Write(ref attemptThreshold, Math.Pow(10, settings.AttemptThresholdDb / 20));
            worker = new Thread(Process) { IsBackground = true, Name = "Fretline pitch analysis", Priority = ThreadPriority.AboveNormal };
            worker.Start();
            if (asio is not null) asio.Start(); else wasapi!.StartRecording();
            return Diagnostics!;
        }
        catch { Close(); throw; }
    }

    void OpenAsio(string name, AudioSettings settings)
    {
        asioName = name; asio = AsioDevice.Open(name);
        var caps = asio.Capabilities;
        if (settings.Channel > caps.NbInputChannels) throw new ArgumentException("That ASIO input channel is unavailable.");
        int rate = asio.CurrentSampleRate;
        if (settings.BufferFrames != 0 && settings.BufferFrames != caps.BufferPreferredSize) originalBuffer = caps.BufferPreferredSize;
        AsioOutputs = Enumerable.Range(0, caps.NbOutputChannels / 2).Select(pair =>
        {
            if (pair == 0) return DefaultOutput;
            int first = pair * 2;
            string label = caps.OutputChannelInfos[first].name;
            if (label.EndsWith(" Left", StringComparison.OrdinalIgnoreCase)) label = label[..^5];
            return new DeviceInfo($"{PairPrefix}{name}/{first}", $"ASIO {first + 1}–{first + 2}  ·  {label}", "asio");
        }).ToArray();
        asio.InitDuplex(new AsioDuplexOptions
        {
            InputChannels = [inputChannel],
            OutputChannels = caps.AllOutputChannels,
            BufferSize = settings.BufferFrames == 0 ? null : settings.BufferFrames,
            Processor = (in AsioProcessBuffers block) =>
            {
                if (stopping) return;
                double firstSampleMs = NativeClock.NowMs - Volatile.Read(ref driverInputLatencyMs);
                var input = block.GetInput(0);
                ring.Write(input, firstSampleMs, rate);
                ready.Set();
                var playback = Volatile.Read(ref tone);
                int count = playback == null ? 0 : Math.Min(block.Frames, playback.Samples.Length - playback.Position);
                ReadOnlySpan<float> reference = playback == null ? default : playback.Samples.AsSpan(playback.Position, count);
                if (Monitor is { } monitor)
                {
                    var destination = Volatile.Read(ref output);
                    var left = block.GetOutput(destination.Channel);
                    var right = block.GetOutput(destination.Channel + 1);
                    monitor.Render(input, left, right, reference);
                    if (destination.Windows != null)
                    {
                        destination.Windows.Queue.Write(left, right);
                        left.Clear();
                        right.Clear();
                    }
                }
                else if (block.OutputChannelCount > 0)
                    reference.CopyTo(block.GetOutput(0));
                if (playback != null)
                {
                    playback.Position += count;
                    if (playback.Position == playback.Samples.Length) Interlocked.CompareExchange(ref tone, null, playback);
                }
            }
        });
        if (caps.NbOutputChannels >= 2) Monitor = new(rate, asio.FramesPerBuffer, GatewayStateFile);
        Volatile.Write(ref driverInputLatencyMs, asio.InputLatencySamples * 1000d / rate);
        diagnostics = new("native-asio", settings.WindowSamples * 1000d / rate, 128000d / rate, rate,
            asio.FramesPerBuffer, driverInputLatencyMs, 0, name, settings.Channel, session);
        asio.LatenciesChanged += (_, _) => { if (asio is not null) Volatile.Write(ref driverInputLatencyMs, asio.InputLatencySamples * 1000d / rate); };
        asio.Stopped += (sender, e) => { if (!stopping && sender == asio) Error?.Invoke(e.Exception?.Message ?? "ASIO input stopped."); };
        asio.ResyncOccurred += (_, _) => Error?.Invoke("The ASIO driver requested resynchronization. Restart the input before comparing timings.");
        asio.DriverResetRequest += (_, _) => Error?.Invoke("The ASIO configuration changed. Restart the input to apply it.");
    }

    void OpenWasapi(string id, AudioSettings settings)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var device = enumerator.GetDevice(id);
        try
        {
            wasapi = new WasapiRecorderBuilder().WithDevice(device).WithLowLatency(required: false)
                .WithRawMode().WithMmcssThreadPriority("Pro Audio").Build();
        }
        catch (Exception ex) when (ex is NotSupportedException or System.Runtime.InteropServices.COMException)
        {
            wasapi = new WasapiRecorderBuilder().WithDevice(device).Build();
        }
        wasapi.RecordingStopped += (sender, e) => { if (!stopping && sender == wasapi) Error?.Invoke(e.Exception?.Message ?? "Windows input stopped."); };
        var format = wasapi.WaveFormat;
        if (settings.Channel > format.Channels) throw new ArgumentException("That WASAPI input channel is unavailable.");
        bool floating = format.Encoding == WaveFormatEncoding.IeeeFloat || format is WaveFormatExtensible ext
            && ext.SubFormat == new Guid("00000003-0000-0010-8000-00aa00389b71");
        if (!floating && format.BitsPerSample is not (16 or 24 or 32)) throw new ArgumentException("Unsupported input sample format.");
        var decoded = new float[format.SampleRate];
        wasapi.DataAvailable += (data, flags, position, qpc) =>
        {
            int frames = data.Length / format.BlockAlign;
            if (frames == 0 || frames > decoded.Length) return;
            for (int i = 0; i < frames; i++)
            {
                int offset = i * format.BlockAlign + inputChannel * (format.BitsPerSample / 8);
                decoded[i] = floating ? BitConverter.ToSingle(data.Slice(offset, 4)) : format.BitsPerSample switch
                {
                    16 => BitConverter.ToInt16(data.Slice(offset, 2)) / 32768f,
                    24 => ((data[offset] | data[offset + 1] << 8 | data[offset + 2] << 16) << 8 >> 8) / 8388608f,
                    _ => BitConverter.ToInt32(data.Slice(offset, 4)) / 2147483648f,
                };
            }
            double firstSampleMs = qpc > 0 ? qpc / 10000d : NativeClock.NowMs - frames * 1000d / format.SampleRate;
            ring.Write(decoded.AsSpan(0, frames), firstSampleMs, format.SampleRate); ready.Set();
        };
        diagnostics = new("native-wasapi", settings.WindowSamples * 1000d / format.SampleRate, 128000d / format.SampleRate,
            format.SampleRate, null, null, 0, device.FriendlyName, settings.Channel, session);
    }

    void Process()
    {
        int appliedGeneration = int.MinValue;
        double lastDisplay = 0;
        double appliedThreshold = double.NaN;
        try
        {
            while (!stopping)
            {
                while (ring.TryRead(out float sample, out double timestamp))
                {
                    if (stopping) break;
                    double threshold = Volatile.Read(ref attemptThreshold);
                    if (threshold != appliedThreshold) { processor!.SetAttemptThreshold(threshold); appliedThreshold = threshold; }
                    var current = Volatile.Read(ref control);
                    if (current.Generation != appliedGeneration)
                    {
                        processor!.Reset(current.Generation, current.ResetBuffer, NativeClock.NowMs, current.TargetMidi);
                        appliedGeneration = current.Generation;
                    }
                    if (ring.DroppedPackets != lastDropped)
                    {
                        lastDropped = ring.DroppedPackets; processor!.Reset(current.Generation, true, NativeClock.NowMs, current.TargetMidi);
                        Error?.Invoke("Audio processing dropped a packet. Increase the buffer size before comparing timings.");
                    }
                    var detected = processor!.Push(sample, timestamp);
                    // Keep tracking volume while references / sessions are paused,
                    // but never deliver their attempts to the trainer.
                    if (!current.Running || current.Paused) continue;
                    if (detected is not null && (detected.Stable || timestamp - lastDisplay >= 1000d / 30))
                    { lastDisplay = timestamp; Detection?.Invoke(detected); }
                }
                ready.WaitOne(10);
            }
        }
        catch (Exception error) { Error?.Invoke("Audio processing stopped: " + error.Message); }
    }

    public void Control(AudioControl value) => Volatile.Write(ref control, value);
    public void SetAttemptThresholdDb(double value)
    {
        if (!double.IsFinite(value) || value is < -60 or > -12) throw new ArgumentException("Attempt threshold must be between -60 and -12 dBFS.");
        Volatile.Write(ref attemptThreshold, Math.Pow(10, value / 20));
    }
    public void ShowControlPanel() { if (asio is null) throw new InvalidOperationException("Open an ASIO input first."); asio.ShowControlPanel(); }
    TonePlayback? tone;
    sealed class TonePlayback(float[] samples)
    {
        public readonly float[] Samples = samples;
        public int Position;
    }
    WasapiPlayer? fallbackTone;
    public void StopTone()
    {
        Volatile.Write(ref tone, null);
        fallbackTone?.Dispose();
        fallbackTone = null;
    }

    public void TestOutput()
    {
        if (Monitor == null) throw new InvalidOperationException("Connect an ASIO input first.");
        var samples = ToneGenerator.Phrase(diagnostics!.SampleRate, 57);
        for (int i = 0; i < samples.Length; i++) samples[i] *= .2f;
        Volatile.Write(ref tone, new TonePlayback(samples));
    }

    public int Play(params int[] notes)
    {
        int rate = diagnostics?.SampleRate ?? 44100;
        var samples = ToneGenerator.Phrase(rate, notes);
        if (asio is not null) Volatile.Write(ref tone, new TonePlayback(samples));
        else
        {
            fallbackTone?.Dispose();
            var provider = new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(rate, 1), TimeSpan.FromSeconds(1 + samples.Length / (double)rate)) { ReadFully = false };
            var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
            provider.AddSamples(bytes, 0, bytes.Length);
            fallbackTone = new WasapiPlayerBuilder().WithLatency(40).WithLowLatency().WithMmcssThreadPriority("Pro Audio").Build(); fallbackTone.Init(provider); fallbackTone.Play();
        }
        return (int)Math.Ceiling(samples.Length * 1000d / rate);
    }
    public void Close()
    {
        stopping = true;
        Exception? failure = null;
        try { asio?.Dispose(); } catch (Exception error) { failure = error; } finally { asio = null; }
        AsioOutputs = [DefaultOutput];
        try { Interlocked.Exchange(ref output, new OutputRoute()).Windows?.Dispose(); } catch (Exception error) { failure ??= error; }
        try { Monitor?.Dispose(); } catch (Exception error) { failure ??= error; } finally { Monitor = null; }
        try { wasapi?.Dispose(); } catch (Exception error) { failure ??= error; } finally { wasapi = null; }
        ready.Set(); worker?.Join(); worker = null;
        tone = null; fallbackTone?.Dispose(); fallbackTone = null; lastDropped = 0;
        if (originalBuffer is int original && asioName is not null)
        {
            try { using var restore = AsioDevice.Open(asioName); restore.InitRecording(new AsioRecordingOptions { InputChannels = [inputChannel], BufferSize = original }); }
            catch (Exception error) { failure = new InvalidOperationException($"Restore {asioName}'s buffer to {original} frames in its control panel: {error.Message}", error); }
        }
        originalBuffer = null; asioName = null; diagnostics = null;
        if (failure is not null) throw failure;
    }
    public void Dispose() { Close(); ready.Dispose(); }
}
