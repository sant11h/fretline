using NAudio.Vst3;

namespace Fretline.Audio;

/// <summary>One instance for the life of an ASIO stream. Only Process runs on the audio thread.</summary>
public sealed class GatewayEffect : IDisposable
{
    public static readonly string Bundle = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), "VST3", "Gateway.vst3");
    public static bool Installed => Directory.Exists(Bundle) || File.Exists(Bundle);

    readonly Vst3Module module;
    readonly Vst3Plugin plugin;
    readonly float[] input, output;

    public GatewayEffect(int rate, int frames, byte[]? state = null)
    {
        if (!Installed) throw new FileNotFoundException($"Install the 64-bit Gateway VST3 at {Bundle}.");
        module = Vst3Module.Load(Bundle);
        try
        {
            var descriptor = module.GetClasses().FirstOrDefault(c => c.IsAudioModule && !c.IsInstrument)
                ?? throw new InvalidOperationException("Gateway has no audio effect.");
            plugin = module.CreatePlugin(descriptor, rate, frames);
            if (plugin.InputChannelCount is < 1 or > 2 || plugin.OutputChannelCount is < 1 or > 2)
                throw new NotSupportedException("Gateway must have mono or stereo input and output.");
            input = new float[frames * plugin.InputChannelCount];
            output = new float[frames * plugin.OutputChannelCount];
            if (state != null) plugin.LoadState(state);
        }
        catch
        {
            plugin?.Dispose();
            module.Dispose();
            throw;
        }
    }

    public string Description => $"{plugin.ClassInfo.Name} {plugin.ClassInfo.Version}  ·  {plugin.LatencySamples} samples reported";
    public Vst3PluginView CreateView() => plugin.CreateView() ??
        throw new InvalidOperationException("Gateway did not provide an editor.");
    public byte[] SaveState() => plugin.SaveState();

    public void Process(ReadOnlySpan<float> mono, Span<float> left, Span<float> right)
    {
        if (plugin.InputChannelCount == 1) mono.CopyTo(input);
        else for (int i = 0; i < mono.Length; i++)
            input[2 * i] = input[2 * i + 1] = mono[i];

        plugin.Process(input, output, mono.Length);
        if (plugin.OutputChannelCount == 1)
        {
            output.AsSpan(0, mono.Length).CopyTo(left);
            left.CopyTo(right);
        }
        else for (int i = 0; i < mono.Length; i++)
        {
            left[i] = output[2 * i];
            right[i] = output[2 * i + 1];
        }
    }

    public void Dispose()
    {
        try { plugin.Dispose(); }
        finally { module.Dispose(); }
    }
}
