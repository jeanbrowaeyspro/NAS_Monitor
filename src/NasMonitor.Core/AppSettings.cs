using System.Text.Json;
using System.Text.Json.Serialization;
using NasMonitor.Nas;

namespace NasMonitor;

/// <summary>
/// Réglages mémorisés dans <c>%APPDATA%\NAS_Monitor\settings.json</c> (clés en snake_case). Le mot de passe DSM et le
/// jeton d'appareil de confiance sont chiffrés par DPAPI.
/// </summary>
public sealed class AppSettings
{
    public const int DefaultPort = 5001;
    public const int DefaultInterval = 15;
    public const int MinimumInterval = 5;

    /// <summary>Adresse IP (ou nom) du NAS.</summary>
    public string NasIp { get; set; } = string.Empty;
    /// <summary>Adresse MAC du NAS (AA:BB:CC:DD:EE:FF), pour le réveil par le réseau.</summary>
    public string NasMac { get; set; } = string.Empty;
    public int DsmPort { get; set; } = DefaultPort;
    public bool DsmUseHttps { get; set; } = true;
    public string DsmUser { get; set; } = string.Empty;
    /// <summary>Mot de passe DSM chiffré (DPAPI, base 64).</summary>
    public string DsmPasswordProtected { get; set; } = string.Empty;
    /// <summary>Jeton d'appareil de confiance rendu par DSM après un code de double authentification, chiffré.</summary>
    public string DsmDeviceIdProtected { get; set; } = string.Empty;
    /// <summary>Intervalle entre deux vérifications (s), 5 au moins.</summary>
    public int PingInterval { get; set; } = DefaultInterval;

    /// <summary>Entrée dans HKCU\...\Run.</summary>
    public bool RunAtStartup { get; set; }
    public bool DesktopShortcut { get; set; }
    public bool StartMenuShortcut { get; set; } = true;
    /// <summary>Thème : <c>system</c> (celui de Windows), <c>light</c> ou <c>dark</c>.</summary>
    public string Theme { get; set; } = L.System;
    /// <summary>Langue : <c>system</c> (celle de Windows), <c>fr</c> ou <c>en</c>.</summary>
    public string Language { get; set; } = L.System;

    /// <summary>Versions d'essai de NAS Monitor proposées.</summary>
    public bool IncludePrereleases { get; set; }
    /// <summary>Version de NAS Monitor ignorée : plus proposée automatiquement.</summary>
    public string? SkippedVersion { get; set; }
    /// <summary>Dernière recherche de mise à jour (au plus une par heure).</summary>
    public DateTimeOffset? LastUpdateCheck { get; set; }
    /// <summary>Dernière version lancée : nouveautés proposées après une mise à jour.</summary>
    public string? LastSeenVersion { get; set; }
    /// <summary>Configuration de la version Python (nas_config.enc) déjà reprise : plus jamais relue.</summary>
    public bool LegacyImported { get; set; }

    [JsonIgnore]
    public string DsmPassword
    {
        get => Secret.Unprotect(DsmPasswordProtected);
        set => DsmPasswordProtected = Secret.Protect(value);
    }

    [JsonIgnore]
    public string DsmDeviceId
    {
        get => Secret.Unprotect(DsmDeviceIdProtected);
        set => DsmDeviceIdProtected = Secret.Protect(value);
    }

    /// <summary>Connexion DSM tirée des réglages.</summary>
    [JsonIgnore]
    public DsmConnection Connection => new(NasIp, DsmPort, DsmUseHttps, DsmUser, DsmPassword, DsmDeviceId);

    /// <summary>Intervalle effectif, jamais sous le minimum.</summary>
    [JsonIgnore]
    public TimeSpan Interval => TimeSpan.FromSeconds(Math.Max(MinimumInterval, PingInterval));

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
    };

    /// <summary>Réglages du fichier, valeurs par défaut s'il manque ou est illisible.</summary>
    public static AppSettings Load(string path)
    {
        if (!File.Exists(path))
            return new AppSettings();
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) ?? new AppSettings();
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or JsonException)
        {
            Log.Error("Réglages illisibles, valeurs par défaut", exc);
            return new AppSettings();
        }
    }

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Écriture atomique : pas de fichier tronqué si l'application est fermée pendant l'écriture.</summary>
    public void Save(string path) => AtomicFile.WriteAllText(path, ToJson());
}
