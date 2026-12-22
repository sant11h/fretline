using System.Diagnostics;

namespace Fretline.Audio;

public static class NativeClock { public static double NowMs => Stopwatch.GetTimestamp() * 1000d / Stopwatch.Frequency; }
public sealed record AudioSettings(string? DeviceId = null, int Channel = 1, int BufferFrames = 0, int WindowSamples = 2048, double AttemptThresholdDb = -36);
public sealed record DeviceInfo(string DeviceId, string Label, string Backend)
{
    public override string ToString() => Label;
}
public sealed record PitchFrame(int Midi, double Frequency, double Cents, double Clarity, double Rms);
public sealed record DetectionEvent(int Generation, PitchFrame? Frame, bool Stable, double TimestampMs,
    double ConfirmedMs, double Rms, string TimingBasis);
public sealed record AudioControl(int Generation, bool Running, bool Paused, bool ResetBuffer, int? TargetMidi = null);
public sealed record AudioDiagnostics(string Backend, double WindowMs, double IntervalMs, int SampleRate,
    int? BufferFrames, double? DriverInputMs, long DroppedPackets, string Device, int Channel, long SessionId = 0);
