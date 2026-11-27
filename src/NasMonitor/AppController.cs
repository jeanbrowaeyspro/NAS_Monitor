using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using NasMonitor.GitHub;
using NasMonitor.Nas;
using NasMonitor.Updates;

namespace NasMonitor;

/// <summary>
/// Cœur de l'application en arrière-plan : surveillance périodique du NAS (ping, état confirmé, occupation des
/// disques), actions du menu (allumer, éteindre, paramètres), mise à jour de l'outil.
/// </summary>
public sealed class AppController : IDisposable
{
    /// <summary>Délai minimal entre deux lectures de l'occupation des disques.</summary>
    public static readonly TimeSpan VolumeInterval = TimeSpan.FromMinutes(1);

    private readonly Application _app;
    private readonly DispatcherTimer _timer;
    private readonly NasStatus _status = new();
    private TrayIcon? _tray;
    private IReadOnlyList<string> _volumes = [];
    private DateTimeOffset _lastVolumes = DateTimeOffset.MinValue;
    private bool _checking;
    private bool _shuttingDown;
    private readonly Dictionary<Type, Window> _windows = [];
    private UpdateWindow? _updateWindow;

    public AppController(Application app, AppServices services)
    {
        _app = app;
        Services = services;
        _timer = new DispatcherTimer { Interval = Settings.Interval };
        _timer.Tick += (_, _) => Run(OnTickAsync);
    }

    public AppServices Services { get; }
    private AppSettings Settings => Services.Settings;
    private IDialogs Dialogs => Services.Dialogs;

    /// <summary>Fenêtre active (ou dernière visible) sur laquelle centrer un message, null s'il n'y en a pas.</summary>
    public Window? DialogOwner
    {
        get
        {
            var windows = _app.Windows.OfType<Window>().ToList();
            return windows.FirstOrDefault(w => w.IsActive) ?? windows.LastOrDefault(w => w.IsVisible);
        }
    }

    public async Task StartAsync(AppArguments args)
    {
        var launcherDir = args.LauncherPath is { } path ? Path.GetDirectoryName(path) : null;
        var imported = Services.Setup.ImportLegacy(Settings, [launcherDir, AppContext.BaseDirectory]);
        if (args.LauncherPath is { } launcher && !Services.Setup.IsInstalled && !Services.Paths.IsInInstallDir(launcher)
            && Dialogs.Confirm(L.T("Install NAS Monitor on this PC?\n\nIt will watch your NAS from the notification area and can start with Windows."),
                               L.T("Install"), L.T("Not now")))
        {
            Services.Setup.Install(launcher, Settings);
        }
        _tray = new TrayIcon(new TrayActions(
            CheckNow: () => Run(CheckAsync),
            Wake: () => Run(WakeAsync),
            Shutdown: () => Run(ShutdownAsync),
            Settings: ShowSettings,
            CheckUpdate: () => Run(() => CheckSelfUpdateAsync(manual: true)),
            News: () => ShowSingle(() => new NewsWindow(NewsWindow.Embedded())),
            About: () => ShowSingle(() => new AboutWindow(Services.Paths)),
            Quit: Quit));
        UpdateTray();
        if (imported)
            _tray.Notify(L.T("The settings of the previous version were recovered."));
        if (string.IsNullOrWhiteSpace(Settings.NasIp))
            ShowSettings();
        ShowNewsAfterUpdate(args.Startup);
        _timer.Start();
        await CheckAsync();
        await CheckSelfUpdateAsync(manual: false);
    }

    /// <summary>Ligne de commande d'une deuxième instance : rappelle que l'outil tourne déjà.</summary>
    public void OnForwarded(AppArguments args)
    {
        if (!args.Startup)
            _tray?.Notify(L.T("NAS Monitor is already running in the notification area."));
    }

    private async Task OnTickAsync()
    {
        await CheckAsync();
        await CheckSelfUpdateAsync(manual: false);
    }

    /// <summary>Lance une action asynchrone du menu ou du minuteur : une erreur imprévue est journalisée et affichée.</summary>
    private void Run(Func<Task> action) => _ = GuardAsync(action);

    private async Task GuardAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception exc)
        {
            Log.Error("Action en échec", exc);
            Dialogs.Error(L.T("Unexpected error:\n\n{0}", exc.Message));
        }
    }

    /// <summary>Ping du NAS : état confirmé, notification au changement, disques et adresse MAC s'il est en ligne.</summary>
    private async Task CheckAsync()
    {
        if (_checking)
            return;
        _checking = true;
        try
        {
            var ip = Settings.NasIp.Trim();
            var online = ip.Length > 0 && await Services.Probe.PingAsync(ip, NasProbe.CheckTimeout);
            var changed = _status.Report(online);
            if (_status.State == NasState.Offline)
            {
                _volumes = [];
                _lastVolumes = DateTimeOffset.MinValue;
            }
            UpdateTray();
            if (changed)
                Notify(_status.State == NasState.Online ? L.T("NAS online.") : L.T("NAS offline."));
            if (_status.State == NasState.Online)
            {
                await RefreshVolumesAsync();
                await DetectMacAsync(ip);
            }
        }
        finally
        {
            _checking = false;
        }
    }

    /// <summary>Occupation des disques lue dans DSM, au plus une fois par minute.</summary>
    private async Task RefreshVolumesAsync()
    {
        var now = DateTimeOffset.Now;
        var connection = Settings.Connection;
        if (now - _lastVolumes < VolumeInterval || !connection.IsComplete)
            return;
        _lastVolumes = now;
        try
        {
            var session = await LoginAsync(connection);
            _volumes = await Services.Dsm.VolumeUsageAsync(connection, session);
            UpdateTray();
        }
        catch (DsmException exc)
        {
            Log.Warning($"Occupation des disques indisponible : {exc.Message}");
        }
    }

    /// <summary>Adresse MAC relevée automatiquement quand le NAS est en ligne et qu'elle n'est pas encore connue.</summary>
    private async Task DetectMacAsync(string ip)
    {
        if (!string.IsNullOrWhiteSpace(Settings.NasMac) || await Services.Probe.FindMacAsync(ip) is not { } mac)
            return;
        Settings.NasMac = mac;
        Services.SaveSettings();
        Notify(L.T("NAS MAC address detected automatically: {0}", mac));
    }

    private async Task WakeAsync()
    {
        var mac = Settings.NasMac.Trim();
        if (mac.Length == 0)
        {
            Notify(L.T("Unknown MAC address, trying to detect it automatically..."));
            if (Settings.NasIp.Trim() is not { Length: > 0 } ip || await Services.Probe.FindMacAsync(ip) is not { } found)
            {
                Notify(L.T("Unable to detect the MAC address automatically (the NAS must have been on at least once). Enter it in Settings."));
                return;
            }
            mac = Settings.NasMac = found;
            Services.SaveSettings();
            Notify(L.T("MAC address detected and saved: {0}", mac));
        }
        Notify(await WakeOnLan.SendAsync(mac)
            ? L.T("Wake-on-LAN packet sent to the NAS.")
            : L.T("Failed to send the Wake-on-LAN packet (invalid MAC address?)."));
    }

    private async Task ShutdownAsync()
    {
        if (_shuttingDown)
            return;
        var connection = Settings.Connection;
        if (!connection.IsComplete)
        {
            Dialogs.Error(L.T("NAS address, DSM user or password missing in the settings."));
            ShowSettings();
            return;
        }
        _shuttingDown = true;
        try
        {
            Notify(L.T("Shutting down..."));
            DsmSession session;
            try
            {
                session = await LoginAsync(connection);
            }
            catch (DsmOtpRequiredException)
            {
                if (OtpWindow.Ask(DialogOwner) is not { Length: > 0 } code)
                {
                    Notify(L.T("Two-factor authentication code not provided, operation cancelled."));
                    return;
                }
                session = await LoginAsync(connection, code);
            }
            await Services.Dsm.ShutdownAsync(connection, session);
            Notify(L.T("Shutdown command sent to the NAS."));
        }
        catch (DsmException exc)
        {
            Log.Error("Extinction refusée", exc);
            Notify(exc.Message);
        }
        finally
        {
            _shuttingDown = false;
        }
    }

    /// <summary>Connexion à DSM ; l'appareil de confiance rendu après un code de double authentification est mémorisé.</summary>
    private async Task<DsmSession> LoginAsync(DsmConnection connection, string? otpCode = null)
    {
        var session = await Services.Dsm.LoginAsync(connection, otpCode);
        if (!string.IsNullOrEmpty(session.DeviceId) && session.DeviceId != Settings.DsmDeviceId)
        {
            Settings.DsmDeviceId = session.DeviceId;
            Services.SaveSettings();
            Log.Info("Appareil de confiance DSM mémorisé");
        }
        return session;
    }

    /// <summary>Notification courte, écrite aussi dans le journal.</summary>
    private void Notify(string text)
    {
        Log.Info($"Notification : {text}");
        _tray?.Notify(text);
    }

    private void UpdateTray() => _tray?.Show(_status.State, Tooltip());

    /// <summary>Infobulle : nom, adresse et état du NAS, occupation des disques s'il est en ligne.</summary>
    private string Tooltip()
    {
        var ip = Settings.NasIp.Trim() is { Length: > 0 } address ? address : L.T("not configured");
        var state = _status.State switch
        {
            NasState.Online => L.T("online"),
            NasState.Offline => L.T("offline"),
            _ => L.T("checking..."),
        };
        var lines = new List<string> { AppInfo.Name, L.T("{0}: {1}", ip, state) };
        if (_status.State == NasState.Online && _volumes.Count > 0)
            lines.Add(L.T("Disk usage: {0}", string.Join(", ", _volumes)));
        return string.Join("\n", lines);
    }

    private void ShowSettings() =>
        ShowSingle(() => new SettingsWindow(Services, OnSettingsSaved, Uninstall));

    /// <summary>Après Enregistrer : thème, langue, rythme de surveillance, puis vérification immédiate.</summary>
    private void OnSettingsSaved(SettingsChange change)
    {
        if (change.Theme)
            ThemeManager.Apply(_app, Settings.Theme);
        if (change.Language)
        {
            L.Use(Settings.Language);
            _tray?.Rebuild();
        }
        if (change.Nas)
        {
            _status.Reset();
            _volumes = [];
            _lastVolumes = DateTimeOffset.MinValue;
        }
        _timer.Interval = Settings.Interval;
        UpdateTray();
        Run(CheckAsync);
    }

    private void Uninstall()
    {
        if (!Dialogs.Confirm(L.T("Uninstall NAS Monitor from this PC?\n\nThe settings, the shortcuts and the start with Windows will be removed."),
                             L.T("Uninstall"), L.T("Cancel")))
            return;
        if (Services.Setup.Uninstall() is { } deletion)
            Process.Start(deletion)?.Dispose();
        Quit();
    }

    /// <summary>Ouvre la fenêtre si elle n'existe pas, sinon la ramène au premier plan.</summary>
    private void ShowSingle<T>(Func<T> create) where T : Window
    {
        if (!_windows.TryGetValue(typeof(T), out var window))
        {
            window = create();
            _windows[typeof(T)] = window;
            window.Closed += (_, _) => _windows.Remove(typeof(T));
            window.Show();
        }
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
    }

    public void Quit()
    {
        _timer.Stop();
        _tray?.Dispose();
        _tray = null;
        _app.Shutdown();
    }

    public async Task CheckSelfUpdateAsync(bool manual)
    {
        if (!manual && !UpdateService.IsCheckDue(Settings.LastUpdateCheck, DateTimeOffset.Now))
            return;
        var (update, error) = await FindSelfUpdateAsync(manual);
        if (error is not null)
        {
            if (manual)
                Dialogs.Error(L.T("The update check failed:\n\n{0}", error));
            return;
        }
        if (update is null)
        {
            if (manual)
                Dialogs.Info(L.T("NAS Monitor {0} is up to date.", AppInfo.Version));
            return;
        }
        if (!manual)
            _tray?.Notify(L.T("NAS Monitor {0} is available", update.Version), () => ShowUpdate(update));
        else
            ShowUpdate(update);
    }

    /// <summary>
    /// Nouvelle version publiée (null si à jour ; une version ignorée n'est rendue qu'à la demande) ou message
    /// d'erreur de la recherche.
    /// </summary>
    private async Task<(AvailableUpdate? Update, string? Error)> FindSelfUpdateAsync(bool manual)
    {
        try
        {
            var update = await Services.CreateUpdateService().CheckAsync(SemVersion.Parse(AppInfo.Version), Settings.IncludePrereleases,
                                                                          Settings.SkippedVersion, manual);
            Settings.LastUpdateCheck = DateTimeOffset.Now;
            Services.SaveSettings();
            return (update, null);
        }
        catch (Exception exc) when (exc is GitHubException or HttpRequestException or TaskCanceledException)
        {
            Log.Error($"Recherche de mise à jour : {exc.Message}");
            return (null, exc.Message);
        }
    }

    private void ShowUpdate(AvailableUpdate update)
    {
        if (_updateWindow is not null)
        {
            _updateWindow.Activate();
            return;
        }
        _updateWindow = new UpdateWindow(update, progress => InstallUpdateAsync(update, progress));
        var choice = _updateWindow.ShowDialog() == true ? _updateWindow.Choice : UpdateChoice.Later;
        _updateWindow = null;
        if (choice == UpdateChoice.Skip)
        {
            Settings.SkippedVersion = update.Version.ToString();
            Services.SaveSettings();
        }
        else if (choice == UpdateChoice.Install && Services.Setup.IsInstalled)
        {
            Log.Info($"Mise à jour vers {update.Version} : redémarrage");
            Process.Start(Services.SelfUpdate.Restart())?.Dispose();
            Quit();
        }
    }

    /// <summary>Télécharge et contrôle (SHA-256) le nouveau lanceur et le met en place (relance après la fenêtre).</summary>
    private async Task InstallUpdateAsync(AvailableUpdate update, IProgress<double> progress)
    {
        if (!Services.Setup.IsInstalled)
        {
            Ui.OpenExternal(update.Release.PageUrl ?? $"https://github.com/{UpdateService.Repository}/releases");
            return;
        }
        await Services.CreateUpdateService().DownloadAsync(update, Services.SelfUpdate.DownloadedLauncher, progress);
        Services.SelfUpdate.Replace();
    }

    /// <summary>Après une mise à jour de l'outil : nouveautés des versions passées depuis la dernière lancée.</summary>
    private void ShowNewsAfterUpdate(bool startup)
    {
        var previous = Settings.LastSeenVersion;
        if (startup || previous == AppInfo.Version)
            return;
        Settings.LastSeenVersion = AppInfo.Version;
        Services.SaveSettings();
        if (!SemVersion.TryParse(previous, out var old))
            return;
        var entries = Changelog.Between(NewsWindow.Embedded(), old, SemVersion.Parse(AppInfo.Version));
        if (entries.Count > 0)
            ShowSingle(() => new NewsWindow(entries));
    }

    public void Dispose()
    {
        _timer.Stop();
        _tray?.Dispose();
        _tray = null;
    }
}
