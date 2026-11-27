using System.Windows;
using NasMonitor.GitHub;
using NasMonitor.Nas;
using NasMonitor.Updates;

namespace NasMonitor;

/// <summary>Services réels de l'application, assemblés une fois au démarrage.</summary>
public sealed class AppServices(AppPaths paths, AppSettings settings, IDialogs dialogs) : IDisposable
{
    private readonly DsmClient _dsm = new();

    public AppPaths Paths => paths;
    public AppSettings Settings => settings;
    public IDialogs Dialogs => dialogs;
    public string UserAgent { get; } = $"{AppPaths.AppName}/{AppInfo.Version}";
    public INasProbe Probe { get; } = new NasProbe();
    public IDsmClient Dsm => _dsm;
    public Setup Setup { get; } = new(paths, new WindowsRegistry(), new ShellLinkWriter());
    public SelfUpdate SelfUpdate { get; } = new(paths.InstalledLauncher);

    /// <summary>Client anonyme du dépôt public de l'outil (recherche de sa propre mise à jour).</summary>
    public UpdateService CreateUpdateService() => new(new GitHubRepositoryClient(UpdateService.Repository, UserAgent));

    /// <summary>Enregistre les réglages, et applique les options de démarrage et de raccourcis si l'outil est installé.</summary>
    public void SaveSettings()
    {
        if (Setup.IsInstalled)
            Setup.Apply(settings);
        else
            settings.Save(paths.SettingsFile);
    }

    public void Dispose() => _dsm.Dispose();
}

/// <summary>
/// Messages affichés dans une <see cref="DialogWindow"/> modale, centrée sur la fenêtre ouverte s'il y en a une,
/// sinon à l'écran.
/// </summary>
public sealed class WpfDialogs(Func<Window?> owner) : IDialogs
{
    /// <summary>Affiche la boîte et renvoie le rang du bouton choisi (null : fermée autrement).</summary>
    private int? Show(DialogKind kind, string text, params string[] buttons)
    {
        var viewModel = new DialogViewModel(kind, text, buttons);
        DialogWindow.Create(viewModel, owner()).ShowDialog();
        return viewModel.Choice;
    }

    public bool Confirm(string text, string? yes = null, string? no = null) =>
        Show(DialogKind.Question, text, yes ?? L.T("Yes"), no ?? L.T("No")) == 0;

    public void Info(string text) => Show(DialogKind.Info, text, L.T("OK"));

    public void Error(string text) => Show(DialogKind.Error, text, L.T("OK"));
}
