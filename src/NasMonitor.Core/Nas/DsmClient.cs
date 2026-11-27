using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NasMonitor.Nas;

/// <summary>Accès à l'interface web DSM du NAS.</summary>
public sealed record DsmConnection(string Host, int Port, bool Https, string User, string Password, string DeviceId)
{
    public bool IsComplete => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(User) && !string.IsNullOrEmpty(Password);

    public string BaseUrl => $"{(Https ? "https" : "http")}://{Host.Trim()}:{Port.ToString(CultureInfo.InvariantCulture)}/webapi";
}

/// <summary>Session DSM ouverte. <see cref="DeviceId"/> : jeton d'appareil de confiance rendu par le NAS, à mémoriser.</summary>
public sealed record DsmSession(string Sid, string SynoToken, string? DeviceId);

public class DsmException(string message) : Exception(message);

/// <summary>Le NAS demande un code de double authentification.</summary>
public sealed class DsmOtpRequiredException() : DsmException(L.T("A two-factor authentication code is required."));

/// <summary>Extinction refusée par DSM parce qu'une machine virtuelle tourne.</summary>
public sealed class DsmVmRunningException() : DsmException(
    L.T("The NAS refused to shut down because one or more virtual machines are running in Virtual Machine Manager. Stop them, then try again."));

/// <summary>Opérations DSM du moniteur.</summary>
public interface IDsmClient
{
    Task<DsmSession> LoginAsync(DsmConnection connection, string? otpCode = null);
    Task ShutdownAsync(DsmConnection connection, DsmSession session);
    Task<IReadOnlyList<string>> VolumeUsageAsync(DsmConnection connection, DsmSession session);
}

/// <summary>
/// Client de l'API web de DSM (Synology). Le certificat du NAS n'est pas vérifié : un NAS domestique présente en
/// général un certificat auto-signé, le trafic reste chiffré.
/// </summary>
public sealed class DsmClient : IDsmClient, IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    /// <summary>Codes de connexion qui demandent un code de double authentification.</summary>
    private static readonly int[] OtpCodes = [403, 404, 406];

    private readonly HttpClient _http;

    public DsmClient()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        };
        _http = new HttpClient(handler) { Timeout = Timeout };
    }

    public void Dispose() => _http.Dispose();

    public async Task<DsmSession> LoginAsync(DsmConnection connection, string? otpCode = null)
    {
        if (!connection.IsComplete)
            throw new DsmException(L.T("NAS address, DSM user or password missing in the settings."));
        var parameters = new Dictionary<string, string>
        {
            ["api"] = "SYNO.API.Auth",
            ["version"] = "7",
            ["method"] = "login",
            ["account"] = connection.User,
            ["passwd"] = connection.Password,
            ["session"] = "NASMonitor",
            ["format"] = "sid",
            ["enable_device_token"] = "yes",
            ["enable_syno_token"] = "yes",
        };
        if (!string.IsNullOrEmpty(connection.DeviceId))
            parameters["device_id"] = connection.DeviceId;
        if (!string.IsNullOrEmpty(otpCode))
            parameters["otp_code"] = otpCode;
        var response = await GetAsync(connection, "auth.cgi", parameters, null, L.T("Cannot reach the NAS (DSM):\n{0}"));
        return ParseLogin(response);
    }

    public async Task ShutdownAsync(DsmConnection connection, DsmSession session)
    {
        var parameters = SessionParameters("SYNO.Core.System", "shutdown", session);
        if (session.SynoToken.Length > 0)
            parameters["SynoToken"] = session.SynoToken;
        var response = await GetAsync(connection, "entry.cgi", parameters, session, L.T("Error while sending the shutdown command:\n{0}"));
        CheckShutdown(response);
    }

    public async Task<IReadOnlyList<string>> VolumeUsageAsync(DsmConnection connection, DsmSession session)
    {
        // Plusieurs variantes : le nom de l'API qui donne l'occupation change selon la version de DSM.
        (string Api, string Method, string? Key, string? Value)[] attempts =
        [
            ("SYNO.Core.Storage.Volume", "list", null, null),
            ("SYNO.Storage.CGI.Storage", "load_info", null, null),
            ("SYNO.Storage.CGI.Storage", "load_info", "query", "volume"),
            ("SYNO.Storage.CGI.Storage", "load_info", "type", "volume"),
        ];
        foreach (var (api, method, key, value) in attempts)
        {
            var parameters = SessionParameters(api, method, session);
            if (key is not null)
                parameters[key] = value!;
            JsonNode? response;
            try
            {
                response = await GetAsync(connection, "entry.cgi", parameters, session, "{0}");
            }
            catch (DsmException exc)
            {
                Log.Info($"Lecture des volumes ({api}.{method}) impossible : {exc.Message}");
                continue;
            }
            if (response?["success"]?.GetValue<bool>() != true)
            {
                Log.Info($"Lecture des volumes ({api}.{method}) refusée : {response?.ToJsonString()}");
                continue;
            }
            var usage = ExtractVolumeUsage(response["data"] ?? response);
            if (usage.Count > 0)
                return usage;
        }
        throw new DsmException(L.T("Cannot read the disk usage from DSM."));
    }

    private static Dictionary<string, string> SessionParameters(string api, string method, DsmSession session) => new()
    {
        ["api"] = api,
        ["version"] = "1",
        ["method"] = method,
        ["_sid"] = session.Sid,
    };

    private async Task<JsonNode?> GetAsync(DsmConnection connection, string cgi, Dictionary<string, string> parameters,
                                           DsmSession? session, string failure)
    {
        var query = string.Join("&", parameters.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{connection.BaseUrl}/{cgi}?{query}");
        if (session is { SynoToken.Length: > 0 })
            request.Headers.Add("X-SYNO-TOKEN", session.SynoToken);
        try
        {
            using var response = await _http.SendAsync(request).ConfigureAwait(false);
            return JsonNode.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        }
        catch (Exception exc) when (exc is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            Log.Warning($"Requête DSM {cgi} ({parameters["api"]}.{parameters["method"]}) en échec", exc);
            throw new DsmException(string.Format(CultureInfo.CurrentCulture, failure, exc.GetBaseException().Message));
        }
    }

    /// <summary>Session de la réponse de connexion, ou exception selon le code d'erreur DSM.</summary>
    public static DsmSession ParseLogin(JsonNode? response)
    {
        if (response?["success"]?.GetValue<bool>() != true)
        {
            var code = ErrorCode(response);
            if (code is { } otp && OtpCodes.Contains(otp))
                throw new DsmOtpRequiredException();
            Log.Warning($"Connexion DSM refusée, code {code?.ToString(CultureInfo.InvariantCulture) ?? "?"}");
            throw new DsmException(L.T("DSM sign-in failed (code {0}): {1}", code?.ToString(CultureInfo.InvariantCulture) ?? "?", LoginError(code)));
        }
        var data = response["data"];
        var sid = data?["sid"]?.GetValue<string>() ?? throw new DsmException(L.T("DSM sign-in failed (code {0}): {1}", "sid", LoginError(null)));
        var deviceId = Text(data?["did"]) ?? Text(data?["device_id"]);
        Log.Info($"Connexion DSM réussie (jeton de session {(Text(data?["synotoken"]) is null ? "absent" : "présent")}, " +
                 $"jeton d'appareil {(deviceId is null ? "absent" : "présent")})");
        return new DsmSession(sid, Text(data?["synotoken"]) ?? string.Empty, deviceId);
    }

    /// <summary>Message d'un code d'erreur de connexion DSM.</summary>
    public static string LoginError(int? code) => code switch
    {
        400 => L.T("Wrong user name or password."),
        401 => L.T("This account is disabled."),
        402 => L.T("This account does not have the required permission."),
        407 => L.T("This computer's IP address is blocked by the NAS (too many attempts?)."),
        408 => L.T("The password of this account has expired, change it on the NAS."),
        409 => L.T("The NAS requires a password change for this account."),
        410 => L.T("This account is locked (too many failed sign-in attempts)."),
        _ => L.T("Unknown error."),
    };

    /// <summary>Rien si l'extinction est acceptée, sinon exception (machine virtuelle en marche ou refus).</summary>
    public static void CheckShutdown(JsonNode? response)
    {
        if (response?["success"]?.GetValue<bool>() == true)
            return;
        Log.Warning($"Extinction refusée par DSM : {response?.ToJsonString()}");
        if (response?["error"]?["errors"]?["runningTasks"] is JsonArray tasks
            && tasks.Any(t => t?.ToJsonString().Contains("vm_running", StringComparison.Ordinal) == true))
            throw new DsmVmRunningException();
        throw new DsmException(L.T("The NAS refused the shutdown command. Details are in the log."));
    }

    /// <summary>
    /// Occupation en pourcentage, trouvée en parcourant toute la réponse : chaque objet sans nom qui porte une taille
    /// totale et une taille occupée (récapitulatif du stockage), comme la version d'origine. Doublons et 100 % écartés.
    /// </summary>
    public static IReadOnlyList<string> ExtractVolumeUsage(JsonNode? data)
    {
        var usages = new List<string>();
        Walk(data);
        return usages;

        void Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject obj:
                    if (Usage(obj) is { } usage && !usages.Contains(usage))
                        usages.Add(usage);
                    foreach (var child in obj)
                        Walk(child.Value);
                    break;
                case JsonArray array:
                    foreach (var child in array)
                        Walk(child);
                    break;
            }
        }
    }

    private static readonly string[] NameKeys = ["display_name", "name", "volume_id", "id", "volume_path", "path"];
    private static readonly string[] TotalKeys = ["total_size", "total", "size_total", "vol_size_total", "capacity", "total_byte"];
    private static readonly string[] UsedKeys = ["used_size", "used", "size_used", "vol_size_used", "used_byte"];

    private static string? Usage(JsonObject volume)
    {
        long? total = null, used = null;
        if (volume["size"] is JsonObject size)
        {
            total = Number(size["total"]) is > 0 and var t ? t : Number(size["total_size"]);
            used = Number(size["used"]) is > 0 and var u ? u : Number(size["used_size"]);
        }
        total ??= TotalKeys.Select(k => Number(volume[k])).FirstOrDefault(v => v is > 0);
        used ??= UsedKeys.Select(k => Number(volume[k])).FirstOrDefault(v => v is not null);
        if (total is not > 0 || used is null)
            return null;
        if (NameKeys.Any(k => !string.IsNullOrEmpty(Text(volume[k]))))
            return null;
        var percent = (int)Math.Clamp(Math.Round(used.Value * 100.0 / total.Value, MidpointRounding.ToEven), 0, 100);
        return percent >= 100 ? null : $"{percent}%";
    }

    private static int? ErrorCode(JsonNode? response) => Number(response?["error"]?["code"]) is { } code ? (int)code : null;

    /// <summary>Nombre donné en nombre ou en texte, null sinon.</summary>
    private static long? Number(JsonNode? node)
    {
        if (node is not JsonValue value)
            return null;
        if (value.TryGetValue<long>(out var number))
            return number;
        if (value.TryGetValue<double>(out var real))
            return (long)real;
        return value.TryGetValue<string>(out var text) && long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed : null;
    }

    /// <summary>Valeur non vide en texte (nombre compris), null sinon.</summary>
    private static string? Text(JsonNode? node) => node switch
    {
        JsonValue value when value.TryGetValue<string>(out var text) => string.IsNullOrEmpty(text) ? null : text,
        JsonValue value => value.ToJsonString(),
        _ => null,
    };
}
