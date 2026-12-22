# Contributing to Fretline

For a bug report, include the smallest set of steps that reproduces the problem and describe what you expected. For pitch or latency issues, include your instrument, string and fret, the detected note, audio backend, sample rate and buffer size when available. Remove personal paths, device identifiers and preset data from screenshots and logs.

## Build and extend

Use Windows x64 and the .NET 11 SDK (11.0.101 or a later stable 11.0 SDK). The development build uses the .NET 11 desktop runtime.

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

## Publishing a Windows release

Run `./Build.ps1 -ReleaseVersion 0.1.0` to test packaging locally. Substitute the intended version. The script tests the bundled executable in an isolated profile and creates `artifacts/Fretline-win-x64.zip` and a SHA-256 checksum. To load WPF's mixed-mode graphics libraries, the executable extracts its bundled runtime at startup.

After the Windows check passes on main, push a new version tag on the verified commit. For example, to publish version 0.2.0, run these commands.

```powershell
git tag v0.2.0
git push origin v0.2.0
```

The [Windows workflow](.github/workflows/windows.yml) builds and tests the tag on Windows, then publishes the verified ZIP and checksum to GitHub Releases. Branch builds, pull requests and manual runs only verify the build. Keep release tags unique. The ZIP and checksum have stable filenames so the README always links to the latest version.

## Before opening a pull request

- Run `./Build.ps1` from a Windows PowerShell terminal with the app closed. The default checks use synthetic notes and an isolated profile.
- Add a regression check in `Checks` for scoring or pitch changes. Use `Desktop/Smoke.cs` to cover UI behavior.
- Describe the change and how you tested it. For UI changes include a screenshot in both light and dark themes.
- Keep local profiles, test reports, recordings, models and plug-in state out of Git. Only include assets that you have permission to distribute.
