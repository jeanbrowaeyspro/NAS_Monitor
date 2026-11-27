using System.Globalization;
using System.Net.NetworkInformation;

namespace NasMonitor.Nas;

/// <summary>Adresse MAC : lecture d'une saisie (séparateurs ":" ou "-", ou aucun) et forme affichée AA:BB:CC:DD:EE:FF.</summary>
public static class MacAddress
{
    /// <summary>Les 6 octets de l'adresse, null si la saisie n'est pas une adresse MAC.</summary>
    public static byte[]? Parse(string? text)
    {
        var hex = (text ?? string.Empty).Replace(":", "").Replace("-", "").Trim();
        if (hex.Length != 12 || !hex.All(Uri.IsHexDigit))
            return null;
        return Convert.FromHexString(hex);
    }

    public static bool IsValid(string? text) => Parse(text) is not null;

    /// <summary>Forme affichée et enregistrée : octets en majuscules séparés par ":".</summary>
    public static string Format(ReadOnlySpan<byte> bytes) =>
        string.Join(":", bytes.ToArray().Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));

    public static string Format(PhysicalAddress address) => Format(address.GetAddressBytes());
}
