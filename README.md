# Fretline

An offline Windows instrument trainer. Start on a four-string bass and play through 66 lessons with a 24-fret neck. Five-string bass and guitar are also available.

![D Dorian practice screen](docs/mode.png)

## First session

1. Run **Start-Fretline.cmd** or **artifacts/Fretline/Fretline.exe**. The published x64 folder includes .NET. Keep its files together.
2. Choose **Start listening**. Select your physical input and channel. For a MiniFuse, choose its ASIO driver and the jack where the bass is connected. A Windows microphone or interface via WASAPI also works.
3. Choose **Apply and listen**. Play each open string and check the tuner. The standard bass pitches are E1, A1, D2 and G2. A reading near zero cents means you're in tune. If soft plucks fail, lower the threshold. Raise it if touching the frets triggers attempts. Press **Done** to begin scoring.
4. In **Foundations**, start with natural notes on the lowest string (E or Mi on four-string bass). Play the orange target. Pluck one note at a time and mute between notes. A miss leaves the target in place. A correct pitch advances immediately. Use **Review tricky notes** after finishing to repeat misses and reveals.
5. Under **Fretboard**, set the number of frets to match your instrument. The default is 24. The lesson selector in the top bar lists the exercises in each section.

Use headphones for ear training. With ASIO active, references follow the playback device selected in Monitor. With Windows capture they use the default playback device.

### Configuration

**Configuration → Display → Theme** defaults to **System**, which follows the Windows app theme while Fretline is open. Choose **Light** or **Dark** to override it. The change takes effect immediately and is saved when you close Configuration.

Open [Configuration → Display → Note names](docs/configuration.png). Choose **Letters** (the default) or **Solfège (fixed Do)** and select **Done**. The preview shows the current instrument’s open strings. A standard four-string bass reads **Mi1, La1, Re2, Sol2** in solfège. C is always Do, including when you transpose a lesson. Your preference is saved across sessions and instruments. Changing it preserves your current exercise and practice history.

**Configuration → Audio** contains the input, channel, ASIO buffer and pluck threshold controls.

### Hear your bass through Gateway

1. Unplug any test cable between the headphone jack and an input. Connect your bass to an instrument input and your headphones to the interface. Start with the output levels down. On MiniFuse, turn Monitor Mix fully toward USB to avoid doubling the bass.
2. Close the standalone amp app. In **Configuration → Audio**, choose the MiniFuse ASIO driver, set the physical channel and select **Apply and listen**. Check the tuner as you play. Try 64 frames for low latency, then 128 or 256 if the sound breaks up.
3. Open [Configuration → Monitor](docs/monitor.png). Pick the ASIO stereo pair routed to your headphones. **ASIO 1–2** is the default. Other pairs appear after you connect the driver. If a standalone amp works well, try the same output pair here. A separate Windows playback device adds buffering. Use **Test sound** to check the destination with one quiet note. It bypasses the amp, mute and monitor volume.
4. Choose **Clean** for the original signal, or **Gateway → Open Gateway** to load a `.nam` amp model and a `.wav` cabinet impulse response in Gateway. Use the IR only if you need cabinet simulation. Close the editor when you're done.
5. Select **Enable monitor** and raise the headphone level gradually while playing. **Done** returns to practice with the sound running. Use **Mute Gateway** or **Mute monitor** in the sidebar to silence it immediately. Reopen Configuration to edit the sound while monitoring.

Once your ASIO setup is saved, **Start listening** turns on monitoring with your last output, volume and sound. If you chose Gateway, Fretline restores the plug-in settings saved on normal disconnect or exit. If you chose Clean, it starts without effects. Muting lasts for the current session. To start future sessions muted, uncheck **Configuration → Monitor → Enable monitor when I click Start listening**.

Opening the app alone stays silent. **Apply and listen** in Configuration, changing the sound source and changing the playback device all leave monitoring muted while you set up. Software monitoring requires a duplex ASIO input with stereo outputs. WASAPI capture can still score. The monitor slider starts at −18 dB and leaves lesson tones and detection unchanged. Fretline saves your choices and volume with your profile and stores the plug-in state in `%LOCALAPPDATA%\Fretline\gateway.state`. Keep the model and IR files in place.

If you hear nothing, check the meters. **Input** shows the clean signal and **Output** shows the mix Fretline sends to the selected device. If only the input moves, check that the monitor is on and try Clean. If both meters move but Test sound is silent, check the selected device, its volume and the physical headphone connection.

For a headset with an AUX input on its wireless adapter, connect the interface headphone output to the adapter and use a direct ASIO pair routed to the headphone mix. The tested MiniFuse setup sends **ASIO 3–4 · LOOPBACK** to that mix. This depends on the interface mixer settings. Keep the input on the physical instrument jack. Routing a loopback input back to its own output can produce feedback. The time shown for direct ASIO covers driver input and output only. Wireless transport adds further delay.

Gateway is optional. Install the Windows x64 [Gateway VST3](https://www.neuralampmodeler.com/gateway) in the default location `C:\Program Files\Common Files\VST3\Gateway.vst3`. Fretline ships without models, IRs or the plug-in itself.

### Gateway presets

With the interface connected, click **Edit sound** on the main screen, select **Gateway** and open the editor. Choose the amp and cabinet IR, set the monitor volume and click **Done**. Choose **Save preset**, give the sound a name and save it. Repeat for each sound. [The preset dialog](docs/presets.png) also lets you replace or delete a named sound. Changes in the editor leave saved presets intact until you explicitly replace one.

Use the **Gateway** dropdown above the lesson to switch sounds. Switching restores the plug-in state and monitor volume, leaving the ASIO connection, output pair, mute and lesson progress alone. You can also select a preset before **Start listening**. The library lives in `%LOCALAPPDATA%\Fretline\gateway-presets.json`. Keep your original .nam and .wav files where Gateway can find them.

### Tuning

Open [Tuner](docs/tuner.png) above the lesson or click the live input meter. During practice it listens to the clean input and suspends scoring until you click **Done**. If disconnected, **Start tuner** opens a temporary input with monitoring muted. Closing the tuner releases that input.

Pluck one open string. **Auto** tracks the nearest note. Select a string to lock its target even when you're more than a semitone away. The displayed pitch is what you played. Tune up when flat and down when sharp. The center turns green within five cents of the target. The tuner uses A4 at 440 Hz and follows the selected instrument and note naming.

### How to practice

| Section | Play |
| --- | --- |
| Foundations | Learn and recall notes on one string at a time, then combine strings and compare octaves |
| Fretboard | Shuffled recall across strings in small sections covering every fret |
| Intervals | Root, interval and return for all 12 distances up to an octave |
| Triads | Major, minor, diminished, augmented, major inversions and a dominant seventh |
| Scales | Major, natural minor, both pentatonics, blues and harmonic minor |
| Modes | All seven diatonic modes with characteristic tones explained |
| Ear training | Echo a hidden string or hear a pair and find the second note by ear |
| Bass lines | Root and fifth, a walking line and a minor groove |

**Working through Foundations**

1. Start on the thickest string. Follow the natural notes to fret 12, then play every fret including the sharps. The pattern repeats an octave higher after fret 12.
2. Find the same notes in shuffled order without a time limit. Use **Show fret** if you get stuck.
3. Select **Start listening**, then **Start round** in the speed check. After a two-second count-in, each note gets four seconds. Play at least 11 of the 13 pitches correctly on the first try without hints and within the time limit. The clock uses the detected pluck time. A late answer stays on screen until you play it.
4. Review orange notes without a timer or retry with a fresh shuffle. A full passing round unlocks the next string for that instrument. After the last string, **Mix** covers open strings, fret placement, string crossings and octave landmarks.

The lesson selector lists available exercises. Previously played exercises stay accessible, and practice history follows the moved lessons. Other sections are always open.

Change keys to transpose the patterns. Green marks the shape and orange marks the current target. Outside a speed check, click any fret to audition it or use **Hear sequence** in guided lessons. Playback pauses scoring. In ear lessons, press **Listen** before each answer. Restart reshuffles recall and ear exercises.

Accuracy counts all detected attempts. First-try results exclude missed or revealed steps. Finishing in any key completes that lesson in the course, while history separates keys and instruments. Progress, selected input and preferences stay in `%LOCALAPPDATA%\Fretline\practice.json` with a previous-save backup. No recorded audio leaves memory.

### Limits

Scoring checks pitch with octave, one note at a time. Equal pitches on different strings sound alike to the detector, so fingerings are suggestions. Play chords as arpeggios. Rhythm, articulation and hand technique are coached in the text and aren't graded. Buzz, ringing strings, room noise and very strong overtones may cause missed or incorrect detections. See [audio design and verification](docs/audio.md).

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
