using System.Windows;
using NasMonitor.Nas;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace NasMonitor;

/// <summary>Actions du menu de la zone de notification.</summary>
public sealed record TrayActions(
    Action CheckNow,
    Action Wake,
    Action Shutdown,
    Action Settings,
    Action CheckUpdate,
    Action News,
    Action About,
    Action Quit);

/// <summary>
/// Icône de la zone de notification : NAS vert (en ligne), rouge (hors ligne) ou gris (état inconnu), état et
/// occupation des disques dans l'infobulle, menu des actions avec leur icône, notifications.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    /// <summary>Longueur maximale de l'infobulle acceptée par Windows Forms.</summary>
    public const int MaxTooltip = 127;

    private const string AssetsUri = "pack://application:,,,/NAS_Monitor.App;component/assets/";

    private readonly TrayActions _actions;
    private readonly Forms.NotifyIcon _icon;
    private readonly Dictionary<NasState, Drawing.Icon> _images;
    private NasState _state = NasState.Unknown;
    private TrayMenu? _menu;
    private Forms.ToolStripMenuItem? _status;
    private Action? _clicked;

    public TrayIcon(TrayActions actions)
    {
        _actions = actions;
        _images = new()
        {
            [NasState.Unknown] = LoadIcon("nas_unknown.ico"),
            [NasState.Online] = LoadIcon("nas_online.ico"),
            [NasState.Offline] = LoadIcon("nas_offline.ico"),
        };
        _icon = new Forms.NotifyIcon { Icon = _images[NasState.Unknown], Text = AppInfo.Name };
        _icon.BalloonTipClicked += (_, _) =>
        {
            var clicked = _clicked;
            _clicked = null;
            clicked?.Invoke();
        };
        _icon.BalloonTipClosed += (_, _) => _clicked = null;
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Right && _menu is not null && _status is not null)
            {
                _status.Text = StatusText(_state);
                _status.Tag = _images[_state];
                _menu.ShowAboveTaskbar(Forms.Cursor.Position);
            }
        };
        Rebuild();
        _icon.Visible = true;
        ThemeManager.ThemeChanged += Rebuild;
    }

    /// <summary>Change l'icône d'état et l'infobulle (tronquée à la longueur permise).</summary>
    public void Show(NasState state, string tooltip)
    {
        _state = state;
        _icon.Icon = _images[state];
        _icon.Text = tooltip.Length <= MaxTooltip ? tooltip : tooltip[..(MaxTooltip - 1)] + "…";
    }

    /// <summary>Notification Windows ; <paramref name="clicked"/> est appelé si on clique dessus.</summary>
    public void Notify(string text, Action? clicked = null)
    {
        _clicked = clicked;
        _icon.ShowBalloonTip(5000, AppInfo.Name, text, Forms.ToolTipIcon.None);
    }

    /// <summary>Texte de la ligne d'état du menu.</summary>
    public static string StatusText(NasState state) => state switch
    {
        NasState.Online => L.T("Status: ONLINE"),
        NasState.Offline => L.T("Status: OFFLINE"),
        _ => L.T("Status: checking..."),
    };

    /// <summary>Menu reconstruit au changement de thème et de langue.</summary>
    public void Rebuild()
    {
        var menu = new TrayMenu(ThemeManager.CurrentIsDark);
        var status = menu.AddItem(StatusText(_state), _images[_state], () => { });
        status.Enabled = false;
        menu.AddItem(L.T("Check now"), Glyphs.Refresh, _actions.CheckNow);
        menu.AddSeparator();
        menu.AddItem(L.T("Switch on"), Glyphs.Wake, _actions.Wake);
        menu.AddItem(L.T("Shut down"), Glyphs.Power, _actions.Shutdown);
        menu.AddSeparator();
        menu.AddItem(L.T("Settings"), Glyphs.Settings, _actions.Settings);
        menu.AddItem(L.T("Check for updates"), Glyphs.Download, _actions.CheckUpdate);
        menu.AddItem(L.T("What's new"), Glyphs.News, _actions.News);
        menu.AddItem(L.T("About"), Glyphs.Info, _actions.About);
        menu.AddSeparator();
        menu.AddItem(L.T("Quit"), Glyphs.Quit, _actions.Quit);
        _menu?.Dispose();
        _menu = menu;
        _status = status;
    }

    private static Drawing.Icon LoadIcon(string file)
    {
        using var stream = Application.GetResourceStream(new Uri(AssetsUri + file)).Stream;
        return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        ThemeManager.ThemeChanged -= Rebuild;
        _icon.Visible = false;
        _menu?.Dispose();
        _icon.Dispose();
        foreach (var image in _images.Values)
            image.Dispose();
    }

    /// <summary>Glyphes Segoe Fluent Icons du menu.</summary>
    private static class Glyphs
    {
        public const string Refresh = "";
        public const string Wake = "";
        public const string Power = "";
        public const string Settings = "";
        public const string Download = "";
        public const string News = "";
        public const string Info = "";
        public const string Quit = "";
    }
}
