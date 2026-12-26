using System.Text.RegularExpressions;
using DriverUpdater.Setup;
using Xunit;

// The installer's texts, as LocalizationTests does for the app's: each one translated, none left over, and
// the user addressed as "vous" everywhere, like in the app.
public sealed class SetupTextsTests
{
    static readonly Regex Literal = new(@"""((?:[^""\\\r\n]|\\.)*)""");
    static readonly Regex Informal = new(@"\b(tu|toi|te|ton|ta|tes)\b", RegexOptions.IgnoreCase);

    static string Source()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var setup = Path.Combine(dir.FullName, "src", "DriverUpdater.Setup");
            if (Directory.Exists(setup)) return setup;
        }
        throw new DirectoryNotFoundException("src/DriverUpdater.Setup not found above the test folder.");
    }

    /// <summary>
    /// Every literal in the first argument of a Texts.T or Texts.F call: the installer also picks one text of two
    /// inside the call (<c>Texts.T(remove ? "…" : "…")</c>).
    /// </summary>
    static HashSet<string> Shown()
    {
        var texts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var folder in new[] { "Ui", "Engine" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(Source(), folder), "*.cs"))
            {
                var code = File.ReadAllText(file);
                foreach (Match call in Regex.Matches(code, @"Texts\.[TF]\("))
                    for (int at = call.Index + call.Length, depth = 1; depth > 0; at++)
                        if (code[at] == '"')
                        {
                            var literal = Literal.Match(code, at);
                            texts.Add(Regex.Unescape(literal.Groups[1].Value));
                            at += literal.Length - 1;
                        }
                        else if (code[at] == ',' && depth == 1) break;
                        else depth += code[at] switch { '(' => 1, ')' => -1, _ => 0 };
            }
        return texts;
    }

    [Fact]
    public void Every_text_is_translated_and_none_is_left_over()
    {
        var shown = Shown();
        Assert.Contains("Désinstallation en cours", shown); // the second of two texts in one call is seen too
        Assert.Equal(shown.Order(StringComparer.Ordinal), Texts.Table.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_user_is_addressed_as_vous() =>
        Assert.DoesNotContain(Texts.Table.Keys, t => Informal.IsMatch(t));
}
