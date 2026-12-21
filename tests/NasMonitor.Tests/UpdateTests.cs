using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NasMonitor.GitHub;
using NasMonitor.Updates;
using NasMonitor.ViewModels;

namespace NasMonitor.Tests;

/// <summary>Numéros Majeur.Mineur.Essai et choix de la mise à jour proposée, dans toutes les combinaisons.</summary>
public class UpdateTests
{
    private static GitHubRelease Release(string tag, bool prerelease = false, bool assets = true, bool draft = false) =>
        new(tag, tag, $"Notes {tag}", draft, prerelease, null, null,
            assets
                ? [new GitHubAsset(UpdateService.LauncherAsset, 10, "a"), new GitHubAsset(UpdateService.ChecksumAsset, 64, "b")]
                : []);

    private static string? Proposed(string current, bool tests, params GitHubRelease[] releases) =>
        UpdateService.SelectUpdate(releases, SemVersion.Parse(current), tests)?.Version.ToString();

    [Theory]
    [InlineData("v1.1", "1.1.0")]
    [InlineData("1.1", "1.1.0")]
    [InlineData("V2.3.4", "2.3.4")]
    [InlineData("1.2.3+build", "1.2.3")]
    [InlineData("1.2.3-rc.1", "1.2.3-rc.1")]
    public void Les_numeros_s_ecrivent_avec_ou_sans_v_et_troisieme_indice(string text, string expected)
    {
        Assert.Equal(expected, SemVersion.Parse(text).ToString());
        Assert.Equal(SemVersion.Parse(expected), SemVersion.Parse(text));
    }

    [Theory]
    [InlineData("1.0.4", "1.1")]
    [InlineData("1.1.0-pre", "1.1")]
    [InlineData("1.1-pre", "1.1.0")]
    [InlineData("1.1", "1.1.1")]
    [InlineData("1.9.9", "2.0")]
    [InlineData("1.2", "1.10")]
    [InlineData("1.1.2", "1.1.10")]
    [InlineData("1.1.0-rc.2", "1.1.0-rc.10")]
    public void L_ordre_des_versions_est_respecte(string lower, string higher)
    {
        Assert.True(SemVersion.Parse(lower) < SemVersion.Parse(higher));
        Assert.True(SemVersion.Parse(higher) > SemVersion.Parse(lower));
    }

    [Theory]
    [InlineData("1.1", false)]
    [InlineData("1.1.0", false)]
    [InlineData("1.1.3", true)]
    [InlineData("1.1.0-pre", true)]
    public void Un_essai_a_un_troisieme_indice_non_nul_ou_une_preversion(string text, bool test) =>
        Assert.Equal(test, SemVersion.Parse(text).IsTestVersion);

    [Theory]
    [InlineData("")]
    [InlineData("v")]
    [InlineData("1.x")]
    [InlineData("essai")]
    public void Un_numero_illisible_est_refuse(string text) => Assert.False(SemVersion.TryParse(text, out _));

    [Fact]
    public void Depuis_une_livraison_seule_la_livraison_suivante_est_proposee_sans_les_essais()
    {
        var releases = new[] { Release("v1.1.3", prerelease: true), Release("v1.1"), Release("v1.2.1", prerelease: true) };
        Assert.Equal("1.1.0", Proposed("1.0.0", false, releases));
        Assert.Null(Proposed("1.1.0", false, releases));
    }

    [Fact]
    public void Depuis_une_livraison_les_essais_sont_proposes_s_ils_sont_actives()
    {
        var releases = new[] { Release("v1.1"), Release("v1.1.2", prerelease: true) };
        Assert.Equal("1.1.2", Proposed("1.1.0", true, releases));
        Assert.Equal("1.1.2", Proposed("1.0.0", true, releases));
    }

    [Fact]
    public void Un_essai_non_marque_preversion_reste_un_essai()
    {
        Assert.Null(Proposed("1.0.0", false, Release("v1.0.4")));
        Assert.Equal("1.0.4", Proposed("1.0.0", true, Release("v1.0.4")));
    }

    [Fact]
    public void Depuis_un_essai_seule_la_case_decide_des_essais_proposes()
    {
        Assert.Null(Proposed("1.0.4", false, Release("v1.0.5", true)));
        Assert.Equal("1.1.0", Proposed("1.0.4", false, Release("v1.0.5", true), Release("v1.1"), Release("v1.1.1", true)));
        Assert.Equal("1.0.5", Proposed("1.0.4", true, Release("v1.0.3", true), Release("v1.0.5", true)));
        Assert.Equal("1.1.1", Proposed("1.0.4", true, Release("v1.1"), Release("v1.1.1", true)));
        Assert.Null(Proposed("1.0.4", true, Release("v1.0.4", true), Release("v1.0.2", true)));
    }

    [Fact]
    public void Une_preversion_de_la_version_installee_n_est_pas_proposee() =>
        Assert.Null(Proposed("1.1.0", true, Release("v1.1.0-pre", true)));

    [Fact]
    public void Une_release_sans_actifs_ou_brouillon_est_ignoree()
    {
        Assert.Equal("1.1.0", Proposed("1.0.0", false, Release("v1.1"), Release("v1.3", draft: true), Release("pas-un-numero")));
        Assert.Null(Proposed("1.0.0", false, Release("v1.2", assets: false)));
    }

    [Fact]
    public void Seule_la_derniere_version_en_ligne_est_consideree()
    {
        Assert.Null(Proposed("1.0.0", false, Release("v1.1"), Release("v1.2", assets: false)));
        Assert.Equal("1.10.0", Proposed("1.2.0", false, Release("v1.10"), Release("v1.9")));
    }

    [Fact]
    public async Task Une_version_ignoree_n_est_proposee_qu_a_la_recherche_manuelle()
    {
        var json = JsonSerializer.Serialize(new[] { Release("v1.1") });
        using var client = new GitHubRepositoryClient(UpdateService.Repository, "Tests", new JsonHandler(json));
        var service = new UpdateService(client);
        var current = SemVersion.Parse("1.0");

        Assert.Null(await service.CheckAsync(current, false, "1.1.0", manual: false));
        Assert.Equal("1.1.0", (await service.CheckAsync(current, false, "1.1.0", manual: true))?.Version.ToString());
        Assert.Equal("1.1.0", (await service.CheckAsync(current, false, "1.0.9", manual: false))?.Version.ToString());
    }

    [Theory]
    [InlineData("ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789  NAS_Monitor.exe")]
    [InlineData("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789\n")]
    public void L_empreinte_se_lit_au_format_sha256sum(string text) =>
        Assert.Equal("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789", UpdateService.ParseChecksum(text));

    [Fact]
    public void Une_empreinte_tronquee_est_refusee() => Assert.Null(UpdateService.ParseChecksum("abcdef"));

    [Fact]
    public void Aucun_workflow_ne_publie_sur_etiquette()
    {
        var workflows = Path.Combine(Fixtures.RepositoryRoot(), ".github", "workflows");
        var files = Directory.Exists(workflows) ? Directory.GetFiles(workflows, "*.yml") : [];
        Assert.All(files, f => Assert.DoesNotMatch(@"(?m)^\s*tags\s*:", File.ReadAllText(f)));
    }

    [Fact]
    public void La_publication_se_fait_par_le_script_commun()
    {
        var root = Fixtures.RepositoryRoot();
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "publication.json")));
        Assert.Equal("Versions.props", json.RootElement.GetProperty("version").GetProperty("fichier").GetString());
        Assert.Equal("NasMonitorVersion", json.RootElement.GetProperty("version").GetProperty("xml").GetString());
        Assert.True(File.Exists(Path.Combine(root, "publier.cmd")));
    }

    [Fact]
    public void Le_journal_des_changements_a_une_rubrique_pour_la_version_du_produit()
    {
        var root = Fixtures.RepositoryRoot();
        var props = File.ReadAllText(Path.Combine(root, "Versions.props"));
        var version = SemVersion.Parse(Regex.Match(props, "<NasMonitorVersion>([^<]+)<").Groups[1].Value);
        var entries = Changelog.Parse(File.ReadAllText(Path.Combine(root, "CHANGELOG.md")));
        var entry = Assert.Single(entries, e => e.Version == version);
        Assert.NotEmpty(entry.Sections);
        Assert.Equal(version.ToString(), AppInfo.Version);
    }

    /// <summary>Réponse JSON fixe de l'API GitHub.</summary>
    private sealed class JsonHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }
}
