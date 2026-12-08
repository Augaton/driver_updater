using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DriverUpdater.Drivers;

/// <summary>
/// NVIDIA driver versions to avoid, kept in data/known-issues.json of this repository so a new
/// one can be added without a release. It can only make the app more careful: a version listed
/// there is flagged and no longer offered, never the other way round, and nothing in it is a
/// download address. Anything that does not look exactly right is ignored as a whole, and the
/// built-in list (<see cref="NvidiaModel.KnownIssue(string?)"/>) always applies.
/// </summary>
public static partial class KnownIssues
{
    const string Url = "https://raw.githubusercontent.com/Augaton/driver_updater/main/data/known-issues.json";
    const int MaxBytes = 64 * 1024, MaxEntries = 100, MaxText = 160;

    static IReadOnlyDictionary<string, (string Fr, string En)> remote = new Dictionary<string, (string, string)>();
    static bool loaded;
    static Task? loading;
    static DateTime failedAt = DateTime.MinValue;
    static readonly object gate = new();
    static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    /// <summary>The reason a version is flagged in the downloaded list, in the app's language; null if it is not there.</summary>
    public static string? Reason(string version) =>
        remote.TryGetValue(version, out var text) ? (L.Language == "en" ? text.En : text.Fr) : null;

    /// <summary>
    /// Downloads the list once per run; a failure (offline, GitHub down, a bad file) leaves the
    /// built-in list alone, and the next call tries again. Never throws, never holds up an analysis for long.
    /// </summary>
    public static Task LoadAsync()
    {
        lock (gate)
        {
            if (loaded) return Task.CompletedTask;
            if (loading is { IsCompleted: false }) return loading; // one download for every caller at once
            // Offline or GitHub out of reach: not waited for again at every analysis.
            if (DateTime.UtcNow - failedAt < RetryAfter) return Task.CompletedTask;
            return loading = Download();
        }
    }

    static async Task Download()
    {
        if (await Fetch().ConfigureAwait(false)) loaded = true;
        else failedAt = DateTime.UtcNow;
    }

    static async Task<bool> Fetch()
    {
        try
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, CheckCertificateRevocationList = true }; // the address is fixed: no redirect elsewhere
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = MaxBytes };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("DriverUpdater"); // no version, nothing about this PC
            if (Parse(await http.GetStringAsync(Url).ConfigureAwait(false)) is not { } list) return false;
            remote = list;
            return true;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// The list in the file, or null if any part of it is off: not an object, too many entries,
    /// a version that is not NVIDIA's "621.24", an empty or overlong or control-character text.
    /// </summary>
    public static Dictionary<string, (string Fr, string En)>? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement is not { ValueKind: JsonValueKind.Object } root
                || !root.TryGetProperty("nvidia", out var entries) || entries.ValueKind != JsonValueKind.Array
                || entries.GetArrayLength() > MaxEntries)
                return null;
            var list = new Dictionary<string, (string, string)>();
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object
                    || Text(entry, "version") is not { } version || !Version().IsMatch(version)
                    || Text(entry, "fr") is not { } fr || Text(entry, "en") is not { } en
                    || !list.TryAdd(version, (fr, en)))
                    return null;
            }
            return list;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // TryGetProperty throws on a non-object, and GetString on a non-string: both are checked first.
    static string? Text(JsonElement entry, string name) =>
        entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 and <= MaxText } text && !text.Any(char.IsControl) ? text : null;

    [GeneratedRegex(@"^\d{3}\.\d{2}$")]
    private static partial Regex Version();
}
