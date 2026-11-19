using System.Text.Json;
using System.Text.RegularExpressions;

namespace Phonexis.Tests;

/// <summary>Things a release must agree on: one version everywhere, every text in every language.</summary>
public class ReleaseConsistencyTests
{
    private static string RepoFile(params string[] parts) =>
        Path.Combine(new[] { AppContext.BaseDirectory, "..", "..", "..", "..", ".." }.Concat(parts).ToArray());

    private static string Grab(string file, string pattern) =>
        Regex.Match(File.ReadAllText(file), pattern).Groups[1].Value;

    [Fact]
    public void App_project_core_and_installer_carry_the_same_version()
    {
        // The update check compares AppInfo.Version with GitHub: a stale constant would announce
        // an update to people who already have it.
        var app = Phonexis.AppInfo.Version;
        Assert.Equal(app, Grab(RepoFile("src", "Phonexis", "Phonexis.csproj"), @"<Version>([^<]+)</Version>"));
        Assert.Equal(app, Grab(RepoFile("src", "Phonexis.Core", "Phonexis.Core.csproj"), @"<Version>([^<]+)</Version>"));
        Assert.Equal(app, Grab(RepoFile("build", "installer", "Phonexis.iss"), @"#define AppVersion ""([^""]+)"""));
    }

    [Fact]
    public void Every_language_has_every_text()
    {
        HashSet<string> Keys(string lang) => JsonDocument.Parse(File.ReadAllText(RepoFile("src", "Phonexis", "Resources", "i18n", lang + ".json")))
            .RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();

        var en = Keys("en");
        foreach (var lang in new[] { "it", "de", "fr", "es" })
        {
            var missing = en.Except(Keys(lang)).ToList();
            Assert.True(missing.Count == 0, $"{lang}.json is missing: {string.Join(", ", missing)}");
        }
    }
}
