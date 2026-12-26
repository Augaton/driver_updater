using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DriverUpdater.Common;

/// <summary>
/// The app's texts in the user's language. French is the source: each text is its own key, and
/// English comes from Localization/en.json (embedded). A text missing there stays in French
/// rather than disappearing; a test checks that none is missing.
/// </summary>
public static partial class L
{
    static Dictionary<string, string>? english;

    /// <summary>"fr" or "en": what the texts are shown in.</summary>
    public static string Language { get; private set; } = "fr";

    /// <summary>Chosen once, at start-up, before any text is read.</summary>
    public static void Use(string language)
    {
        Language = language == "en" ? "en" : "fr";
        english = Language == "en" ? Load() : null;
    }

    /// <summary>"auto" follows Windows: French for a French Windows, English for any other.</summary>
    public static string Resolve(string setting, CultureInfo windows) =>
        setting is "fr" or "en" ? setting : windows.TwoLetterISOLanguageName == "fr" ? "fr" : "en";

    public static string T(string french) =>
        english is null ? Unbreakable(french) : english.TryGetValue(french, out var text) ? text : french;

    /// <summary>
    /// A text with values in it, formatted after translation. "(s)" follows the count: "{0} pilote(s) installé(s)"
    /// gives "1 pilote installé" or "3 pilotes installés".
    /// </summary>
    public static string F(string french, params object?[] values) =>
        string.Format(CultureInfo.CurrentCulture, Agree(T(french), values), values);

    // French puts a space inside « » and before : ; ? ! %. A line must not break there and leave « at its end.
    static string Unbreakable(string french) => french
        .Replace("« ", "«\u00A0").Replace(" »", "\u00A0»").Replace(" :", "\u00A0:").Replace(" ;", "\u00A0;")
        .Replace(" ?", "\u00A0?").Replace(" !", "\u00A0!").Replace(" %", "\u00A0%");

    // The count an ending agrees with is the nearest one before it, except a total ("{0} pilote(s) sur {1}
    // installé(s)" counts {0}); without any before it, the first count given.
    static string Agree(string text, object?[] values)
    {
        if (!text.Contains('(')) return text;
        var counts = Slot().Matches(text)
            .Select(m => (m.Index, IsTotal: m.Groups["total"].Success, Count: Count(values.ElementAtOrDefault(int.Parse(m.Groups["slot"].ValueSpan, CultureInfo.InvariantCulture)))))
            .Where(c => c.Count is not null)
            .ToList();
        return Ending().Replace(text, m =>
        {
            var before = counts.Where(c => c.Index < m.Index).ToList();
            var count = (before.Any(c => !c.IsTotal) ? before.Last(c => !c.IsTotal) : before.LastOrDefault()).Count
                        ?? values.Select(Count).FirstOrDefault(c => c is not null);
            // Zero is singular in French, plural in English.
            return count is null ? m.Value : count == 1 || count == 0 && english is null ? "" : m.Groups[1].Value;
        });

        static long? Count(object? value) => value switch { int i => i, long l => l, _ => null };
    }

    [GeneratedRegex(@"(?<total>\b(?:sur|of) )?\{(?<slot>\d+)[^}]*\}")]
    private static partial Regex Slot();

    [GeneratedRegex(@"(?<=\p{L})\((s|x|en)\)")]
    private static partial Regex Ending();

    /// <summary>Whether this text has an English translation (for the XAML texts, translated as they appear).</summary>
    public static bool TryTranslate(string french, out string text)
    {
        text = french;
        return english is not null && english.TryGetValue(french, out text!);
    }

    static Dictionary<string, string> Load()
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream("DriverUpdater.Localization.en.json");
        return stream is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? [];
    }
}
