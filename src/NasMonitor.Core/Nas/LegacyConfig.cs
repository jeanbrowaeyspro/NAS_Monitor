using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NasMonitor.Nas;

/// <summary>
/// Configuration de la version Python (<c>nas_config.enc</c>, à côté de l'ancien exécutable) : jeton Fernet chiffré
/// par une clé dérivée d'un secret fixe (PBKDF2-SHA256). Lue une seule fois, au premier lancement, puis reprise dans
/// les réglages (mot de passe en DPAPI).
/// </summary>
public sealed class LegacyConfig
{
    public const string FileName = "nas_config.enc";
    /// <summary>Entrée Run de la version Python, retirée à l'import.</summary>
    public const string LegacyRunValue = "NASMonitor";

    private static readonly byte[] AppSecret = "NasMonitor-DS225plus-static-app-key-v1"u8.ToArray();
    private static readonly byte[] Salt = "nas-monitor-fixed-salt-2024"u8.ToArray();
    private const int Iterations = 200_000;

    [JsonPropertyName("nas_ip")] public string NasIp { get; set; } = string.Empty;
    [JsonPropertyName("nas_mac")] public string NasMac { get; set; } = string.Empty;
    [JsonPropertyName("dsm_port")] public JsonElement DsmPort { get; set; }
    [JsonPropertyName("dsm_use_https")] public bool DsmUseHttps { get; set; } = true;
    [JsonPropertyName("dsm_user")] public string DsmUser { get; set; } = string.Empty;
    [JsonPropertyName("dsm_password")] public string DsmPassword { get; set; } = string.Empty;
    [JsonPropertyName("dsm_device_id")] public string DsmDeviceId { get; set; } = string.Empty;
    [JsonPropertyName("ping_interval")] public JsonElement PingInterval { get; set; }
    [JsonPropertyName("start_with_windows")] public bool StartWithWindows { get; set; }

    /// <summary>Clé Fernet de la version Python : 16 octets de signature puis 16 octets de chiffrement.</summary>
    private static readonly Lazy<byte[]> Key = new(() =>
        Rfc2898DeriveBytes.Pbkdf2(AppSecret, Salt, Iterations, HashAlgorithmName.SHA256, 32));

    /// <summary>Configuration du fichier, null s'il manque ou ne se déchiffre pas.</summary>
    public static LegacyConfig? Read(string path)
    {
        try
        {
            if (!File.Exists(path))
                return null;
            var json = Fernet.Decrypt(Key.Value, File.ReadAllText(path).Trim());
            return JsonSerializer.Deserialize<LegacyConfig>(json);
        }
        catch (Exception exc) when (exc is IOException or UnauthorizedAccessException or CryptographicException
                                        or FormatException or JsonException)
        {
            Log.Warning($"Ancienne configuration illisible : {path}", exc);
            return null;
        }
    }

    /// <summary>Reprend la configuration dans les réglages (mot de passe et jeton chiffrés par DPAPI).</summary>
    public void ApplyTo(AppSettings settings)
    {
        settings.NasIp = NasIp.Trim();
        settings.NasMac = MacAddress.Parse(NasMac) is { } mac ? MacAddress.Format(mac) : string.Empty;
        settings.DsmPort = Integer(DsmPort) ?? AppSettings.DefaultPort;
        settings.DsmUseHttps = DsmUseHttps;
        settings.DsmUser = DsmUser.Trim();
        settings.DsmPassword = DsmPassword;
        settings.DsmDeviceId = DsmDeviceId;
        settings.PingInterval = Math.Max(AppSettings.MinimumInterval, Integer(PingInterval) ?? AppSettings.DefaultInterval);
        settings.RunAtStartup = StartWithWindows;
    }

    /// <summary>Entier donné en nombre ou en texte (le port était enregistré en texte).</summary>
    private static int? Integer(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt32(out var number) => number,
        JsonValueKind.String when int.TryParse(value.GetString(), out var parsed) => parsed,
        _ => null,
    };
}

/// <summary>
/// Déchiffrement d'un jeton Fernet (spécification de la bibliothèque Python cryptography) : version 0x80, horodatage
/// (8), vecteur d'initialisation (16), texte chiffré AES-128-CBC (PKCS7), HMAC-SHA256 (32) du tout, en base 64 URL.
/// </summary>
public static class Fernet
{
    private const byte Version = 0x80;

    public static byte[] Decrypt(byte[] key, string token)
    {
        if (key.Length != 32)
            throw new CryptographicException("Clé Fernet invalide");
        var data = Base64Url(token);
        if (data.Length < 1 + 8 + 16 + 16 + 32 || data[0] != Version)
            throw new CryptographicException("Jeton Fernet invalide");
        var signed = data.AsSpan(0, data.Length - 32);
        var expected = HMACSHA256.HashData(key.AsSpan(0, 16), signed);
        if (!CryptographicOperations.FixedTimeEquals(expected, data.AsSpan(data.Length - 32)))
            throw new CryptographicException("Signature Fernet incorrecte");
        using var aes = Aes.Create();
        aes.Key = key[16..];
        return aes.DecryptCbc(data.AsSpan(25, data.Length - 25 - 32), data.AsSpan(9, 16));
    }

    /// <summary>Chiffrement (tests et contrôle d'aller-retour).</summary>
    public static string Encrypt(byte[] key, byte[] plain, byte[] iv, long timestamp)
    {
        using var aes = Aes.Create();
        aes.Key = key[16..];
        var cipher = aes.EncryptCbc(plain, iv);
        var data = new byte[1 + 8 + 16 + cipher.Length + 32];
        data[0] = Version;
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(data.AsSpan(1, 8), timestamp);
        iv.CopyTo(data, 9);
        cipher.CopyTo(data, 25);
        HMACSHA256.HashData(key.AsSpan(0, 16), data.AsSpan(0, data.Length - 32), data.AsSpan(data.Length - 32));
        return Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_');
    }

    private static byte[] Base64Url(string text)
    {
        var standard = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(standard.PadRight(standard.Length + (4 - standard.Length % 4) % 4, '='));
    }

    internal static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);
}
