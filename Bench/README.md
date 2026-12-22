# Fretline latency study · 22 December 2026

**Keep C# and the 2,048-sample FFT detector. Try MiniFuse ASIO at 64 frames for practice.** On this machine the matched C++ kernel saved 0.003 ms per analysis over C#. Moving the driver from 256 to 64 frames saved about 9.3 ms of physical round trip. The most important remaining delay was waiting for enough periodic audio to recognize the low notes.

## Verified on an Arturia MiniFuse 2

Windows x64, AMD Ryzen 7 7800X3D, 44,100 Hz. A physical cable connected the front headphone output to line Input 2. Only the left channel was driven. All 13 coded bursts per setting were recovered without reported sample-position gaps. The 256-frame baseline initially measured 17.21 ms and the final repeat measured 17.16 ms. The table uses the final repeat.

| ASIO frames | Physical round trip, median | Driver reports for input alone |
| ---: | ---: | ---: |
| 256 | 17.16 ms | 7.30 ms |
| 128 | 11.31 ms | 4.40 ms |
| 64 | 7.86 ms | 2.95 ms |
| 32 | 7.11 ms | 2.22 ms |
| 16 | 6.75 ms | 1.86 ms |
| 8 | 6.59 ms | 1.68 ms |

These short measurements use the existing FretEcho latency lab with −36 dBFS tapered bursts. The figures include both directions. The input column is a driver estimate, not a physical measurement. A separate [final capture](results/restored.json) verified the original 256-frame preference and 44.1 kHz rate after all tests.

### Recorded notes through the cable

Each run sent the same 25 isolated [FreePats Yamaha RBX recordings](https://github.com/freepats/electric-bass-YR/tree/8dcb7ea9116f417273ef8c030d15e7b3aa654301) by Andrea Biasior, CC0. The set covers fingerstyle E1–D♯2 and picked E1–E2. Each 220 ms excerpt was peak-normalized to at most −36 dBFS, with starts 400 ms apart. The test used a fixed 300× digital gain on the returned signal to compensate for the deliberately low physical level. It fed Fretline's actual queue and pitch processor at −36 dBFS threshold. No input audio was saved.

| Frames | Correct first pitches | Mean time to confirmation | p95 |
| ---: | ---: | ---: | ---: |
| 256 | 25/25 | 68.18 ms | 76.90 ms |
| 64 | 75/75 | 59.67 ms | 71.44 ms |
| 32 | 73/75 | 58.49 ms | 69.61 ms |

Times are for correct results only, measured on the wall clock from the duplex callback submitting the block containing the start of the recording to the worker's detection. They include the output path, converters, capture, clip lead-in, buffering, polling and pitch detection. A real bass has no computer output leg. The UI and display are excluded. The benchmark drains the queue with a 1 ms polling sleep, while the app uses an event. The sample-index times in the JSON are a separate measure.

There was one detection per clip, zero reported queue drops and zero observed sample-position gaps. At 32 frames, finger-39 was recognized an octave low twice in three runs. This is too little evidence to blame buffer size. The median round-trip gain below 64 frames was only 0.75 ms at 32, so 64 is a reasonable starting point. These isolated samples don't establish accuracy for live playing, sustained rapid passages, string bleed or chords.

## Language comparison

Each implementation evaluated the same normalized autocorrelation search on 1,080 identical 2,048-sample float frames. The kernel averages in groups of eight up to a common scale factor and searches 222 lags with double-precision accumulation and parabolic refinement. All five returned matching periods within 1e−7 on the timed corpus. Each had 3,000 warm-ups followed by 12,960 individually timed calls. Times are elapsed microseconds, including timer overhead. Sequential runs are sensitive to system load.

| Implementation | Median µs | p95 µs | p99 µs |
| --- | ---: | ---: | ---: |
| C++ | 19.6 | 25.5 | 39.0 |
| WebAssembly, same C++ source | 19.8 | 25.5 | 39.1 |
| Rust | 20.1 | 25.7 | 38.7 |
| C# | 22.6 | 29.6 | 45.8 |
| JavaScript | 22.8 | 28.8 | 49.6 |

Rust and C++ were invoked as native functions from .NET, including interop. WebAssembly includes copying input to linear memory. JavaScript and WebAssembly ran under Node. This tests the computational part of a potential hybrid backend. It does not compare complete driver stacks, browser scheduling or garbage collection under prolonged load. The shipping FFT implementation is a different algorithm. Its 60.5 µs median and 125 µs p99 fit comfortably inside the 2.67 ms hop at 48 kHz in this run.

[CPAL](https://github.com/RustAudio/cpal) supports Windows ASIO and WASAPI. [JUCE](https://docs.juce.com/master/classjuce_1_1AudioIODeviceCallback.html) supports high-priority device callbacks. Both are realistic candidates if sustained jitter or portability becomes the constraint. Neither complete framework was benchmarked. [Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/) changes how .NET code is compiled and requires additional Windows C++ build tools. It was not tested. See also [the original design analysis](../docs/audio.md).

## Detector comparison

| Method | Synthetic correct | Mean ms | Recorded correct | Mean ms |
| --- | ---: | ---: | ---: | ---: |
| Fretline production FFT 2,048 | 1,080/1,080 | 37.21 | 25/25 | 51.11 |
| FFT 1,024 | 858/1,080 | 24.42 | 21/25 | 49.00 |
| FFT 4,096 | 1,080/1,080 | 55.65 | 25/25 | 88.61 |
| Direct kernel 2,048 | 1,080/1,080 | 37.64 | 22/25 | 49.40 |
| YIN variant 4,096 | 1,080/1,080 | 44.90 | 25/25 | 65.16 |
| Adaptive FFT | 1,080/1,080 | 33.30 | 25/25 | 51.11 |

Synthetic fixtures cover MIDI 23–67, two rates, four signal shapes and three offsets. The 24 controls are silence or white noise. The shortest window falsely triggered twice on controls and missed every synthetic E1. Other methods had zero control triggers. The production row uses the shipping attack gate. Estimator comparisons use 128-sample hops, two consecutive agreements, an RMS floor of 0.01 and ±45 cents. The [YIN](https://pubmed.ncbi.nlm.nih.gov/12002874/) variant uses a four-sample box filter and normalized difference threshold 0.10. The adaptive test accepts short-window estimates at 100–500 Hz with clarity ≥0.96 and otherwise uses 2,048 samples.

Times measure samples from known synthesis onset or file start to the first stable answer. Only correct first answers contribute to the means. The recorded files were scaled to 0.2 peak for offline testing. Adaptive FFT helped on the synthetic set but its fast path is above the recorded notes' fundamental frequencies. Evaluate it on higher-register recordings before changing the app. The direct kernel made three mistakes on the real files despite perfect synthetic accuracy.

## Reproduce

The benchmark project is separate from the application build. Use PowerShell on Windows x64 with .NET 10, Node 24.15.0, Zig 0.14.1 and Rust 1.100.1 for the x86_64-pc-windows-gnu host. Use FFmpeg and Git for the optional recordings. From the repository root run:

```powershell
./Bench/Run.ps1 -Recorded
```

Pass explicit paths with `-Rustc` and `-Zig` if needed. Omit `-Recorded` to skip fetching samples. The runner uses any existing decoded files under reports/bench/yr. This script performs offline analysis only. The [snapshot](results/) preserves timing and error data. Hardware runs require a separate explicit mode.

For physical tests use the [Arturia hardware layout](https://www.arturia.com/products/audio/minifuse/minifuse-2). Close monitoring software and turn speaker and headphone levels down. Keep Monitor Mix fully toward USB throughout the loopback to prevent feedback. Use line mode on Input 2, 48V off, low gain, and a ¼-inch TRS cable from the headphone output to Input 2. Raise headphone level slightly. Confirm a clean return around 0.00065 peak with the FretEcho lab before using the fixed test gain. This setup is specific to the measured interface.

```powershell
# Run from reports/bench after building the two tools. Each command sends audio.
dotnet ../../../fretecho/tools/native-latency/bin/Release/net9.0-windows/FretEcho.LatencyLab.dll loopback --device MiniFuse --input-channel 2 --output-channel 1 --seconds 5 --buffer 64 --output cable-64.json
dotnet ../../Bench/bin/Release/net10.0-windows/Bench.dll --headphones-to-input2 64
```

The cable runner expects the 256-frame driver preference and 44.1 kHz. Save each run's JSON before repeating. Let the process finish to restore the buffer. Turn the headphone level down and remove the cable before restoring monitoring.
