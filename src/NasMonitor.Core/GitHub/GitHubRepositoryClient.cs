using System.Text.Json.Serialization;

namespace NasMonitor.GitHub;

public sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("url")] string ApiUrl);

public sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string TagName,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("body")] string? Body,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("html_url")] string? PageUrl,
    [property: JsonPropertyName("published_at")] DateTimeOffset? PublishedAt,
    [property: JsonPropertyName("assets")] IReadOnlyList<GitHubAsset> Assets)
{
    public GitHubAsset? FindAsset(Func<string, bool> predicate) => Assets.FirstOrDefault(a => predicate(a.Name));
}

public enum GitHubFailure
{
    Network,
    Timeout,
    RateLimited,
    /// <summary>Dépôt introuvable.</summary>
    NotFound,
    BadResponse,
    Cancelled,
}

public sealed class GitHubException(GitHubFailure failure, string message, Exception? inner = null) : Exception(message, inner)
{
    public GitHubFailure Failure { get; } = failure;
}

/// <summary>Releases du dépôt public de NAS Monitor (recherche et téléchargement d'une mise à jour).</summary>
public sealed class GitHubRepositoryClient : GitHubHttpClient
{
    private const string Api = "https://api.github.com";

    private readonly string _repository;

    /// <param name="repository">"propriétaire/dépôt".</param>
    /// <param name="handler">Remplace la pile réseau dans les tests.</param>
    public GitHubRepositoryClient(string repository, string userAgent, HttpMessageHandler? handler = null, TimeSpan? timeout = null)
        : base(userAgent, handler, timeout)
    {
        _repository = repository;
    }

    public string ReleasesPageUrl => $"https://github.com/{_repository}/releases";

    /// <summary>Releases publiées (brouillons exclus), plus récentes d'abord, au plus <paramref name="count"/>.</summary>
    public async Task<IReadOnlyList<GitHubRelease>> GetReleasesAsync(int count = 30, CancellationToken cancellation = default)
    {
        var releases = await SendJsonAsync<List<GitHubRelease>>(HttpMethod.Get, $"{Api}/repos/{_repository}/releases?per_page={count}", cancellation)
            .ConfigureAwait(false);
        return releases.Where(r => !r.Draft).ToList();
    }

    /// <summary>Télécharge un fichier joint dans <paramref name="destination"/> (écrasé).</summary>
    public async Task DownloadAssetAsync(GitHubAsset asset, string destination, IProgress<double>? progress = null, CancellationToken cancellation = default)
    {
        using var response = await SendAsync(HttpMethod.Get, asset.ApiUrl, "application/octet-stream", cancellation, whole: false)
            .ConfigureAwait(false);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var total = response.Content.Headers.ContentLength ?? asset.Size;
        try
        {
            await using var source = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            await using var target = File.Create(destination);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellation).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellation).ConfigureAwait(false);
                done += read;
                if (total > 0)
                    progress?.Report((double)done / total);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new GitHubException(GitHubFailure.Network, $"Téléchargement de {asset.Name} interrompu : {ex.Message}", ex);
        }
    }

    /// <summary>Contenu texte d'un fichier joint (empreinte .sha256).</summary>
    public async Task<string> ReadAssetTextAsync(GitHubAsset asset, CancellationToken cancellation = default)
    {
        using var response = await SendAsync(HttpMethod.Get, asset.ApiUrl, "application/octet-stream", cancellation).ConfigureAwait(false);
        return await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
    }
}
