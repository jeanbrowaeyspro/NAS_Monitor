using System.Runtime.CompilerServices;

// Les tests partagent des variables d'environnement : un par un.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace NasMonitor.Tests;

/// <summary>Dossiers temporaires et faux services communs aux tests.</summary>
public static class Fixtures
{
    public static readonly string Root = Path.Combine(Path.GetTempPath(), "NasMonitorTests");

    /// <summary>
    /// Les vrais dossiers de Jean ne sont jamais lus ni écrits par les tests. Textes attendus en français, quelle que
    /// soit la langue de Windows.
    /// </summary>
    [ModuleInitializer]
    internal static void IsolateEnvironment()
    {
        foreach (var variable in new[] { "APPDATA", "LOCALAPPDATA" })
        {
            var folder = Path.Combine(Root, "env", variable.ToLowerInvariant());
            Directory.CreateDirectory(folder);
            Environment.SetEnvironmentVariable(variable, folder);
        }
        L.Use(L.French);
    }

    /// <summary>Nouveau dossier vide propre à un test.</summary>
    public static string NewFolder([CallerMemberName] string name = "")
    {
        var folder = Path.Combine(Root, $"{name}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Jeu complet d'emplacements dans un dossier temporaire.</summary>
    public static AppPaths NewPaths([CallerMemberName] string name = "")
    {
        var root = NewFolder(name);
        return new AppPaths(
            InstallDir: Path.Combine(root, "local", "Programs", AppPaths.AppName),
            SettingsFile: Path.Combine(root, "roaming", AppPaths.AppName, "settings.json"),
            DataDir: Path.Combine(root, "local", AppPaths.AppName),
            DesktopDir: Path.Combine(root, "Bureau"),
            StartMenuDir: Path.Combine(root, "Programmes"));
    }

    /// <summary>Dossier racine du dépôt (celui qui contient CHANGELOG.md).</summary>
    public static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "CHANGELOG.md")))
            folder = folder.Parent;
        return folder?.FullName ?? throw new DirectoryNotFoundException("CHANGELOG.md");
    }
}

/// <summary>Registre de l'utilisateur en mémoire.</summary>
public sealed class FakeRegistry : IRegistryStore
{
    public Dictionary<(string Path, string Name), string> Values { get; } = [];

    public string? GetString(string path, string name) => Values.GetValueOrDefault((path, name));

    public void SetString(string path, string name, string value) => Values[(path, name)] = value;

    public void DeleteValue(string path, string name) => Values.Remove((path, name));
}

/// <summary>Raccourcis : un fichier texte contenant la cible.</summary>
public sealed class FakeShortcuts : IShortcutWriter
{
    public void Create(string shortcutPath, string target, string description)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(shortcutPath)!);
        File.WriteAllText(shortcutPath, target);
    }
}
