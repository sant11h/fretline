# Fretline

**Learn bass by playing your own instrument.** Fretline listens to one note at a time, checks the pitch and octave, and shows you where to go next. It runs offline on Windows x64 with a microphone or an audio interface.

**[Download Fretline for Windows x64](https://github.com/sant11h/fretline/releases/latest/download/Fretline-win-x64.zip)** · [Releases and checksums](https://github.com/sant11h/fretline/releases/latest)

[Practice guide](docs/practice.md) · [Audio design](docs/audio.md) · [Latency measurements](Bench/README.md) · [Contributing](CONTRIBUTING.md) · [MIT license](LICENSE)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/practice-dark.png">
  <img alt="Fretline showing the natural notes on the low E string, with the open string marked as the first target" src="docs/practice-light.png">
</picture>

## Run on Windows

Download **Fretline-win-x64.zip**, extract it and open **Fretline.exe**. The portable build includes .NET 11. Windows may show a warning because the app is unsigned. Gateway and audio interface drivers are separate installs.

To update, close Fretline and extract the new ZIP to a fresh folder. Your progress and settings stay in `%LOCALAPPDATA%\Fretline`.

### Build from source

Install the [64-bit .NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0). Download and extract the source or clone the repository, then double-click **Start-Fretline.cmd**. The first launch downloads dependencies and builds the app. Later launches reuse that build.

To build and verify the latest source in PowerShell, run these commands from the project folder.

```powershell
./Build.ps1
./artifacts/Fretline/Fretline.exe
```

The entire `artifacts/Fretline` folder is portable and includes the .NET runtime. Keep the files together. After pulling changes, rerun the build with the app closed.

## Play your first notes

1. Plug in your instrument and set your headphone volume low. Click **Start listening**, choose the physical input and channel, then select **Apply and listen**.
2. Check your open strings in the [tuner](docs/tuner.png). A standard four-string bass is tuned to E1, A1, D2 and G2.
3. Start with **Foundations** and play the orange target. Learn the natural notes on one string, fill in the sharps, then find notes in random order without a timer.
4. Try a speed check. Play 11 of 13 notes correctly on the first try, within four seconds each and without hints, to unlock the next string. Review missed notes at your own pace.

## What you can practice

- **Four-string bass, five-string bass and guitar.** The four-string course has 66 lessons at 24 frets. Explore the neck, intervals, triads, scales, [modes](docs/mode.png), ear training and bass lines.
- **Your own sound.** Use ASIO for live monitoring or WASAPI for Windows input. Hear the clean signal or load an optional Gateway VST3 amp and cabinet IR. [Save presets](docs/practice.md#gateway-presets) and switch sounds during a lesson.
- **Your preferred notation.** Choose letter names or fixed-Do solfège. Choose a light or dark theme, or follow Windows. See [Display settings](docs/configuration.png).

Fretline stores progress and preferences locally. It does not save recordings. A single pitch can occur on several strings, so the app can verify the note and octave but cannot tell which string you played. Play chords as arpeggios.

See the [practice guide](docs/practice.md) for full setup, input sensitivity, monitoring, tuning and lesson details.

## Development

The desktop app uses C# and WPF. [CONTRIBUTING.md](CONTRIBUTING.md) covers the project layout, test commands and how to add a tuning. The [latency study](Bench/README.md) includes measured MiniFuse round trips and the comparison of C#, C++ and Rust pitch kernels.

## License

Fretline uses the [MIT license](LICENSE). The capture and pitch code includes work adapted from FretEcho Desktop. Gateway, amp models and impulse responses are separate downloads.
