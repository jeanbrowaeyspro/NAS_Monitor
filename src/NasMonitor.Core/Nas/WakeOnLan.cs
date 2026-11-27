using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NasMonitor.Nas;

/// <summary>
/// Réveil du NAS par le réseau : paquet magique (6 octets FF puis 16 fois l'adresse MAC) envoyé en diffusion. Le NAS
/// éteint n'a plus d'adresse IP joignable, seule sa MAC le désigne.
/// </summary>
public static class WakeOnLan
{
    public static readonly int[] Ports = [9, 7];
    private const int Passes = 3;
    private static readonly TimeSpan PassDelay = TimeSpan.FromMilliseconds(200);

    /// <summary>Paquet magique de l'adresse MAC, null si elle n'est pas valide.</summary>
    public static byte[]? MagicPacket(string mac)
    {
        var bytes = MacAddress.Parse(mac);
        if (bytes is null)
            return null;
        var packet = new byte[6 + 16 * 6];
        Array.Fill(packet, (byte)0xFF, 0, 6);
        for (var i = 0; i < 16; i++)
            bytes.CopyTo(packet, 6 + i * 6);
        return packet;
    }

    /// <summary>Adresse de diffusion d'un réseau IPv4 : adresse OU complément du masque.</summary>
    public static IPAddress Broadcast(IPAddress address, IPAddress mask)
    {
        var ip = address.GetAddressBytes();
        var bits = mask.GetAddressBytes();
        for (var i = 0; i < ip.Length; i++)
            ip[i] = (byte)(ip[i] | ~bits[i]);
        return new IPAddress(ip);
    }

    /// <summary>
    /// Diffusion générale et diffusion de chaque réseau local actif (souvent mieux relayée par les commutateurs que la
    /// diffusion générale seule).
    /// </summary>
    public static IReadOnlyCollection<IPAddress> BroadcastAddresses()
    {
        var addresses = new HashSet<IPAddress> { IPAddress.Broadcast };
        foreach (var network in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;
            foreach (var unicast in network.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily == AddressFamily.InterNetwork && unicast.IPv4Mask is { } mask
                    && !mask.Equals(IPAddress.Any))
                    addresses.Add(Broadcast(unicast.Address, mask));
            }
        }
        return addresses;
    }

    /// <summary>Envoie le paquet magique 3 fois, à 200 ms d'écart, sur toutes les diffusions et ports 9 et 7.</summary>
    /// <returns>Vrai si au moins un envoi a réussi.</returns>
    public static async Task<bool> SendAsync(string mac)
    {
        var packet = MagicPacket(mac) ?? throw new ArgumentException(L.T("The MAC address is not valid."), nameof(mac));
        var targets = BroadcastAddresses().SelectMany(a => Ports.Select(p => new IPEndPoint(a, p))).ToList();
        using var socket = new UdpClient { EnableBroadcast = true };
        var sent = false;
        for (var pass = 0; pass < Passes; pass++)
        {
            foreach (var target in targets)
            {
                try
                {
                    await socket.SendAsync(packet, target).ConfigureAwait(false);
                    sent = true;
                }
                catch (SocketException exc)
                {
                    Log.Warning($"Réveil vers {target} impossible : {exc.Message}");
                }
            }
            await Task.Delay(PassDelay).ConfigureAwait(false);
        }
        Log.Info($"Paquet magique envoyé à {mac} sur {string.Join(", ", targets)}");
        return sent;
    }
}
