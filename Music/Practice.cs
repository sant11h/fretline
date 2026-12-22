namespace Fretline.Music;

public sealed class Take
{
    public int Index { get; set; }
    public int Attempts { get; set; }
    public List<int> Misses { get; set; } = [];
    public List<int> Reveals { get; set; } = [];
    public int[]? Review { get; set; }
}

public sealed class Record
{
    public int Completions { get; set; }
    public int BestUnaided { get; set; }
    public int Played { get; set; }
    public int Correct { get; set; }
    public Take Take { get; set; } = new();
}

public enum Result { Ignored, Wrong, Correct, Finished }

public sealed class Practice(Instrument instrument, Lesson lesson, Record record)
{
    public Take Take => record.Take;
    public int Count => Take.Review?.Length ?? lesson.Steps.Length;
    public bool Finished => Take.Index >= Count;
    public Target Step(int i) => lesson.Steps[Take.Review?[i] ?? i];
    public Target Current => Step(Math.Min(Take.Index, Count - 1));
    public int Midi => instrument.Pitch(Current.Place);
    public bool Heard { get; private set; }
    public bool Revealed => Take.Reveals.Contains(Take.Index);
    public bool Hidden => lesson.Ear && !Revealed && !Finished;
    public bool ShowPosition => (!lesson.Recall && !lesson.Ear) || Revealed || Finished;
    public int Unaided => Take.Index - Take.Misses.Union(Take.Reveals).Count(i => i < Take.Index);
    public bool NeedsReview => Take.Misses.Count + Take.Reveals.Count > 0;

    public void Reveal()
    {
        if (!Finished && !Revealed) Take.Reveals.Add(Take.Index);
    }

    public void Listened() => Heard = true;
    public void Restart(bool review = false)
    {
        int[]? indices = review && NeedsReview
            ? Take.Misses.Union(Take.Reveals).Order().Select(i => Take.Review?[i] ?? i).ToArray() : null;
        record.Take = new() { Review = indices };
        Heard = false;
    }

    public Result Play(int midi)
    {
        if (Finished || (lesson.Ear && !Heard)) return Result.Ignored;
        Take.Attempts++;
        record.Played++;
        if (Midi != midi)
        {
            if (!Take.Misses.Contains(Take.Index)) Take.Misses.Add(Take.Index);
            return Result.Wrong;
        }
        record.Correct++;
        Heard = false;
        Take.Index++;
        if (!Finished) return Result.Correct;
        if (Take.Review == null)
        {
            record.Completions++;
            record.BestUnaided = Math.Max(record.BestUnaided, Unaided);
        }
        return Result.Finished;
    }
}
