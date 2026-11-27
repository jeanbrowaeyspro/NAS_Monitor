using System.Diagnostics;
using NasMonitor.Nas;

namespace NasMonitor;

/// <summary>
/// Installation dans <c>%LOCALAPPDATA%\Programs\NAS_Monitor</c>, application des options, reprise de la configuration
/// de la version Python et désinstallation. Aucun droit administrateur n'est nécessaire.
/// </summary>
public sealed class Setup(AppPaths paths, IRegistryStore registry, IShortcutWriter shortcuts)
{
    public const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunValue = AppPaths.AppName;

    public AppPaths Paths => paths;

    /// <summary>Vrai si le lanceur est présent dans le dossier d'installation.</summary>
    public bool IsInstalled => File.Exists(paths.InstalledLauncher);

    /// <summary>Commande inscrite dans Run : lanceur installé, démarrage dans la zone de notification.</summary>
    public string RunCommand => $"\"{paths.InstalledLauncher}\" {Switches.Startup}";

    /// <summary>
    /// Copie le lanceur (seul fichier du dossier d'installation, l'application étant extraite par lui dans le
    /// dossier de données locales), puis applique les options.
    /// </summary>
    public void Install(string launcherSource, AppSettings settings)
    {
        Directory.CreateDirectory(paths.InstallDir);
        if (!string.Equals(Path.GetFullPath(launcherSource), Path.GetFullPath(paths.InstalledLauncher),
                           StringComparison.OrdinalIgnoreCase))
            File.Copy(launcherSource, paths.InstalledLauncher, overwrite: true);
        Log.Info($"Installé dans {paths.InstallDir}");
        Apply(settings);
    }

    /// <summary>Applique les options (démarrage avec Windows, raccourcis) et les mémorise.</summary>
    public void Apply(AppSettings settings)
    {
        if (settings.RunAtStartup)
            registry.SetString(RunPath, RunValue, RunCommand);
        else
            registry.DeleteValue(RunPath, RunValue);
        SetShortcut(paths.DesktopShortcut, settings.DesktopShortcut);
        SetShortcut(paths.StartMenuShortcut, settings.StartMenuShortcut);
        settings.Save(paths.SettingsFile);
        Log.Info("Options appliquées");
    }

    /// <summary>
    /// Reprend une seule fois la configuration de la version Python (<c>nas_config.enc</c> à côté du lanceur ou de
    /// l'application) et retire son entrée de démarrage avec Windows. Vrai si une configuration a été reprise.
    /// </summary>
    public bool ImportLegacy(AppSettings settings, IEnumerable<string?> folders)
    {
        if (settings.LegacyImported)
            return false;
        settings.LegacyImported = true;
        var config = folders
            .Where(folder => !string.IsNullOrEmpty(folder))
            .Select(folder => Path.Combine(folder!, LegacyConfig.FileName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(LegacyConfig.Read)
            .FirstOrDefault(found => found is not null);
        if (config is not null)
        {
            config.ApplyTo(settings);
            Log.Info("Configuration de la version Python reprise");
        }
        if (registry.GetString(RunPath, LegacyConfig.LegacyRunValue) is not null)
        {
            registry.DeleteValue(RunPath, LegacyConfig.LegacyRunValue);
            Log.Info("Démarrage avec Windows de la version Python retiré");
        }
        settings.Save(paths.SettingsFile);
        return config is not null;
    }

    private void SetShortcut(string path, bool wanted)
    {
        if (wanted)
            shortcuts.Create(path, paths.InstalledLauncher, AppLocations.DisplayName);
        else
            Delete(path);
    }

    /// <summary>Supprime le fichier s'il existe (son dossier peut manquer).</summary>
    private static void Delete(string path)
    {
        if (File.Exists(path))
            File.Delete(path);
    }

    /// <summary>
    /// Retire l'entrée Run, supprime raccourcis et réglages. Le dossier d'installation et l'application extraite
    /// (exécutable en cours) sont supprimés après la fermeture par la commande renvoyée (null si aucun des deux
    /// n'existe). Le journal est conservé.
    /// </summary>
    public ProcessStartInfo? Uninstall()
    {
        registry.DeleteValue(RunPath, RunValue);
        Delete(paths.DesktopShortcut);
        Delete(paths.StartMenuShortcut);
        Delete(paths.SettingsFile);
        var settingsDir = Path.GetDirectoryName(paths.SettingsFile)!;
        if (Directory.Exists(settingsDir) && !Directory.EnumerateFileSystemEntries(settingsDir).Any())
            Directory.Delete(settingsDir);
        Log.Info("Désinstallation");
        return Directory.Exists(paths.InstallDir) || File.Exists(paths.ExtractedApp)
            ? DeferredDeletion(paths.InstallDir, paths.ExtractedApp)
            : null;
    }

    /// <summary>Commande cachée qui attend quelques secondes (fermeture de l'application) puis supprime le dossier et le fichier.</summary>
    public static ProcessStartInfo DeferredDeletion(string folder, string file) =>
        new("cmd.exe", $"/d /c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"{folder}\" & del /f /q \"{file}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = Path.GetTempPath(),
        };
}
