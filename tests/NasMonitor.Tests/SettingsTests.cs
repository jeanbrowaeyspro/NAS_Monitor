using NasMonitor.Nas;

namespace NasMonitor.Tests;

/// <summary>Réglages, mot de passe chiffré, installation, reprise de la version Python et désinstallation.</summary>
public class SettingsTests
{
    [Fact]
    public void Le_mot_de_passe_n_est_jamais_ecrit_en_clair()
    {
        var path = Path.Combine(Fixtures.NewFolder(), "settings.json");
        var settings = new AppSettings { NasIp = "192.168.1.50", DsmPassword = "MotDePasse!", DsmDeviceId = "Appareil" };
        settings.Save(path);

        var json = File.ReadAllText(path);
        Assert.DoesNotContain("MotDePasse!", json);
        Assert.DoesNotContain("Appareil", json);
        Assert.Contains("\"nas_ip\"", json);

        var loaded = AppSettings.Load(path);
        Assert.Equal("MotDePasse!", loaded.DsmPassword);
        Assert.Equal("Appareil", loaded.DsmDeviceId);
        Assert.Equal("", Secret.Unprotect("illisible"));
    }

    [Fact]
    public void Un_fichier_de_reglages_absent_ou_corrompu_donne_les_valeurs_par_defaut()
    {
        var path = Path.Combine(Fixtures.NewFolder(), "settings.json");
        Assert.Equal(AppSettings.DefaultPort, AppSettings.Load(path).DsmPort);
        File.WriteAllText(path, "{ corrompu");
        Assert.Equal(AppSettings.DefaultInterval, AppSettings.Load(path).PingInterval);
    }

    [Fact]
    public void L_installation_copie_le_lanceur_et_applique_les_options()
    {
        var paths = Fixtures.NewPaths();
        var registry = new FakeRegistry();
        var setup = new Setup(paths, registry, new FakeShortcuts());
        var source = Path.Combine(Fixtures.NewFolder(), AppPaths.LauncherFileName);
        File.WriteAllText(source, "lanceur");

        var settings = new AppSettings { RunAtStartup = true, DesktopShortcut = true, StartMenuShortcut = false };
        setup.Install(source, settings);

        Assert.True(setup.IsInstalled);
        Assert.Equal($"\"{paths.InstalledLauncher}\" /demarrage", registry.GetString(Setup.RunPath, Setup.RunValue));
        Assert.Equal(paths.InstalledLauncher, File.ReadAllText(paths.DesktopShortcut));
        Assert.False(File.Exists(paths.StartMenuShortcut));
        Assert.True(File.Exists(paths.SettingsFile));

        settings.RunAtStartup = false;
        settings.DesktopShortcut = false;
        setup.Apply(settings);
        Assert.Null(registry.GetString(Setup.RunPath, Setup.RunValue));
        Assert.False(File.Exists(paths.DesktopShortcut));
    }

    [Fact]
    public void La_configuration_Python_n_est_reprise_qu_une_fois_et_son_demarrage_est_retire()
    {
        var paths = Fixtures.NewPaths();
        var registry = new FakeRegistry();
        registry.SetString(Setup.RunPath, LegacyConfig.LegacyRunValue, "pythonw nas_monitor.py");
        var setup = new Setup(paths, registry, new FakeShortcuts());
        var folder = Fixtures.NewFolder();
        File.WriteAllText(Path.Combine(folder, LegacyConfig.FileName), NasTests.LegacyFile("""{"nas_ip":"192.168.1.50","dsm_password":"secret"}"""));

        var settings = new AppSettings();
        Assert.True(setup.ImportLegacy(settings, [null, "", folder]));
        Assert.Equal("192.168.1.50", settings.NasIp);
        Assert.Equal("secret", settings.DsmPassword);
        Assert.True(settings.LegacyImported);
        Assert.Null(registry.GetString(Setup.RunPath, LegacyConfig.LegacyRunValue));
        Assert.True(AppSettings.Load(paths.SettingsFile).LegacyImported);

        settings.NasIp = "10.0.0.1";
        Assert.False(setup.ImportLegacy(settings, [folder]));
        Assert.Equal("10.0.0.1", settings.NasIp);
    }

    [Fact]
    public void La_desinstallation_retire_tout_sauf_le_journal()
    {
        var paths = Fixtures.NewPaths();
        var registry = new FakeRegistry();
        var setup = new Setup(paths, registry, new FakeShortcuts());
        var source = Path.Combine(Fixtures.NewFolder(), AppPaths.LauncherFileName);
        File.WriteAllText(source, "lanceur");
        setup.Install(source, new AppSettings { RunAtStartup = true, DesktopShortcut = true });

        var deletion = setup.Uninstall();

        Assert.Empty(registry.Values);
        Assert.False(File.Exists(paths.DesktopShortcut));
        Assert.False(File.Exists(paths.StartMenuShortcut));
        Assert.False(Directory.Exists(Path.GetDirectoryName(paths.SettingsFile)));
        Assert.NotNull(deletion);
        Assert.Contains(paths.InstallDir, deletion.Arguments);
        Assert.True(deletion.CreateNoWindow);

        Directory.Delete(paths.InstallDir, recursive: true);
        Assert.Null(setup.Uninstall());
    }
}
