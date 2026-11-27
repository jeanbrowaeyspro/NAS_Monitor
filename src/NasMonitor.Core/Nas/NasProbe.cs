using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace NasMonitor.Nas;

/// <summary>Présence du NAS sur le réseau (ping ICMP) et lecture de son adresse MAC dans le cache ARP de Windows.</summary>
public interface INasProbe
{
    Task<bool> PingAsync(string host, TimeSpan timeout);

    /// <summary>Adresse MAC du NAS (AA:BB:CC:DD:EE:FF), null s'il ne répond pas.</summary>
    Task<string?> FindMacAsync(string host);
}

public sealed class NasProbe : INasProbe
{
    /// <summary>Délai d'un ping de surveillance.</summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromMilliseconds(1800);

    public async Task<bool> PingAsync(string host, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(host))
            return false;
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host.Trim(), timeout).ConfigureAwait(false);
            return reply.Status == IPStatus.Success;
        }
        catch (Exception exc) when (exc is PingException or SocketException or ArgumentException)
        {
            Log.Warning($"Ping de {host} impossible : {exc.GetBaseException().Message}");
            return false;
        }
    }

    /// <summary>
    /// Ping préalable pour créer ou rafraîchir l'entrée du cache ARP, puis requête ARP (SendARP) sur l'adresse IPv4 :
    /// le NAS doit être allumé.
    /// </summary>
    public async Task<string?> FindMacAsync(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return null;
        await PingAsync(host, TimeSpan.FromMilliseconds(800)).ConfigureAwait(false);
        try
        {
            var address = (await Dns.GetHostAddressesAsync(host.Trim()).ConfigureAwait(false))
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            if (address is null)
                return null;
            return await Task.Run(() => SendArp(address)).ConfigureAwait(false);
        }
        catch (SocketException exc)
        {
            Log.Warning($"Adresse de {host} introuvable : {exc.Message}");
            return null;
        }
    }

    private static string? SendArp(IPAddress address)
    {
        var mac = new byte[6];
        var length = mac.Length;
#pragma warning disable CS0618 // Address (entier) : seule forme acceptée par SendARP pour une adresse IPv4.
        var destination = (int)address.Address;
#pragma warning restore CS0618
        var result = SendARP(destination, 0, mac, ref length);
        if (result != 0 || length != 6 || mac.All(b => b == 0))
        {
            Log.Info($"Adresse MAC de {address} introuvable (SendARP {result})");
            return null;
        }
        return MacAddress.Format(mac);
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern int SendARP(int destination, int source, byte[] macAddress, ref int length);
}
