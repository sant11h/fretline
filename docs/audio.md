# Audio design and verification

## Why C# and native WPF on Windows

The most useful evidence was the previous test on this computer with an Arturia MiniFuse 2. The September 27 FretEcho experiment (`tools/native-latency/REPORT.md` in that repository) measured 7.84 ms physical headphone-to-input round trip at 64 ASIO frames, versus 17.18 ms at 256. Its 2,048-sample offline benchmark took 0.065 ms per C# analysis and 0.099 ms in JavaScript. Both needed tens of milliseconds to confirm pitch. The 1,024-sample profile missed a third of the attacks. Low E alone lasts about 24.3 ms per cycle and low B about 32.4 ms.

That makes direct interface access and a reliable pitch window more valuable here than a small improvement in arithmetic speed. [Microsoft's Windows audio overview](https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/low-latency-audio) describes ASIO and driver-dependent shared engine periods. [NAudio's ASIO guide](https://github.com/naudio/NAudio/blob/main/Docs/AsioRecording.md) covers channel selection and callback constraints. The Windows application can use the actual MiniFuse ASIO driver, with [WASAPI](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi) for other inputs. A browser's [AudioContext latency hint](https://developer.mozilla.org/en-US/docs/Web/API/AudioContext/AudioContext) does not provide equivalent driver control.

A native C++ or Rust implementation could avoid managed garbage collection in DSP. There is no comparative benchmark here showing a meaningful total response advantage on this device. C# lets us use the proven driver path, share types with WPF, and keep rendering and lesson logic out of the capture callback. This is a Windows-specific choice. WPF eliminates the need for an additional browser bridge. No display-latency advantage was measured. [Managed runtime pauses](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency) and OS scheduling remain possible.

## Pipeline

1. The input callback copies one selected channel and timestamps to a bounded single-writer queue. Reference samples are precomputed. No pitch analysis, disk writes or UI rendering run in the callback.
2. A dedicated worker looks for a volume rise every 128 samples. It preserves the first onset through secondary peaks within 35 ms. The sensitivity control starts at −36 dBFS.
3. FFT-based McLeod pitch analysis uses 2,048 samples at 44.1 or 48 kHz. Higher rates increase the window. Two consecutive estimates must agree on a MIDI note, with at least 0.9 clarity and at most 45 cents deviation. The tuner can still show quiet pitches. For a qualifying attack, the correct pitch can score as soon as it is confirmed. A mismatch must persist for at least 20 ms and reach 110 ms from the attack before the lesson counts a miss. This lets the first few cycles settle without spending the attempt on a transient octave.
4. Stable attempts go directly to the WPF dispatcher. Meter-only updates are throttled to about 30 per second. Changing prompts invalidates stale detections. The envelope latch survives pitch resets. References suppress scoring through the generated audio duration plus 230 ms for output and decay. Use headphones to reduce spill.
5. ASIO defaults to the current driver buffer. A requested buffer change can affect other software. Fretline attempts to restore the previous setting on normal close, but forced termination can bypass cleanup. Try 64 frames on MiniFuse and increase it for dropouts. Windows capture uses the available shared device period.

An 18 ms quiet gap rearms detection even when the previous loud note's envelope is still decaying. When a string change produces no clear rise in volume, the lesson also checks for a break in reliable pitch of at least 12 ms followed by a different note matching the target. The new pitch must hold for 35 ms within a 120 ms window and meet the configured threshold. This recovery path runs only for an active target. A note held across prompts cannot advance a repeated target on its own.

## ASIO monitoring

The duplex callback queues the dry instrument for pitch analysis first. In the same block it sends the selected input to both sides of the clean monitor or through one Gateway VST3 instance. It applies a gain ramp, mixes reference samples separately and bounds the stereo result. Monitoring never waits for a stable pitch. Processing must fit within the device buffer, so recheck the buffer size when loading a CPU-intensive model.

Direct monitoring writes to the selected ASIO pair in the input callback. The default is 1–2. Additional output pairs use the active driver's channel names and are saved by driver and channel index. When a Windows endpoint is selected, the callback queues the stereo mix for shared WASAPI playback and clears the ASIO outputs to avoid doubling. The single-writer, single-reader queue inserts silence on underrun and discards stale samples after a stall. The second device adds buffering and has an independent clock. Windows can convert between the source and endpoint formats. The meters measure block peaks before capture processing and after mixing, ahead of the playback device.

At 44.1 kHz the tested MiniFuse driver reported combined input and output times of 15.80 ms at 256 frames, 6.44 ms at 64 and 5.71 ms at 32. The Monitor tab displays the sum of the driver's reported sample counts divided by its sample rate. These figures exclude external routing, wireless transmission and any plug-in delay. A separate PRO X 2 shared playback test observed 10 ms render intervals and about 23 ms of endpoint padding at 44.1 kHz. Those measurements describe different parts of the audio path and cannot be subtracted to calculate an end-to-end improvement.

The UI thread loads the optional VST3 and owns its editor. While the editor is open the processor can meter input even when muted. Muting discards both processed channels before mixing the lesson audio. A managed processing exception mutes the monitor and leaves the clean detector running. The plug-in runs in-process, so a native crash can still close Fretline. The editor closes before the driver stops, then Fretline saves the plug-in state and disposes it.

Run `./Build.ps1 -Gateway -MiniFuse` with the installed plug-in and interface to exercise both paths. The automated tests render simulated input in memory and keep physical monitoring muted. During development, a separate offline check with Gateway 1.0.1 used a generated linear .nam model and a synthetic impulse response. Each affected the rendered signal and the saved state reproduced the same output energy. This does not measure the latency or CPU cost of a particular bass rig.

## Release verification

The Windows x64 release built with no warnings or errors. Run `./Build.ps1 -MiniFuse` to reproduce the instrument-interface checks, or omit the option for software tests alone.

| Check | Observed result |
| --- | --- |
| Software pitch fixtures | All 396 recognized once at the expected MIDI pitch, with attack estimates within 5 ms of the known onset |
| Time from onset to stable pitch in the sample stream | Mean 30.36 ms, 95th percentile 48.14 ms |
| MiniFuse ASIO input 1 | 44.1 kHz, 256 frames, driver-reported input 7.30 ms, 68 updates and zero queue drops in 2.4 seconds |
| MiniFuse WASAPI Input 1/2, channel 1 | 44.1 kHz, 68 updates and zero queue drops in 2.4 seconds |
| Published WPF checks | Includes live ASIO meter, muted Gateway editing, threshold change, disconnect, wrong octave, stale events, isolated progress, review, transposition and ear answer gating |

The fixtures cover every semitone from MIDI 23 through 88, at 44.1 and 48 kHz, with sine, harmonic and noisy decaying harmonic signals. The mean spans the full bass and guitar range. Lower pitches generally need more history. Separate checks cover noise, silence, muted replucks, reference generation, queue overflow, 12 keys and all three tunings. The suite caught a secondary peak that was moving some attack timestamps later by up to 16 ms.

Timing uses sample positions and excludes device delivery, CPU scheduling, screen rendering and human perception. The older physical round trip includes an output path and cannot be added to this mean to predict feedback latency. The short input tests establish capture and UI integration only. Real playing accuracy, physical output audibility, long-session stability and pluck-to-screen latency remain unmeasured in this app.

See the [follow-up experiment](../Bench/README.md) for the matched five-runtime calculation, recorded bass comparisons and MiniFuse cable measurements.
