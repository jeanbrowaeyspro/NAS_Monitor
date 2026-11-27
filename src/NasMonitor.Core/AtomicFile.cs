using System.Text;

namespace NasMonitor;

/// <summary>
/// Écriture atomique d'un fichier : contenu écrit dans &lt;fichier&gt;.tmp puis renommé, jamais de fichier à moitié écrit
/// lu par un autre processus. Dossier parent créé au besoin.
/// </summary>
public static class AtomicFile
{
    private const string TemporarySuffix = ".tmp";

    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Écrit un texte en UTF-8 sans BOM.</summary>
    public static void WriteAllText(string path, string text, bool overwrite = true) =>
        Write(path, overwrite, temporary => File.WriteAllText(temporary, text, Utf8));

    public static void WriteAllBytes(string path, byte[] bytes) =>
        Write(path, overwrite: true, temporary => File.WriteAllBytes(temporary, bytes));

    /// <summary>Copie un fichier. Sans écrasement, une destination existante lève IOException.</summary>
    public static void Copy(string source, string path, bool overwrite = true) =>
        Write(path, overwrite, temporary => File.Copy(source, temporary, overwrite: true));

    private static void Write(string path, bool overwrite, Action<string> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + TemporarySuffix;
        write(temporary);
        try
        {
            File.Move(temporary, path, overwrite);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }
}
