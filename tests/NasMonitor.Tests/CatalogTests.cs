using System.Text.RegularExpressions;

namespace NasMonitor.Tests;

/// <summary>Chaque texte de l'interface a sa traduction française, avec les mêmes valeurs à insérer.</summary>
public partial class CatalogTests
{
    [Fact]
    public void Chaque_texte_des_sources_est_traduit_sans_perdre_ses_valeurs()
    {
        var sources = Path.Combine(Fixtures.RepositoryRoot(), "src");
        var texts = Directory.EnumerateFiles(sources, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(file => Translated().Matches(File.ReadAllText(file)))
            .Select(match => Regex.Unescape(match.Groups[1].Value))
            .ToHashSet();

        Assert.NotEmpty(texts);
        Assert.Equal([], texts.Where(text => !FrenchCatalog.Texts.ContainsKey(text)).ToArray());
        foreach (var (english, french) in FrenchCatalog.Texts)
            Assert.Equal(Placeholders(english), Placeholders(french));
    }

    [Fact]
    public void La_langue_suit_le_choix_et_l_anglais_reste_la_cle()
    {
        try
        {
            L.Use(L.English);
            Assert.Equal("Settings", L.T("Settings"));
            L.Use(L.French);
            Assert.Equal("Paramètres", L.T("Settings"));
            Assert.Equal("Version 1.2", L.T("Version {0}", "1.2"));
        }
        finally
        {
            L.Use(L.French);
        }
    }

    private static string[] Placeholders(string text) =>
        Placeholder().Matches(text).Select(m => m.Value).Order().ToArray();

    [GeneratedRegex("""L\.T\(\s*"((?:[^"\\]|\\.)*)"(?=\s*[,)])""")]
    private static partial Regex Translated();

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();
}
