using System.IO;
using System.Text.Json;
using Fretline.Audio;
using Fretline.Music;

namespace Fretline;

public sealed class Profile
{
    public AudioSettings Audio { get; set; } = new();
    public string InstrumentId { get; set; } = "bass4";
    public Dictionary<string, int> FretCounts { get; set; } = [];
    public Instrument Configure(Instrument model) =>
        model with { Frets = Math.Clamp(FretCounts.GetValueOrDefault(model.Id, model.Frets), 17, model.Frets) };
    public int Key { get; set; }
    public string? PresetName { get; set; }
    public string? OutputId { get; set; }
    public double MonitorDb { get; set; } = -18;
    public bool PreferGateway { get; set; } = GatewayEffect.Installed;
    public bool MonitorOnStart { get; set; } = true;

    public void StartMonitor(InstrumentMonitor? monitor)
    {
        if (!MonitorOnStart || monitor == null) return;
        monitor.SetVolume(MonitorDb);
        monitor.Enable(PreferGateway);
    }

    public ThemeChoice Theme { get; set; } = ThemeChoice.System;
    public bool UseSolfege { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public NoteNames Names => new(UseSolfege);
    public Dictionary<string, int> Seeds { get; set; } = [];
    public string Lesson { get; set; } = "";
    public int CourseVersion { get; set; }
    public Dictionary<string, Record> History { get; set; } = [];

    public void UpgradeFoundations()
    {
        if (CourseVersion >= 1) return;
        foreach (var instrument in Instrument.Library)
        {
            var units = Course.Build(instrument, 0, 0).Where(l => l.Group == "Foundations").ToArray();
            foreach (var unit in units.Where(l => l.FoundationString != null && !l.Recall))
            {
                string old = $"{instrument.Id}/Fretboard/{unit.Title}";
                if (History.TryGetValue(old, out var record) && History.TryAdd($"{instrument.Id}/Foundations/{unit.Title}", record))
                    History.Remove(old);
            }
            if (InstrumentId == instrument.Id && units.Any(l => l.Title == Lesson && l.FoundationString == null))
                Lesson = units[0].Title;
        }
        CourseVersion = 1;
    }

    public Record For(Lesson lesson)
    {
        string id = $"{InstrumentId}/{lesson.Group}/{lesson.Title}" + (lesson.Transposable ? "/" + Key : "");
        if (!History.TryGetValue(id, out var data)) History[id] = data = new();
        if (data.Take.Index < 0 || data.Take.Index > (data.Take.Review?.Length ?? lesson.Steps.Length) ||
            data.Take.Review is { Length: 0 } || data.Take.Review?.Any(i => i < 0 || i >= lesson.Steps.Length) == true)
            data.Take = new();
        return data;
    }
}

public sealed class ProfileStore(string folder)
{
    public PresetLibrary Presets { get; } = new(Path.Combine(folder, "gateway-presets.json"));
    public string GatewayStateFile { get; } = Path.Combine(folder, "gateway.state");
    readonly string file = Path.Combine(folder, "practice.json");
    public Profile Load()
    {
        foreach (var path in new[] { file, file + ".bak" })
        {
            if (!File.Exists(path)) continue;
            try
            {
                var p = JsonSerializer.Deserialize<Profile>(File.ReadAllText(path));
                if (p is { FretCounts: not null, Seeds: not null, Audio: not null, History: not null, Key: >= 0 and < 12 } &&
                    p.History.Values.All(r => r?.Take is { Misses: not null, Reveals: not null, Late: not null }))
                {
                    if (!Enum.IsDefined(p.Theme)) p.Theme = ThemeChoice.System;
                    p.UpgradeFoundations();
                    return p;
                }
            }
            catch (JsonException) { }
        }
        return new() { CourseVersion = 1 };
    }

    public void Save(Profile p)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(p));
        if (File.Exists(file)) File.Replace(file + ".tmp", file, file + ".bak");
        else File.Move(file + ".tmp", file);
    }
}
