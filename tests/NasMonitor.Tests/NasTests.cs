using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using NasMonitor.Nas;

namespace NasMonitor.Tests;

/// <summary>Adresse MAC, réveil réseau, état confirmé, réponses DSM et configuration de la version Python.</summary>
public class NasTests
{
    [Theory]
    [InlineData("00:11:32:aa:bb:cc")]
    [InlineData("00-11-32-AA-BB-CC")]
    [InlineData("001132AABBCC")]
    [InlineData(" 00:11:32:AA:BB:CC ")]
    public void Une_adresse_MAC_se_saisit_avec_ou_sans_separateurs(string text) =>
        Assert.Equal("00:11:32:AA:BB:CC", MacAddress.Format(MacAddress.Parse(text)!));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("00:11:32:AA:BB")]
    [InlineData("00:11:32:AA:BB:CG")]
    public void Une_adresse_MAC_invalide_est_refusee(string? text) => Assert.False(MacAddress.IsValid(text));

    [Fact]
    public void Le_paquet_magique_contient_six_FF_puis_seize_fois_la_MAC()
    {
        var packet = WakeOnLan.MagicPacket("00:11:32:AA:BB:CC")!;
        Assert.Equal(102, packet.Length);
        Assert.All(packet[..6], b => Assert.Equal(0xFF, b));
        for (var i = 0; i < 16; i++)
            Assert.Equal(new byte[] { 0x00, 0x11, 0x32, 0xAA, 0xBB, 0xCC }, packet[(6 + i * 6)..(12 + i * 6)]);
        Assert.Null(WakeOnLan.MagicPacket("pas une MAC"));
    }

    [Fact]
    public void La_diffusion_d_un_reseau_complete_l_adresse_par_le_masque() =>
        Assert.Equal(IPAddress.Parse("192.168.1.255"), WakeOnLan.Broadcast(IPAddress.Parse("192.168.1.17"), IPAddress.Parse("255.255.255.0")));

    [Fact]
    public void L_etat_n_est_confirme_qu_apres_plusieurs_pings_identiques()
    {
        var status = new NasStatus();
        Assert.False(status.Report(true));
        Assert.False(status.Report(true));
        Assert.False(status.Report(true));
        Assert.Equal(NasState.Online, status.State);

        // Un ping perdu ne change rien, deux de suite font passer hors ligne (notification).
        Assert.False(status.Report(false));
        Assert.False(status.Report(true));
        Assert.False(status.Report(false));
        Assert.Equal(NasState.Online, status.State);
        Assert.True(status.Report(false));
        Assert.Equal(NasState.Offline, status.State);

        status.Reset();
        Assert.Equal(NasState.Unknown, status.State);
        Assert.False(status.Report(false));
        Assert.False(status.Report(false));
        Assert.Equal(NasState.Offline, status.State);
    }

    [Fact]
    public void La_connexion_DSM_donne_la_session_et_le_jeton_d_appareil()
    {
        var session = DsmClient.ParseLogin(JsonNode.Parse("""{"success":true,"data":{"sid":"S1","synotoken":"T1","did":"D1"}}"""));
        Assert.Equal(new DsmSession("S1", "T1", "D1"), session);
    }

    [Theory]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(406)]
    public void Les_codes_de_double_authentification_demandent_le_code(int code) =>
        Assert.Throws<DsmOtpRequiredException>(() => DsmClient.ParseLogin(JsonNode.Parse($$$"""{"success":false,"error":{"code":{{{code}}}}}""")));

    [Fact]
    public void Un_refus_de_connexion_donne_un_message_clair()
    {
        var error = Assert.Throws<DsmException>(() => DsmClient.ParseLogin(JsonNode.Parse("""{"success":false,"error":{"code":400}}""")));
        Assert.Equal("Connexion à DSM refusée (code 400) : Identifiant ou mot de passe incorrect.", error.Message);
        Assert.Equal("Erreur inconnue.", DsmClient.LoginError(999));
    }

    [Fact]
    public void Une_machine_virtuelle_en_marche_empeche_l_extinction()
    {
        DsmClient.CheckShutdown(JsonNode.Parse("""{"success":true}"""));
        Assert.Throws<DsmVmRunningException>(() => DsmClient.CheckShutdown(
            JsonNode.Parse("""{"success":false,"error":{"code":117,"errors":{"runningTasks":["vm_running"]}}}""")));
        var refused = Assert.Throws<DsmException>(() => DsmClient.CheckShutdown(JsonNode.Parse("""{"success":false,"error":{"code":105}}""")));
        Assert.IsNotType<DsmVmRunningException>(refused);
    }

    [Fact]
    public void L_occupation_des_disques_vient_des_recapitulatifs_sans_nom()
    {
        var data = JsonNode.Parse("""
            {"volumes":[
              {"id":"volume_1","size":{"total":"1000","used":"420"}},
              {"size":{"total":"1000","used":"420"}},
              {"size":{"total":"2000","used":"500"}},
              {"total_size":100,"used_size":100}
            ]}
            """);
        Assert.Equal(["42%", "25%"], DsmClient.ExtractVolumeUsage(data));
    }

    [Fact]
    public void Un_jeton_Fernet_se_dechiffre_et_refuse_une_signature_alteree()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var token = Fernet.Encrypt(key, "bonjour"u8.ToArray(), RandomNumberGenerator.GetBytes(16), 1_700_000_000);
        Assert.Equal("bonjour", Encoding.UTF8.GetString(Fernet.Decrypt(key, token)));

        var altered = token[..^6] + (token[^6] == 'A' ? 'B' : 'A') + token[^5..];
        Assert.Throws<CryptographicException>(() => Fernet.Decrypt(key, altered));
    }

    [Fact]
    public void La_configuration_de_la_version_Python_est_reprise()
    {
        var folder = Fixtures.NewFolder();
        var path = Path.Combine(folder, LegacyConfig.FileName);
        File.WriteAllText(path, LegacyFile("""
            {"nas_ip":" 192.168.1.50 ","nas_mac":"00-11-32-aa-bb-cc","dsm_port":"5000","dsm_use_https":false,
             "dsm_user":"admin","dsm_password":"secret","dsm_device_id":"D1","ping_interval":2,"start_with_windows":true}
            """));

        var settings = new AppSettings();
        LegacyConfig.Read(path)!.ApplyTo(settings);

        Assert.Equal("192.168.1.50", settings.NasIp);
        Assert.Equal("00:11:32:AA:BB:CC", settings.NasMac);
        Assert.Equal(5000, settings.DsmPort);
        Assert.False(settings.DsmUseHttps);
        Assert.Equal("admin", settings.DsmUser);
        Assert.Equal("secret", settings.DsmPassword);
        Assert.Equal("D1", settings.DsmDeviceId);
        Assert.Equal(AppSettings.MinimumInterval, settings.PingInterval);
        Assert.True(settings.RunAtStartup);
    }

    [Fact]
    public void Une_configuration_Python_illisible_est_ignoree()
    {
        var path = Path.Combine(Fixtures.NewFolder(), LegacyConfig.FileName);
        Assert.Null(LegacyConfig.Read(path));
        File.WriteAllText(path, "pas un jeton");
        Assert.Null(LegacyConfig.Read(path));
    }

    /// <summary>Fichier chiffré comme par la version Python (clé PBKDF2 de son secret fixe).</summary>
    internal static string LegacyFile(string json)
    {
        var key = Rfc2898DeriveBytes.Pbkdf2("NasMonitor-DS225plus-static-app-key-v1"u8.ToArray(),
                                            "nas-monitor-fixed-salt-2024"u8.ToArray(), 200_000, HashAlgorithmName.SHA256, 32);
        return Fernet.Encrypt(key, Encoding.UTF8.GetBytes(json), RandomNumberGenerator.GetBytes(16), 1_700_000_000);
    }
}
