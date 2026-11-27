using System.Security.Cryptography;
using System.Text;

namespace NasMonitor;

/// <summary>
/// Chiffrement DPAPI lié au compte Windows courant : un secret enregistré n'est lisible que par cet utilisateur sur
/// ce poste. Texte chiffré en base 64 dans les réglages.
/// </summary>
public static class Secret
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes(AppLocations.AppName);

    /// <summary>Texte chiffré, chaîne vide pour un texte vide.</summary>
    public static string Protect(string? text) =>
        string.IsNullOrEmpty(text)
            ? string.Empty
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), Entropy, DataProtectionScope.CurrentUser));

    /// <summary>Texte en clair, chaîne vide si le chiffré est vide ou illisible (autre compte, autre poste).</summary>
    public static string Unprotect(string? protectedText)
    {
        if (string.IsNullOrEmpty(protectedText))
            return string.Empty;
        try
        {
            return Encoding.UTF8.GetString(
                ProtectedData.Unprotect(Convert.FromBase64String(protectedText), Entropy, DataProtectionScope.CurrentUser));
        }
        catch (Exception exc) when (exc is CryptographicException or FormatException)
        {
            Log.Warning("Secret illisible sur ce compte, valeur vide", exc);
            return string.Empty;
        }
    }
}
