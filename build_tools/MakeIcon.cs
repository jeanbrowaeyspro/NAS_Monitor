#:package System.Drawing.Common@10.0.0
#:property TargetFramework=net10.0-windows
#:property PublishAot=false

// Génère les icônes de NAS Monitor dans assets : icon.ico / icon.png (application, bleu) et les trois icônes
// d'état de la zone de notification, nas_online (vert), nas_offline (rouge), nas_unknown (gris), plus un aperçu
// build/icon_preview.png.
//
// Le motif est un NAS de face à deux baies : boîtier carré arrondi de la couleur de l'état, deux tiroirs de disque
// sombres avec leur poignée claire, bouton de marche en bas. Le rendu est fait en 1024 px puis réduit, ce qui
// donne des bords nets à toutes les tailles.
//
// Exécuter depuis la racine du projet : dotnet run build_tools/MakeIcon.cs

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Taille de rendu avant réduction (suréchantillonnage x4 de la plus grande icône).
const int Canvas = 1024;
// Tailles stockées dans le .ico, de la zone de notification au grand format de l'explorateur.
int[] icoSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

var variants = new (string Name, Color Top, Color Bottom)[]
{
    ("icon", Color.FromArgb(52, 128, 220), Color.FromArgb(28, 82, 160)),
    ("nas_online", Color.FromArgb(56, 176, 84), Color.FromArgb(30, 124, 56)),
    ("nas_offline", Color.FromArgb(224, 64, 60), Color.FromArgb(164, 34, 34)),
    ("nas_unknown", Color.FromArgb(142, 148, 156), Color.FromArgb(98, 104, 112)),
};

var assets = Path.Combine(Directory.GetCurrentDirectory(), "assets");
Directory.CreateDirectory(assets);

// Aperçu (hors dépôt) : chaque icône en taille réelle sur fond sombre puis clair (barre des tâches), et les petites
// tailles agrandies x4 sans lissage pour juger leur lisibilité pixel par pixel.
int[] realSizes = [256, 64, 48, 32, 24, 16];
int[] zoomSizes = [32, 24, 16];
const int Zoom = 4, Gap = 24;
var rowWidth = realSizes.Sum() + zoomSizes.Sum() * Zoom + Gap * (realSizes.Length + zoomSizes.Length + 1);
var rowHeight = 256 + 2 * Gap;
using var preview = new Bitmap(rowWidth, rowHeight * variants.Length * 2, PixelFormat.Format32bppArgb);
using (var g = Graphics.FromImage(preview))
{
    g.InterpolationMode = InterpolationMode.NearestNeighbor;
    g.PixelOffsetMode = PixelOffsetMode.Half;
    for (var i = 0; i < variants.Length; i++)
    {
        var (name, top, bottom) = variants[i];
        using var master = Render(Canvas, top, bottom);
        WriteIco(Path.Combine(assets, name + ".ico"), master, icoSizes);
        if (name == "icon")
        {
            using var png = Resize(master, 256);
            png.Save(Path.Combine(assets, "icon.png"), ImageFormat.Png);
        }
        foreach (var (shade, offset) in new[] { (Color.FromArgb(32, 32, 32), 0), (Color.FromArgb(243, 243, 243), 1) })
        {
            var y = (i * 2 + offset) * rowHeight;
            using (var background = new SolidBrush(shade))
                g.FillRectangle(background, 0, y, rowWidth, rowHeight);
            var x = Gap;
            foreach (var size in realSizes)
            {
                using var image = Resize(master, size);
                g.DrawImageUnscaled(image, x, y + Gap + (256 - size) / 2);
                x += size + Gap;
            }
            foreach (var size in zoomSizes)
            {
                using var image = Resize(master, size);
                g.DrawImage(image, new Rectangle(x, y + Gap + (256 - size * Zoom) / 2, size * Zoom, size * Zoom));
                x += size * Zoom + Gap;
            }
        }
    }
}
var previewDir = Path.Combine(Directory.GetCurrentDirectory(), "build");
Directory.CreateDirectory(previewDir);
preview.Save(Path.Combine(previewDir, "icon_preview.png"), ImageFormat.Png);
Console.WriteLine($"icônes écrites dans {assets}, aperçu dans {previewDir}");

Bitmap Render(int size, Color top, Color bottom)
{
    var scale = size / 1024f;
    RectangleF R(float x1, float y1, float x2, float y2) => new(x1 * scale, y1 * scale, (x2 - x1) * scale, (y2 - y1) * scale);

    var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    using var g = Graphics.FromImage(bitmap);
    g.SmoothingMode = SmoothingMode.AntiAlias;
    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    g.Clear(Color.Transparent);

    // Boîtier carré à deux baies, dégradé vertical, liseré plus foncé.
    using (var path = RoundedRectangle(R(48, 48, 976, 976), 170 * scale))
    using (var brush = new LinearGradientBrush(new PointF(0, 48 * scale), new PointF(0, 976 * scale), top, bottom))
    using (var edge = new Pen(Color.FromArgb(90, 0, 0, 0), 24 * scale))
    {
        g.FillPath(brush, path);
        g.DrawPath(edge, path);
    }

    // Tiroirs de disque étroits (la couleur de l'état domine même à 16 px) : fond sombre, poignée claire en haut.
    using var bay = new SolidBrush(Color.FromArgb(40, 44, 52));
    using var handle = new SolidBrush(Color.FromArgb(235, 240, 245));
    foreach (var left in new[] { 252f, 548f })
    {
        using (var path = RoundedRectangle(R(left, 200, left + 224, 640), 48 * scale))
            g.FillPath(bay, path);
        using (var path = RoundedRectangle(R(left + 44, 252, left + 180, 316), 32 * scale))
            g.FillPath(handle, path);
    }

    // Bouton de marche, centré sous les tiroirs.
    using (var ring = new Pen(Color.White, 36 * scale))
        g.DrawEllipse(ring, R(444, 732, 580, 868));
    return bitmap;
}

static GraphicsPath RoundedRectangle(RectangleF r, float radius)
{
    var d = radius * 2;
    var path = new GraphicsPath();
    path.AddArc(r.Left, r.Top, d, d, 180, 90);
    path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
    path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
    path.CloseFigure();
    return path;
}

static Bitmap Resize(Bitmap source, int size)
{
    var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
    using var g = Graphics.FromImage(bitmap);
    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    g.CompositingMode = CompositingMode.SourceCopy;
    using var attributes = new ImageAttributes();
    attributes.SetWrapMode(WrapMode.TileFlipXY);   // pas de liseré sur les bords
    g.DrawImage(source, new Rectangle(0, 0, size, size), 0, 0, source.Width, source.Height,
                GraphicsUnit.Pixel, attributes);
    return bitmap;
}

// Fichier .ico dont chaque image est un PNG (format reconnu depuis Windows Vista).
static void WriteIco(string path, Bitmap master, int[] sizes)
{
    var images = sizes.Select(size =>
    {
        using var bitmap = Resize(master, size);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return (Size: size, Data: stream.ToArray());
    }).ToList();

    using var file = File.Create(path);
    using var w = new BinaryWriter(file);
    w.Write((ushort)0);              // réservé
    w.Write((ushort)1);              // type : icône
    w.Write((ushort)images.Count);
    var offset = 6 + 16 * images.Count;
    foreach (var (size, data) in images)
    {
        w.Write((byte)(size >= 256 ? 0 : size));   // 0 signifie 256
        w.Write((byte)(size >= 256 ? 0 : size));
        w.Write((byte)0);            // pas de palette
        w.Write((byte)0);
        w.Write((ushort)1);          // plans
        w.Write((ushort)32);         // bits par pixel
        w.Write(data.Length);
        w.Write(offset);
        offset += data.Length;
    }
    foreach (var (_, data) in images)
        w.Write(data);
}
