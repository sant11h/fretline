namespace Fretline.Music;

public record Target(Position Place, string Role, string? Spelling = null, int? Reference = null);
public record SpeedGoal(int Required, int Seconds);
public record Lesson(string Group, string TitleTemplate, string GuideTemplate, Target[] Steps,
    bool Transposable = false, bool Recall = false, bool Ear = false, int? FoundationString = null, SpeedGoal? Speed = null)
{
    // Titles are part of existing save keys and shuffle seeds.
    public string Title { get; } = new NoteNames().Expand(TitleTemplate);
    public string DisplayTitle(NoteNames names) => names.Expand(TitleTemplate);
    public string DisplayGuide(NoteNames names) => names.Expand(GuideTemplate);
}

public static class Course
{
    public static Lesson[] Build(Instrument instrument, int key, int seed)
    {
        List<Lesson> lessons = [];
        var random = new Random(seed);
        var strings = Enumerable.Range(0, instrument.Open.Length).ToArray();
        string group = "Foundations";
        Target At(int s, int f, string role) => new(new(s, f), role);
        void Add(string title, string guide, IEnumerable<Target> steps, bool recall = false, bool ear = false)
            => lessons.Add(new(group, title, guide, steps.ToArray(), Recall: recall, Ear: ear));

        // Keep the existing multi-string and ear-training shuffles stable.
        var drills = new Random(seed);
        var goal = new SpeedGoal(11, 4);
        foreach (int s in strings)
        {
            string label = $"[{instrument.StringLabel(s)}]";
            var frets = Enumerable.Range(0, 13).ToArray();
            string intro = s == 0 ? "Start on the thickest string at the bottom. Pluck it without pressing a fret, then follow the orange dot."
                : $"Stay on the {label} string. Play from the open string to the double dots at fret 12.";
            lessons.Add(new(group, $"{label} string · natural notes",
                intro + " [B] to [C] and [E] to [F] are one fret apart. Other neighboring natural notes are two frets apart.",
                frets.Where(f => !Notes.Name(instrument.Open[s] + f).Contains('♯'))
                    .Select(f => At(s, f, f == 0 ? "Play open" : f == 12 ? "One octave higher" : "Natural note")).ToArray(),
                FoundationString: s));
            lessons.Add(new(group, $"{label} string · all notes",
                "Move one fret at a time. A sharp raises a note one fret and a flat lowers it one. For example, [F♯] and [G♭] share a fret.",
                frets.Select(f => At(s, f, "Chromatic step")).ToArray(), FoundationString: s));
            drills.Shuffle(frets);
            lessons.Add(new(group, $"{label} string · find the notes",
                $"Find each note on the {label} string from open to fret 12. The small number is the octave. Take your time and use Show fret if you get stuck.",
                frets.Select(f => At(s, f, "Find the fret")).ToArray(), Recall: true, FoundationString: s));
            drills.Shuffle(frets);
            string next = s == strings.Length - 1 ? "mixed practice" : $"the [{instrument.StringLabel(s + 1)}] string";
            lessons.Add(new(group, $"{label} string · speed check",
                $"Play {goal.Required} of {frets.Length} notes on your first try within {goal.Seconds} seconds each, without hints, to unlock {next}. If time runs out, keep trying the same note.",
                frets.Select(f => At(s, f, "Find the fret")).ToArray(), Recall: true, FoundationString: s, Speed: goal));
        }

        Add("Open strings", "Pluck the thickest string, shown at the bottom, without pressing a fret. The small number beside a note is its octave. Mute each string before playing the next.",
            strings.Select(s => At(s, 0, s == 0 ? "Lowest string" : $"String {strings.Length - s}")));
        Add("Your first frets", "Press just behind the metal fret, toward the headstock. Use only enough pressure for a clear sound. Each fret raises the pitch by one semitone.",
            new[] { 0, 1, 2, 3, 4, 3, 2, 1, 0 }.Select(f => At(0, f, f == 0 ? "Release your hand" : "Fret and pluck")));
        Add("Crossing strings", "Play two notes per string. Alternate index and middle fingers on your plucking hand. Rest a finger on the string you just left to stop it ringing.",
            strings.SelectMany(s => new[] { At(s, 3, "Index finger"), At(s, 5, "Middle finger") }));
        Add("Octave landmarks", "Compare the open note with fret 12 on the same string. The name stays the same and the frequency doubles. Listen for the change in register.",
            strings.SelectMany(s => new[] { At(s, 0, "Open note"), At(s, 12, "One octave higher") }));

        group = "Fretboard";
        for (int start = 0; start <= instrument.Frets; start = start == 0 ? 5 : start + 4)
        {
            int end = start == 0 ? 4 : start + 3;
            var pool = instrument.Positions.Where(p => p.Fret >= start && p.Fret <= end).ToArray();
            if (pool.Length == 0) continue;
            random.Shuffle(pool);
            Add($"Find notes · frets {start}–{Math.Min(end, instrument.Frets)}",
                "Find the named pitch on the suggested string. Count from a familiar landmark. Beyond fret 12 the pattern repeats one octave higher. Reveal the position if you get stuck.",
                pool.Select(p => new Target(p, "Find the fret")), true);
        }

        void Pattern(string title, string guide, int[] offsets, int[] degrees, bool returnTrip = true)
        {
            var path = instrument.Fingering(key, offsets);
            var steps = path.Select((p, i) =>
            {
                int d = degrees[i];
                string role = d switch
                {
                    1 => "Root",
                    8 => "Octave",
                    0 => "Passing tone",
                    5 when offsets[i] == 8 => "Degree 5  ·  Augmented fifth",
                    5 when offsets[i] == 6 => "Degree 5  ·  Diminished fifth",
                    _ => $"Degree {d}  ·  {Notes.Distance(offsets[i] % 12)}"
                };
                return new Target(p, role, d == 0 ? null : Notes.Spelling(key, offsets[i], d));
            }).ToArray();
            if (returnTrip) steps = [.. steps, .. steps.Reverse().Skip(1)];
            lessons.Add(new(group, title, guide, steps, Transposable: true));
        }

        group = "Intervals";
        int[] degreeMap = [1, 2, 2, 3, 3, 4, 4, 5, 6, 6, 7, 7, 8];
        string[] hints = ["", "one fret, the smallest step here", "a whole step, or two frets",
            "three frets, the darker third in a minor triad", "four frets, the bright third in a major triad",
            "five frets, the usual gap between bass strings", "six frets, exactly half an octave",
            "seven frets, a stable partner for the root", "eight frets, a half step above a fifth",
            "nine frets, the characteristic sound of Dorian over a minor chord",
            "ten frets, two below the octave", "eleven frets, one below the octave", "twelve frets, the same name higher up"];
        for (int i = 1; i <= 12; i++)
            Pattern(Notes.Distance(i), $"An interval is the distance between two pitches. Play the root, go up {hints[i]}, then return. Sing the upper pitch before you play it.",
                [0, i], [1, degreeMap[i]]);

        group = "Triads";
        const string arpeggio = "Play one note at a time and mute between plucks. ";
        Pattern("Major triad", arpeggio + "Build a major chord from root, major third and perfect fifth. Return through the third and listen for its bright sound.", [0, 4, 7], [1, 3, 5]);
        Pattern("Minor triad", arpeggio + "Lower the major third by one fret to make a minor chord. The root and fifth stay in place.", [0, 3, 7], [1, 3, 5]);
        Pattern("Diminished triad", arpeggio + "Lower both the third and fifth of a major triad. Two stacked minor thirds create tension.", [0, 3, 6], [1, 3, 5]);
        Pattern("Augmented triad", arpeggio + "Raise the fifth of a major triad by one fret. Listen to the two evenly spaced major thirds.", [0, 4, 8], [1, 3, 5]);
        Pattern("First inversion", "Put the third of a major chord in the bass. Climb to the fifth and then the root above it. Hear how changing the lowest note changes the chord.", [4, 7, 12], [3, 5, 8]);
        Pattern("Second inversion", "Begin on the fifth, move to the root and finish on the major third above it. Keep each note even on the way back down.", [7, 12, 16], [5, 8, 3]);
        Pattern("Dominant seventh", "Add a minor seventh to a major triad. Listen for the pull between the third and seventh. Resolve to the root on the way back.", [0, 4, 7, 10], [1, 3, 5, 7]);

        group = "Scales";
        int[] seven = [1, 2, 3, 4, 5, 6, 7, 8];
        Pattern("Major scale", "A whole step spans two frets, a half step spans one. Climb whole, whole, half, whole, whole, whole, half. Reverse the pattern on the way down.", [0, 2, 4, 5, 7, 9, 11, 12], seven);
        Pattern("Natural minor", "Lower degrees 3, 6 and 7 of the major scale by one fret. Listen for half steps between 2 and 3, and between 5 and 6.", [0, 2, 3, 5, 7, 8, 10, 12], seven);
        Pattern("Major pentatonic", "Leave out degrees 4 and 7 of the major scale. Sing each of the five remaining notes before you pluck it.", [0, 2, 4, 7, 9, 12], [1, 2, 3, 5, 6, 8]);
        Pattern("Minor pentatonic", "Use the root, minor third, fourth, fifth and minor seventh. Keep the spaces even in time despite the wider pitch jumps.", [0, 3, 5, 7, 10, 12], [1, 3, 4, 5, 7, 8]);
        Pattern("Blues scale", "Add a passing tone between the fourth and fifth of the minor pentatonic. Move through that tense note without lingering.", [0, 3, 5, 6, 7, 10, 12], [1, 3, 4, 0, 5, 7, 8]);
        Pattern("Harmonic minor", "Raise the seventh of natural minor. Listen for the three-fret leap from the sixth and the short step into the octave.", [0, 2, 3, 5, 7, 8, 11, 12], seven);

        group = "Modes";
        void Mode(string title, string detail, params int[] notes) =>
            Pattern(title, detail + " Play up and back. Return to the same root when comparing modes so you can hear the change in color.", notes, seven);
        Mode("Ionian", "This is the major scale. Focus on the natural fourth and major seventh.", 0, 2, 4, 5, 7, 9, 11, 12);
        Mode("Dorian", "Start from natural minor and raise the sixth. Listen for a bright sixth against the minor third.", 0, 2, 3, 5, 7, 9, 10, 12);
        Mode("Phrygian", "Lower the second of natural minor. Feel the tension just one fret above the root.", 0, 1, 3, 5, 7, 8, 10, 12);
        Mode("Lydian", "Raise the fourth of the major scale. Notice the three whole steps from the root.", 0, 2, 4, 6, 7, 9, 11, 12);
        Mode("Mixolydian", "Lower the seventh of the major scale. Try hearing a dominant seventh chord inside this mode.", 0, 2, 4, 5, 7, 9, 10, 12);
        Mode("Aeolian", "This is natural minor. Compare its lowered sixth with the brighter sixth of Dorian.", 0, 2, 3, 5, 7, 8, 10, 12);
        Mode("Locrian", "Lower the second and fifth of natural minor. Listen for the diminished triad on degrees 1, 3 and 5.", 0, 1, 3, 5, 6, 8, 10, 12);

        group = "Ear training";
        // Changing the number of frets must not reshuffle an in-progress ear exercise.
        random = new Random(seed);
        var choices = strings.ToArray();
        random.Shuffle(choices);
        Add("Echo an open string", "Press Listen, then match the sound on an open string. Sing the pitch first if it helps. Use headphones so the reference stays out of your input.",
            choices.Select(s => At(s, 0, "Open string")), ear: true);
        foreach (var (title, jumps, down) in new (string, int[], bool)[]
        {
            ("Thirds by ear", [3,4], false), ("Fourths, fifths & octaves", [5,7,12], false),
            ("Descending intervals", [2,3,4,5,7,12], true), ("Mixed intervals", Enumerable.Range(1,12).ToArray(), false)
        })
        {
            var series = Enumerable.Range(0, Math.Max(6, jumps.Length)).Select(i => jumps[i % jumps.Length]).ToArray();
            random.Shuffle(series);
            Add(title, "Press Listen for two notes. Use the displayed first note as an anchor and play only the second. Try to name the interval before you answer.",
                series.Select(j =>
                {
                    var path = instrument.Fingering(random.Next(12), [0, j]);
                    return new Target(path[down ? 0 : 1], Notes.Distance(j), Reference: instrument.Pitch(path[down ? 1 : 0]));
                }), ear: true);
        }

        group = "Bass lines";
        Pattern("Root and fifth", "Count four slow beats per bar. Alternate the root and fifth, then jump to the octave. Use short, muted notes on beats two and four. Only pitch is scored.", [0, 7, 0, 7, 0, 7, 12, 7, 0], [1, 5, 1, 5, 1, 5, 8, 5, 1], false);
        Pattern("Walking up", "Walk through a major triad in steady quarter notes. Approach the octave from one fret below, then descend through the sixth and fifth.", [0, 4, 7, 11, 12, 9, 7, 4, 0], [1, 3, 5, 7, 8, 6, 5, 3, 1], false);
        Pattern("Minor groove", "Count the eighth notes aloud. Play root, octave and minor seventh, then answer with a minor pentatonic run. Mute between attacks.", [0, 12, 10, 12, 0, 3, 5, 7, 0], [1, 8, 7, 8, 1, 3, 4, 5, 1], false);
        return lessons.ToArray();
    }
}
