using System.Text.RegularExpressions;

namespace Fretline.Music;

// Only change the spelling shown to the player. Keep the original letter for
// interval spelling and octave arithmetic, including B♯ and C♭.
public readonly record struct NoteNames(bool FixedDo)
{
    static readonly string[] Syllables = ["La", "Si", "Do", "Re", "Mi", "Fa", "Sol"];

    public string Format(string spelling) =>
        FixedDo && spelling is [>= 'A' and <= 'G', ..]
            ? Syllables[spelling[0] - 'A'] + spelling[1..]
            : spelling;

    public string Pitch(int midi, bool octave = true) => Format(Notes.Name(midi, octave));

    // Only bracketed notes are translated so words like "A" remain unchanged.
    public string Expand(string text)
    {
        if (!text.Contains('[')) return text;
        var names = this;
        return Regex.Replace(text, @"\[([A-G][♯♭]*\d*)\]", m => names.Format(m.Groups[1].Value));
    }
}
