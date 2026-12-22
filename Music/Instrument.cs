namespace Fretline.Music;

// String indices run from lowest pitch to highest. Fret zero means open.
public readonly record struct Position(int String, int Fret);

public sealed record Instrument(string Id, string Name, int[] Open, int Frets)
{
    public static readonly Instrument[] Library =
    [
        new("bass4", "4-string bass", [28, 33, 38, 43], 24),
        new("bass5", "5-string bass", [23, 28, 33, 38, 43], 24),
        new("guitar6", "6-string guitar", [40, 45, 50, 55, 59, 64], 24)
    ];

    public int Pitch(Position p) => Open[p.String] + p.Fret;
    public string StringName(int s) => Notes.Name(Open[s], false);
    public string StringLabel(int s) => Open.Count(n => n % 12 == Open[s] % 12) > 1 ?
        Notes.Name(Open[s]) : StringName(s);
    public IEnumerable<Position> Positions =>
        from s in Enumerable.Range(0, Open.Length)
        from f in Enumerable.Range(0, Frets + 1)
        select new Position(s, f);

    // Pick a playable octave, then keep the hand near one four-fret box.
    public Position[] Fingering(int key, int[] steps)
    {
        var positions = Positions.ToLookup(Pitch);
        var options = from root in Positions
                      where Pitch(root) % 12 == key && steps.All(i => positions[Pitch(root) + i].Any())
                      let anchor = Math.Max(1, root.Fret - 1)
                      let path = steps.Select(i => i == 0 ? root : positions[Pitch(root) + i]
                          .MinBy(p => Math.Abs(p.Fret - anchor - 1.5) + (p.Fret == 0 ? 1.5 : 0))).ToArray()
                      let reach = path.Max(p => p.Fret) - path.Min(p => p.Fret)
                      orderby Math.Max(0, reach - 3) * 5 + Math.Abs(root.Fret - 4) + root.String * .65
                      select path;
        return options.First();
    }
}

public static class Notes
{
    public static readonly string[] Keys = ["C", "D♭", "D", "E♭", "E", "F", "F♯", "G", "A♭", "A", "B♭", "B"];
    static readonly string[] Names = ["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];
    public static string Name(int midi, bool octave = true) =>
        Names[midi % 12] + (octave ? (midi / 12 - 1).ToString() : "");

    public static string Spelling(int key, int interval, int degree)
    {
        const string letters = "CDEFGAB";
        char letter = letters[(letters.IndexOf(Keys[key][0]) + degree - 1) % 7];
        int alteration = (key + interval - Array.IndexOf(Names, letter.ToString()) + 18) % 12 - 6;
        return letter + new string(alteration < 0 ? '♭' : '♯', Math.Abs(alteration));
    }

    public static string Distance(int semitones) => Math.Abs(semitones) switch
    {
        0 => "Unison",
        1 => "Minor second",
        2 => "Major second",
        3 => "Minor third",
        4 => "Major third",
        5 => "Perfect fourth",
        6 => "Tritone",
        7 => "Perfect fifth",
        8 => "Minor sixth",
        9 => "Major sixth",
        10 => "Minor seventh",
        11 => "Major seventh",
        12 => "Octave",
        _ => $"{Math.Abs(semitones)} semitones"
    };
}
