using System.IO;
using System.Text.Json;

namespace Fretline;

public sealed record GatewayPreset(string Name, double VolumeDb, byte[] State)
{
    public override string ToString() => $"{Name}   ·   {VolumeDb:0} dB";
}

// Keep snapshots separate from the profile, which is written after every pluck.
public sealed class PresetLibrary(string file)
{
    public const int MaxName = 48;
    public GatewayPreset[] Read()
    {
        if (!File.Exists(file)) return [];
        var items = JsonSerializer.Deserialize<GatewayPreset[]>(File.ReadAllBytes(file));
        if (items == null || items.Any(p => p == null || string.IsNullOrWhiteSpace(p.Name) ||
                p.Name.Length > MaxName || p.State is not { Length: > 0 } || p.VolumeDb is < -60 or > 0)
            || items.DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Count() != items.Length)
            throw new InvalidDataException("The Gateway preset library is invalid.");
        return items;
    }

    public void Save(GatewayPreset preset, bool replace)
    {
        if (string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length > MaxName ||
            preset.State.Length == 0 || !double.IsFinite(preset.VolumeDb) || preset.VolumeDb is < -60 or > 0)
            throw new ArgumentException("Enter a name and choose a valid Gateway sound.");
        var items = Read().ToList();
        int index = items.FindIndex(p => string.Equals(p.Name, preset.Name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) items.Add(preset);
        else if (replace) items[index] = preset;
        else throw new InvalidOperationException("A preset with that name already exists.");
        Write(items);
    }

    public void Remove(string name) => Write(Read().Where(p => p.Name != name));

    void Write(IEnumerable<GatewayPreset> items) => WriteFile(file,
        JsonSerializer.SerializeToUtf8Bytes(items.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray()));

    public static void WriteFile(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path + ".tmp", bytes);
        File.Move(path + ".tmp", path, true);
    }
}
