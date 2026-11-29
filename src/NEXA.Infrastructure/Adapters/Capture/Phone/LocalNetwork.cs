using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace NEXA.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Finds the address that other devices in the local network can use to reach this PC.
/// </summary>
internal static class LocalNetwork
{
    /// <summary>
    /// Finds the address of this PC.
    /// </summary>
    /// <returns>A private IPv4 address, or <c>null</c> if this PC is not connected to a local network.</returns>
    public static IPAddress? FindAddress()
    {
        return SelectAddress(
            from adapter in NetworkInterface.GetAllNetworkInterfaces()
            where adapter.OperationalStatus == OperationalStatus.Up
            let properties = adapter.GetIPProperties()
            from address in properties.UnicastAddresses
            select new Candidate(
                address.Address,
                adapter.NetworkInterfaceType,
                properties.GatewayAddresses.Any(gateway => !gateway.Address.Equals(IPAddress.Any))));
    }

    /// <summary>
    /// Selects the first suitable address.
    /// <list type="bullet">
    /// <item>Virtual networks, such as those of WSL and Hyper-V, usually have no gateway.</item>
    /// <item>A phone cannot use VPN connections of this PC.</item>
    /// <item>A public address would make the receiver reachable from the internet.</item>
    /// </list>
    /// </summary>
    /// <param name="candidates">All addresses of this PC.</param>
    /// <returns>The selected address, or <c>null</c> if none is suitable.</returns>
    public static IPAddress? SelectAddress(IEnumerable<Candidate> candidates)
    {
        return candidates
            .Where(candidate => candidate.HasGateway
                && candidate.AdapterType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.Wireless80211
                && IsPrivate(candidate.Address))
            .Select(candidate => candidate.Address)
            .FirstOrDefault();
    }

    private static bool IsPrivate(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
        {
            return false;
        }

        byte[] bytes = address.GetAddressBytes();
        return bytes[0] switch
        {
            10 => true,
            172 => bytes[1] is >= 16 and <= 31,
            192 => bytes[1] == 168,
            _ => false
        };
    }

    /// <summary>
    /// An address of this PC together with its network adapter.
    /// </summary>
    /// <param name="Address">The address.</param>
    /// <param name="AdapterType">The type of the network adapter.</param>
    /// <param name="HasGateway">Whether the network has a router.</param>
    public readonly record struct Candidate(IPAddress Address, NetworkInterfaceType AdapterType, bool HasGateway);
}
