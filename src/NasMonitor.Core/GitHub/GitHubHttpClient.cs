using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace NasMonitor.GitHub;

/// <summary>
/// Base des clients GitHub : HTTPS, User-Agent NAS_Monitor/&lt;version&gt;, délai limite, erreurs classées en
/// <see cref="GitHubFailure"/>. Requêtes anonymes : le dépôt de l'outil est public.
/// </summary>
public abstract class GitHubHttpClient : IDisposable
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);

    protected static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly HttpClient _http;

    /// <param name="handler">Remplace la pile réseau dans les tests.</param>
    protected GitHubHttpClient(string userAgent, HttpMessageHandler? handler, TimeSpan? timeout)
    {
        _http = handler is null
            ? new HttpClient(new HttpClientHandler { DefaultProxyCredentials = CredentialCache.DefaultCredentials })
            : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = Timeout.InfiniteTimeSpan;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        RequestTimeout = timeout ?? DefaultTimeout;
    }

    public TimeSpan RequestTimeout { get; }

    public void Dispose()
    {
        _http.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Requête JSON, réponse lue et convertie en <typeparamref name="T"/>.</summary>
    protected async Task<T> SendJsonAsync<T>(HttpMethod method, string url, CancellationToken cancellation)
    {
        using var response = await SendAsync(method, url, "application/vnd.github+json", cancellation).ConfigureAwait(false);
        try
        {
            var stream = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellation).ConfigureAwait(false)
                ?? throw new JsonException("Réponse vide");
        }
        catch (JsonException ex)
        {
            throw new GitHubException(GitHubFailure.BadResponse, "Réponse illisible de GitHub", ex);
        }
    }

    /// <summary>
    /// Envoie une requête et renvoie la réponse si elle est un succès, sinon lève une <see cref="GitHubException"/>.
    /// <paramref name="whole"/> faux : délai non limité et réponse lue au fil de l'eau (téléchargement).
    /// </summary>
    protected async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string accept, CancellationToken cancellation,
        bool whole = true)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        if (whole)
            timeout.CancelAfter(RequestTimeout);

        using var request = new HttpRequestMessage(method, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(accept));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request,
                whole ? HttpCompletionOption.ResponseContentRead : HttpCompletionOption.ResponseHeadersRead,
                timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (cancellation.IsCancellationRequested)
        {
            throw new GitHubException(GitHubFailure.Cancelled, "Opération annulée", ex);
        }
        catch (OperationCanceledException ex)
        {
            throw new GitHubException(GitHubFailure.Timeout, $"GitHub ne répond pas (délai de {RequestTimeout.TotalSeconds:0} s dépassé)", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new GitHubException(GitHubFailure.Network, $"GitHub injoignable : {ex.Message}", ex);
        }

        if (response.IsSuccessStatusCode)
            return response;

        var status = (int)response.StatusCode;
        var rateLimited = response.Headers.TryGetValues("x-ratelimit-remaining", out var remaining) && remaining.FirstOrDefault() == "0";
        response.Dispose();
        throw status switch
        {
            403 or 429 when rateLimited || status == 429 => new GitHubException(GitHubFailure.RateLimited, $"GitHub limite le nombre de requêtes ({status})"),
            404 => new GitHubException(GitHubFailure.NotFound, "Dépôt GitHub introuvable (404)"),
            _ => new GitHubException(GitHubFailure.BadResponse, $"GitHub a répondu par une erreur ({status})"),
        };
    }
}
