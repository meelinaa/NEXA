using System.Net;
using System.Net.NetworkInformation;
using NEXA.Infrastructure.Adapters.Capture.Phone;
using Xunit;
using static NEXA.Infrastructure.Adapters.Capture.Phone.LocalNetwork;

namespace NEXA.Tests.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Unit tests for <see cref="LocalNetwork"/>.
/// </summary>
public class LocalNetworkTests
{
    [Theory]
    [InlineData("10.0.0.5")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.254")]
    [InlineData("192.168.178.20")]
    public void PrivateAddresses_AreSuitable(string address)
    {
        Assert.Equal(IPAddress.Parse(address), SelectAddress([Create(address)]));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.10.20")] // Used when no router assigns an address
    [InlineData("172.15.0.1")]
    [InlineData("172.32.0.1")]
    [InlineData("192.169.0.1")]
    [InlineData("100.64.0.1")]
    [InlineData("8.8.8.8")]
    [InlineData("fe80::1")]
    [InlineData("fd00::1")]
    public void OtherAddresses_AreNotSuitable(string address)
    {
        Assert.Null(SelectAddress([Create(address)]));
    }

    [Theory]
    [InlineData(NetworkInterfaceType.Ethernet, true, true)]
    [InlineData(NetworkInterfaceType.GigabitEthernet, true, true)]
    [InlineData(NetworkInterfaceType.Wireless80211, true, true)]
    [InlineData(NetworkInterfaceType.Ethernet, false, false)] // For example, the virtual network of WSL
    [InlineData(NetworkInterfaceType.Ppp, true, false)]
    [InlineData(NetworkInterfaceType.Tunnel, true, false)]
    [InlineData(NetworkInterfaceType.Loopback, true, false)]
    public void OnlyRealNetworksWithARouter_AreSuitable(NetworkInterfaceType type, bool hasGateway, bool isSuitable)
    {
        IPAddress? address = SelectAddress([Create("192.168.1.2", type, hasGateway)]);

        Assert.Equal(isSuitable, address != null);
    }

    [Fact]
    public void UnsuitableAddresses_AreSkipped()
    {
        IPAddress? address = SelectAddress(
        [
            Create("127.0.0.1", NetworkInterfaceType.Loopback),
            Create("172.20.0.1", hasGateway: false),
            Create("fe80::1"),
            Create("192.168.1.2"),
            Create("192.168.1.3")
        ]);

        Assert.Equal(IPAddress.Parse("192.168.1.2"), address);
    }

    [Fact]
    public void WithoutAnyNetwork_ReturnsNull()
    {
        Assert.Null(SelectAddress([]));
    }

    private static Candidate Create(
        string address,
        NetworkInterfaceType type = NetworkInterfaceType.Ethernet,
        bool hasGateway = true)
    {
        return new Candidate(IPAddress.Parse(address), type, hasGateway);
    }
}
