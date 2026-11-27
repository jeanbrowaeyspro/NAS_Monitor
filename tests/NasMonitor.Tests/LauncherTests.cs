using NasMonitor.Launcher;

namespace NasMonitor.Tests;

/// <summary>Lanceur : ligne de commande transmise, application extraite, runtime .NET trouvé.</summary>
public class LauncherTests
{
    [Theory]
    [InlineData("\"C:\\Mes outils\\NAS_Monitor.exe\" /demarrage", "/demarrage")]
    [InlineData("C:\\Outils\\NAS_Monitor.exe /demarrage", "/demarrage")]
    [InlineData("\"C:\\Mes outils\\NAS_Monitor.exe\"", "")]
    [InlineData("NAS_Monitor.exe", "")]
    public void Le_nom_du_lanceur_est_retire_de_la_ligne_de_commande(string line, string expected) =>
        Assert.Equal(expected, CommandLine.Arguments(line));

    [Fact]
    public void L_application_recoit_le_chemin_du_lanceur_et_ses_arguments()
    {
        var line = CommandLine.ForApp("C:\\Mes outils\\NAS_Monitor.exe", "\"C:\\Mes outils\\NAS_Monitor.exe\" /demarrage");
        Assert.Equal("/lanceur \"C:\\Mes outils\\NAS_Monitor.exe\" /demarrage", line);

        var args = AppArguments.Parse(["/lanceur", "C:\\Mes outils\\NAS_Monitor.exe", "/DEMARRAGE"]);
        Assert.Equal(new AppArguments(true, "C:\\Mes outils\\NAS_Monitor.exe"), args);
        Assert.Equal(new AppArguments(false, null), AppArguments.Parse(["/lanceur"]));
    }

    [Fact]
    public void L_application_n_est_reecrite_que_si_elle_a_change()
    {
        var path = Path.Combine(Fixtures.NewFolder(), "app", AppPaths.AppFileName);
        Assert.True(EmbeddedApp.Extract([1, 2, 3], path));
        Assert.False(EmbeddedApp.Extract([1, 2, 3], path));
        Assert.True(EmbeddedApp.IsUpToDate(path, [1, 2, 3]));
        Assert.True(EmbeddedApp.Extract([1, 2, 4], path));
        Assert.Equal(new byte[] { 1, 2, 4 }, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Theory]
    [InlineData("10.0.1", true)]
    [InlineData("10.0.0-rc.2.25502.107", true)]
    [InlineData("9.0.10", false)]
    [InlineData("11.0.0", false)]
    public void Seul_le_runtime_bureau_10_convient(string version, bool expected)
    {
        var root = Fixtures.NewFolder();
        Directory.CreateDirectory(Path.Combine(root, "shared", RuntimeCheck.Framework, version));
        Directory.CreateDirectory(Path.Combine(root, "shared", "Microsoft.NETCore.App", "10.0.1"));
        Assert.Equal(expected, RuntimeCheck.HasFramework(root));
        Assert.Equal(expected, RuntimeCheck.IsInstalled([Path.Combine(root, "absent"), root]));
    }
}
