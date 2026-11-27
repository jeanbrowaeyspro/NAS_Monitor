using Microsoft.Win32;

namespace NasMonitor;

/// <summary>Accès aux valeurs de HKCU utilisées par l'application (démarrage avec Windows), remplacé par un faux dans les tests.</summary>
public interface IRegistryStore
{
    /// <summary>Valeur texte, null si la clé ou la valeur manque.</summary>
    string? GetString(string path, string name);

    void SetString(string path, string name, string value);

    /// <summary>Supprime la valeur, sans erreur si elle manque.</summary>
    void DeleteValue(string path, string name);
}

/// <summary>Vrai registre Windows, branche de l'utilisateur courant.</summary>
public sealed class WindowsRegistry : IRegistryStore
{
    public string? GetString(string path, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name) as string;
    }

    public void SetString(string path, string name, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void DeleteValue(string path, string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
