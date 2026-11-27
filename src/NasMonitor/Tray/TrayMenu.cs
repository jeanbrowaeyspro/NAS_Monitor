using System.Runtime.InteropServices;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace NasMonitor;

/// <summary>
/// Menu de la zone de notification au style de Windows 11 : coins arrondis, icône à gauche de chaque élément
/// (glyphe Segoe Fluent Icons ou icône), survol en rectangle arrondi, couleurs du thème clair ou sombre.
/// </summary>
internal sealed class TrayMenu : Forms.ContextMenuStrip
{
    private const string FluentIcons = "Segoe Fluent Icons";
    private const int DwmWindowCornerPreference = 33;
    private const int DwmBorderColor = 34;
    private const int DwmRound = 2;

    // Mise en page du menu de Windows 11 : marge avant l'icône, largeur de l'icône, écart avant le texte
    private const int IconLeft = 16;
    private const int IconSize = 16;
    private const int IconGap = 12;
    private const int TextRight = 24;
    private const int TaskbarGap = 12;

    private readonly Palette _palette;
    private readonly Drawing.Font _glyphFont;

    public TrayMenu(bool dark)
    {
        _palette = dark
            ? new Palette(Rgb(0x2C2C2C), Rgb(0x3D3D3D), Rgb(0x404040), Rgb(0xFFFFFF), Rgb(0x8A8A8A))
            : new Palette(Rgb(0xF9F9F9), Rgb(0xE9E9E9), Rgb(0xDEDEDE), Rgb(0x1B1B1B), Rgb(0xA0A0A0));
        _glyphFont = new Drawing.Font(FluentIcons, 11f);
        if (_glyphFont.Name != FluentIcons)
        {
            _glyphFont.Dispose();
            _glyphFont = new Drawing.Font("Segoe MDL2 Assets", 11f);
        }

        BackColor = _palette.Back;
        Padding = new Forms.Padding(0, Scaled(4), 0, Scaled(4));
        ShowImageMargin = false;
        Renderer = new MenuRenderer(this);
    }

    /// <summary>Élément précédé d'un glyphe Segoe Fluent Icons.</summary>
    public Forms.ToolStripMenuItem AddItem(string text, string glyph, Action click) => AddItem(text, (object)glyph, click);

    /// <summary>Élément précédé d'une icône.</summary>
    public Forms.ToolStripMenuItem AddItem(string text, Drawing.Icon icon, Action click) => AddItem(text, (object)icon, click);

    public void AddSeparator() => Items.Add(new Forms.ToolStripSeparator());

    private Forms.ToolStripMenuItem AddItem(string text, object icon, Action click)
    {
        var item = new Forms.ToolStripMenuItem(text)
        {
            Tag = icon,
            Padding = new Forms.Padding(0, Scaled(6), 0, Scaled(6)),
        };
        item.Click += (_, _) => click();
        Items.Add(item);
        return item;
    }

    private int Scaled(int pixels) => pixels * DeviceDpi / 96;

    /// <summary>Gauche du texte, après la marge et l'icône.</summary>
    private int TextLeft => Scaled(IconLeft + IconSize + IconGap);

    /// <summary>
    /// Ouvre le menu comme ceux de Windows 11 : au-dessus de la barre des tâches (ou à côté si elle est sur un autre
    /// bord), centré sur le clic, sans déborder de la zone de travail de l'écran. Barre masquée automatiquement :
    /// au-dessus du clic.
    /// </summary>
    public void ShowAboveTaskbar(Drawing.Point click)
    {
        FitWidth();
        var size = GetPreferredSize(Drawing.Size.Empty);
        var screen = Forms.Screen.FromPoint(click);
        var area = screen.WorkingArea;
        var gap = Scaled(TaskbarGap);
        var x = click.X - size.Width / 2;
        var y = Math.Min(click.Y, area.Bottom) - gap - size.Height;
        if (area.Top > screen.Bounds.Top)
        {
            y = area.Top + gap;
        }
        else if (area.Left > screen.Bounds.Left)
        {
            (x, y) = (area.Left + gap, click.Y - size.Height / 2);
        }
        else if (area.Right < screen.Bounds.Right)
        {
            (x, y) = (area.Right - gap - size.Width, click.Y - size.Height / 2);
        }

        x = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - size.Width));
        y = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - size.Height));

        // Premier plan, sinon le menu ne se ferme pas quand on clique ailleurs
        _ = SetForegroundWindow(Handle);
        Show(new Drawing.Point(x, y));
    }

    /// <summary>
    /// Largeur calculée à l'ouverture sur le texte le plus long : la mise en page de WinForms ne connaît pas la
    /// place de l'icône, dessinée par le moteur de rendu.
    /// </summary>
    private void FitWidth()
    {
        var text = Items.OfType<Forms.ToolStripMenuItem>()
            .Select(item => Forms.TextRenderer.MeasureText(item.Text, item.Font).Width)
            .DefaultIfEmpty()
            .Max();
        MinimumSize = new Drawing.Size(TextLeft + text + Scaled(TextRight) + Padding.Horizontal, 0);
    }

    /// <summary>Lignes étirées sur toute la largeur du menu, que la mise en page de WinForms laisse à leur taille.</summary>
    protected override void OnLayout(Forms.LayoutEventArgs e)
    {
        base.OnLayout(e);
        foreach (var item in Items.OfType<Forms.ToolStripMenuItem>().Where(item => item.Width != Width - 2 * item.Bounds.X))
        {
            item.Width = Width - 2 * item.Bounds.X;
        }
    }

    private static Drawing.Color Rgb(int rgb) => Drawing.Color.FromArgb(0xFF << 24 | rgb);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);

        // Coins arrondis et bordure de Windows 11, sans effet sur Windows 10 (résultat ignoré)
        var corner = DwmRound;
        _ = DwmSetWindowAttribute(Handle, DwmWindowCornerPreference, ref corner, sizeof(int));
        var border = _palette.Line.R | _palette.Line.G << 8 | _palette.Line.B << 16;
        _ = DwmSetWindowAttribute(Handle, DwmBorderColor, ref border, sizeof(int));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _glyphFont.Dispose();
        }

        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private sealed record Palette(Drawing.Color Back, Drawing.Color Hover, Drawing.Color Line, Drawing.Color Text, Drawing.Color Disabled);

    /// <summary>Dessin complet du menu : rien ne vient des couleurs du système.</summary>
    private sealed class MenuRenderer(TrayMenu menu) : Forms.ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) => e.Graphics.Clear(menu._palette.Back);

        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
            {
                return;
            }

            var inset = menu.Scaled(4);
            var diameter = menu.Scaled(8);
            var bounds = new Drawing.Rectangle(inset, 0, e.Item.Width - 2 * inset - 1, e.Item.Height - 1);
            using var path = new Drawing.Drawing2D.GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            using var brush = new Drawing.SolidBrush(menu._palette.Hover);
            e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            // Texte et icône placés ici, centrés sur toute la hauteur de l'élément : la mise en page de WinForms
            // place le texte en haut de la ligne et ignore la marge gauche sans colonne d'images
            var margin = new Drawing.Rectangle(menu.Scaled(IconLeft), 0, menu.Scaled(IconSize), e.Item.Height);
            var left = menu.TextLeft;
            var text = new Drawing.Rectangle(left, 0, e.Item.Width - left, e.Item.Height);
            var color = e.Item.Enabled ? menu._palette.Text : menu._palette.Disabled;
            switch (e.Item.Tag)
            {
                case string glyph:
                    Forms.TextRenderer.DrawText(
                        e.Graphics,
                        glyph,
                        menu._glyphFont,
                        margin,
                        color,
                        Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.NoPadding | Forms.TextFormatFlags.NoPrefix);
                    break;
                case Drawing.Icon icon:
                    e.Graphics.DrawIcon(icon, new Drawing.Rectangle(margin.Left, (margin.Height - margin.Width) / 2, margin.Width, margin.Width));
                    break;
            }

            Forms.TextRenderer.DrawText(
                e.Graphics,
                e.Text,
                e.TextFont,
                text,
                color,
                Forms.TextFormatFlags.Left | Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.SingleLine | Forms.TextFormatFlags.HidePrefix);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Drawing.Pen(menu._palette.Line);
            var y = e.Item.Height / 2;
            e.Graphics.DrawLine(pen, 0, y, e.Item.Width, y);
        }
    }
}
