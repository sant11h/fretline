# Contributing to Fretline

For a bug report, include the smallest set of steps that reproduces the problem and describe what you expected. For pitch or latency issues, include your instrument, string and fret, the detected note, audio backend, sample rate and buffer size when available. Remove personal paths, device identifiers and preset data from screenshots and logs.

## Build and extend

Use Windows x64 and a .NET 10 or later SDK with the .NET 10 desktop runtime for development.

```powershell
./Build.ps1
dotnet run --project Desktop
```

The script restores locked packages, runs the checks, publishes a self-contained app and smoke-tests that executable using a new isolated profile under `reports/`. The default build enumerates input devices without opening one. With the MiniFuse connected and free, `./Build.ps1 -MiniFuse` also tests live input without playing any tones.

Add `-Gateway` to exercise the installed VST3, including editor attachment, processing and state restoration. The combined test keeps software monitoring muted on the physical device.

- **Music** is a platform-independent .NET library. Add standard fretted tunings to `Instrument.Library` with a unique ID, display name, low-to-high open MIDI pitches and fret limit. For example, a drop-D bass uses `[26, 33, 38, 43]`. The current UI supports 17–24 frets on the included presets. The fingering search assumes ascending tuning and one semitone per fret. Check that new ranges cover the course's octave and inversion exercises.
- **Course.Build** generates the lessons. Patterns specify semitone offsets and scale degrees. **Practice** evaluates attempts, reveals and review sets. Progress keys use the instrument ID, group, lesson title and optional key, so migrate saved keys if renaming lessons.
- **Audio** owns capture, pitch estimation and reference synthesis. The MIT-licensed capture, queue, contracts and pitch code were adapted from FretEcho Desktop. See [LICENSE](LICENSE).
- **Desktop** is the WPF shell and persistence layer. **Checks** exercises course generation, session rules and the DSP. No web server or browser runtime is needed.

## Before opening a pull request

- Run `./Build.ps1` from a Windows PowerShell terminal with the app closed. The default checks use synthetic notes and an isolated profile.
- Add a regression check in `Checks` for scoring or pitch changes. Use `Desktop/Smoke.cs` to cover UI behavior.
- Describe the change and how you tested it. For UI changes include a screenshot in both light and dark themes.
- Keep local profiles, test reports, recordings, models and plug-in state out of Git. Only include assets that you have permission to distribute.
