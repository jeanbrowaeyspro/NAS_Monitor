using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using NasMonitor.Nas;

namespace NasMonitor;

/// <summary>Ce qui a changé à l'enregistrement des paramètres.</summary>
public sealed record SettingsChange(bool Theme, bool Language, bool Nas);

/// <summary>
/// Paramètres : connexion au NAS (adresse IP et MAC), API DSM pour l'extinction, surveillance, démarrage avec
/// Windows, raccourcis, thème, langue et versions d'essai. Rien n'est enregistré avant Enregistrer.
/// </summary>
public sealed class SettingsWindow : ThemedWindow
{
    private readonly AppServices _services;
    private readonly Action<SettingsChange> _saved;
    private readonly TextBox _ip = Field();
    private readonly TextBox _mac = Field();
    private readonly TextBox _port = Field(110);
    private readonly CheckBox _https;
    private readonly TextBox _user = Field();
    private readonly PasswordBox _password = new() { MinWidth = 260, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _passwordShown = Field();
    private readonly TextBox _interval = Field(110);
    private readonly CheckBox _runAtStartup;
    private readonly CheckBox _desktopShortcut;
    private readonly CheckBox _startMenuShortcut;
    private readonly CheckBox _prereleases;
    private string _theme;
    private string _language;

    public SettingsWindow(AppServices services, Action<SettingsChange> saved, Action uninstall)
    {
        _services = services;
        _saved = saved;
        var settings = services.Settings;
        _theme = settings.Theme;
        _language = settings.Language;

        Title = $"{AppInfo.Name} - {L.T("Settings")}";
        Width = 640;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 40;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _ip.Text = settings.NasIp;
        _mac.Text = settings.NasMac;
        _port.Text = settings.DsmPort.ToString(CultureInfo.InvariantCulture);
        _user.Text = settings.DsmUser;
        _password.Password = _passwordShown.Text = settings.DsmPassword;
        _passwordShown.Visibility = Visibility.Collapsed;
        _interval.Text = settings.PingInterval.ToString(CultureInfo.InvariantCulture);
        _https = Ui.Check(L.T("Use HTTPS"), settings.DsmUseHttps, _ => { });
        var installed = services.Setup.IsInstalled;
        _runAtStartup = Ui.Check(L.T("Start with Windows"), settings.RunAtStartup, _ => { });
        _desktopShortcut = Ui.Check(L.T("Desktop shortcut"), settings.DesktopShortcut, _ => { });
        _startMenuShortcut = Ui.Check(L.T("Start menu shortcut"), settings.StartMenuShortcut, _ => { });
        foreach (var box in new[] { _runAtStartup, _desktopShortcut, _startMenuShortcut })
            box.IsEnabled = installed;
        _prereleases = Ui.Check(L.T("Also offer test versions"), settings.IncludePrereleases, _ => { });

        var body = new StackPanel { Margin = new Thickness(24, 16, 24, 8) };
        Grid.SetIsSharedSizeScope(body, true);
        body.Children.Add(Section(L.T("NAS connection"), first: true));
        body.Children.Add(Ui.Row(L.T("IP address"), _ip));
        body.Children.Add(Ui.Row(L.T("MAC address"), WithButton(_mac, L.T("Detect"), DetectMacAsync)));
        body.Children.Add(Note(L.T("The NAS must be on to detect its MAC address. The MAC address is used to switch it on (Wake-on-LAN).")));

        body.Children.Add(Section(L.T("DSM API (to shut down the NAS)")));
        body.Children.Add(Ui.Row(L.T("Port"), _port));
        body.Children.Add(Ui.Row("", _https));
        body.Children.Add(Ui.Row(L.T("User"), _user));
        var password = new Grid();
        password.Children.Add(_password);
        password.Children.Add(_passwordShown);
        body.Children.Add(Ui.Row(L.T("Password"), password));
        body.Children.Add(Ui.Row("", Ui.Check(L.T("Show password"), false, ShowPassword)));
        body.Children.Add(Note(L.T("Tip: create a dedicated DSM account with limited rights.")));

        body.Children.Add(Section(L.T("General")));
        body.Children.Add(Ui.Row(L.T("Check interval (s)"), _interval));
        body.Children.Add(Ui.Row("", _runAtStartup));
        body.Children.Add(Ui.Row("", _desktopShortcut));
        body.Children.Add(Ui.Row("", _startMenuShortcut));
        if (!installed)
            body.Children.Add(Note(L.T("Start with Windows and shortcuts are available once NAS Monitor is installed.")));
        body.Children.Add(Ui.Row(L.T("Theme"), Ui.Choices([(ThemeManager.System, L.T("System")), (ThemeManager.Light, L.T("Light")), (ThemeManager.Dark, L.T("Dark"))],
                                                          _theme, theme => _theme = theme)));
        body.Children.Add(Ui.Row(L.T("Language"), Ui.Choices([(L.System, L.T("System")), (L.French, "Français"), (L.English, "English")],
                                                             _language, language => _language = language)));
        body.Children.Add(Ui.Row("", _prereleases));

        var buttons = new DockPanel { Margin = new Thickness(24, 8, 24, 20), LastChildFill = false };
        var test = Ui.TextButton(L.T("Test connection"), () => _ = TestAsync());
        DockPanel.SetDock(test, Dock.Left);
        buttons.Children.Add(test);
        if (installed)
        {
            var remove = Ui.TextButton(L.T("Uninstall"), uninstall);
            DockPanel.SetDock(remove, Dock.Left);
            buttons.Children.Add(remove);
        }
        var cancel = Ui.TextButton(L.T("Cancel"), Close);
        cancel.IsCancel = true;
        cancel.Margin = new Thickness(0);
        DockPanel.SetDock(cancel, Dock.Right);
        var save = Ui.TextButton(L.T("Save"), Save);
        save.IsDefault = true;
        DockPanel.SetDock(save, Dock.Right);
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);

        var root = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(0, 0, 14, 0) });
        Content = root;
        Loaded += (_, _) => _ip.Focus();
    }

    /// <summary>Champ de saisie ; 110 px au moins pour laisser voir la valeur à côté du bouton d'effacement.</summary>
    private static TextBox Field(double width = 260) =>
        new() { MinWidth = Math.Max(width, 110), HorizontalAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center };

    private static TextBlock Section(string text, bool first = false)
    {
        var heading = Ui.Heading(text, 16);
        heading.Margin = new Thickness(0, first ? 0 : 16, 0, 10);
        return heading;
    }

    private static TextBlock Note(string text)
    {
        var note = Ui.Muted(text);
        note.Margin = new Thickness(160, -4, 0, 10);
        return note;
    }

    /// <summary>Champ suivi d'un bouton d'action asynchrone.</summary>
    private static StackPanel WithButton(TextBox field, string text, Func<Task> click)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(field);
        var button = Ui.TextButton(text, () => _ = click());
        button.Margin = new Thickness(8, 0, 0, 0);
        panel.Children.Add(button);
        return panel;
    }

    private void ShowPassword(bool shown)
    {
        if (shown)
            _passwordShown.Text = _password.Password;
        else
            _password.Password = _passwordShown.Text;
        _passwordShown.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        _password.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
    }

    private string Password => _passwordShown.IsVisible ? _passwordShown.Text : _password.Password;

    private async Task DetectMacAsync()
    {
        var ip = _ip.Text.Trim();
        if (ip.Length == 0)
        {
            _services.Dialogs.Error(L.T("Enter the IP address of the NAS first."));
            return;
        }
        using (new WaitCursor(this))
        {
            if (await _services.Probe.FindMacAsync(ip) is { } mac)
            {
                _mac.Text = mac;
                return;
            }
        }
        _services.Dialogs.Error(L.T("Unable to detect the MAC address of {0}.\n\nCheck that the NAS is on and on the same network. Otherwise, read it in DSM (Control Panel > Info Center > Network) or on the label of the NAS.", ip));
    }

    private async Task TestAsync()
    {
        var ip = _ip.Text.Trim();
        if (ip.Length == 0)
        {
            _services.Dialogs.Error(L.T("Enter the IP address of the NAS first."));
            return;
        }
        bool reachable;
        using (new WaitCursor(this))
            reachable = await _services.Probe.PingAsync(ip, NasProbe.CheckTimeout);
        if (reachable)
            _services.Dialogs.Info(L.T("The NAS {0} answers the ping.", ip));
        else
            _services.Dialogs.Error(L.T("The NAS {0} does not answer the ping.", ip));
    }

    private void Save()
    {
        if (!int.TryParse(_interval.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var interval)
            || interval < AppSettings.MinimumInterval)
        {
            _services.Dialogs.Error(L.T("The check interval must be a whole number of at least {0} seconds.", AppSettings.MinimumInterval));
            _interval.Focus();
            return;
        }
        if (!int.TryParse(_port.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
        {
            _services.Dialogs.Error(L.T("The DSM port must be a number between 1 and 65535."));
            _port.Focus();
            return;
        }
        var macText = _mac.Text.Trim();
        if (macText.Length > 0 && !MacAddress.IsValid(macText))
        {
            _services.Dialogs.Error(L.T("Invalid MAC address: 12 hexadecimal digits are expected (for example 00:11:32:AA:BB:CC)."));
            _mac.Focus();
            return;
        }

        var settings = _services.Settings;
        var ip = _ip.Text.Trim();
        var user = _user.Text.Trim();
        var password = Password;
        var mac = macText.Length > 0 ? MacAddress.Format(MacAddress.Parse(macText)!) : "";
        var change = new SettingsChange(
            Theme: settings.Theme != _theme,
            Language: settings.Language != _language,
            Nas: settings.NasIp != ip);
        if (settings.NasIp != ip || settings.DsmUser != user || settings.DsmPort != port)
            settings.DsmDeviceId = "";
        settings.NasIp = ip;
        settings.NasMac = mac;
        settings.DsmPort = port;
        settings.DsmUseHttps = _https.IsChecked == true;
        settings.DsmUser = user;
        if (password != settings.DsmPassword)
            settings.DsmPassword = password;
        settings.PingInterval = interval;
        settings.RunAtStartup = _runAtStartup.IsChecked == true;
        settings.DesktopShortcut = _desktopShortcut.IsChecked == true;
        settings.StartMenuShortcut = _startMenuShortcut.IsChecked == true;
        settings.Theme = _theme;
        settings.Language = _language;
        settings.IncludePrereleases = _prereleases.IsChecked == true;
        _services.SaveSettings();
        Log.Info("Paramètres enregistrés");
        Close();
        _saved(change);
    }

    /// <summary>Curseur d'attente sur la fenêtre le temps d'une opération réseau.</summary>
    private sealed class WaitCursor : IDisposable
    {
        private readonly Window _window;

        public WaitCursor(Window window)
        {
            _window = window;
            _window.Cursor = System.Windows.Input.Cursors.Wait;
        }

        public void Dispose() => _window.Cursor = null;
    }
}
