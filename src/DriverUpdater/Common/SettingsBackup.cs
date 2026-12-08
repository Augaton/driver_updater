using System.Text.Json;

namespace DriverUpdater.Common;

/// <summary>
/// The choices that make sense on another PC, as a small file: language, NVIDIA driver kind, the
/// weekly check's options and the maker drivers hidden. Not what only holds for this PC (pins in
/// winget, last scan, drivers seen). A file from elsewhere is checked whole before any of it is used.
/// </summary>
public sealed record SettingsBackup(string Language, bool NvidiaStudio, bool WeeklyNvidia, bool WeeklySoftware, IReadOnlyList<string> CatalogHidden)
{
    const int Format = 1, MaxHidden = 2000;

    public string ToJson() => JsonSerializer.Serialize(new Dictionary<string, object>
    {
        ["format"] = Format,
        ["language"] = Language,
        ["nvidiaStudio"] = NvidiaStudio,
        ["weeklyNvidia"] = WeeklyNvidia,
        ["weeklySoftware"] = WeeklySoftware,
        ["catalogHidden"] = CatalogHidden,
    }, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Null when the file is not one of ours or holds anything unexpected: all or nothing.</summary>
    public static SettingsBackup? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.Number || format.GetInt32() != Format) return null;
            if (Text(root, "language") is not string language || language is not ("auto" or "fr" or "en")
                || Flag(root, "nvidiaStudio") is not bool studio
                || Flag(root, "weeklyNvidia") is not bool weeklyNvidia
                || Flag(root, "weeklySoftware") is not bool weeklySoftware
                || !root.TryGetProperty("catalogHidden", out var list) || list.ValueKind != JsonValueKind.Array
                || list.GetArrayLength() > MaxHidden) return null;
            var hidden = new List<string>();
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String || !Guid.TryParse(item.GetString(), out var id)) return null;
                hidden.Add(id.ToString());
            }
            return new SettingsBackup(language, studio, weeklyNvidia, weeklySoftware, hidden);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static bool? Flag(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
}
