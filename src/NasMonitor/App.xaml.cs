using System.Windows;

namespace NasMonitor;

/// <summary>
/// Démarrage : journal, une seule instance (une deuxième lui passe sa ligne de commande), thème, langue, puis le
/// contrôleur qui vit en arrière-plan avec l'icône de la zone de notification.
/// </summary>
public partial class App : Application
{
    private SingleInstance? _instance;
    private AppController? _controller;
    private AppServices? _services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var paths = AppPaths.FromEnvironment();
        Log.Current = new Log(paths.LogDir);
        AppDomain.CurrentDomain.UnhandledException += (_, error) =>
        {
            Log.Error("Erreur fatale", error.ExceptionObject as Exception);
            Log.Current?.Dispose();
        };
        TaskScheduler.UnobservedTaskException += (_, error) =>
        {
            Log.Error("Tâche non observée", error.Exception);
            error.SetObserved();
        };

        try
        {
            var args = AppArguments.Parse(e.Args);
            _instance = new SingleInstance();
            if (!_instance.IsFirst)
            {
                _instance.Forward(e.Args);
                Shutdown();
                return;
            }

            using (Log.Time("Démarrage"))
            {
                var settings = AppSettings.Load(paths.SettingsFile);
                L.Use(settings.Language);
                ThemeManager.Apply(this, settings.Theme);
                var dialogs = new WpfDialogs(() => _controller?.DialogOwner);
                DispatcherUnhandledException += (_, error) =>
                {
                    Log.Error("Erreur non gérée", error.Exception);
                    dialogs.Error(L.T("Unexpected error:\n\n{0}", error.Exception.Message));
                    error.Handled = true;
                };
                Exit += (_, _) => CleanUp();

                _services = new AppServices(paths, settings, dialogs);
                _services.SelfUpdate.CleanUp();
                _controller = new AppController(this, _services);
                _instance.Listen(forwarded => Dispatcher.BeginInvoke(() => _controller.OnForwarded(AppArguments.Parse(forwarded))));
                Log.Info($"Démarrage {AppInfo.Version}{(args.Startup ? " (ouverture de session)" : "")}");
            }
            await _controller.StartAsync(args);
        }
        catch (Exception exc)
        {
            Log.Error("Échec du démarrage", exc);
            Shutdown(1);
        }
    }

    private void CleanUp()
    {
        _controller?.Dispose();
        _services?.Dispose();
        _instance?.Dispose();
        Log.Info("Arrêt");
        Log.Current?.Dispose();
    }
}
