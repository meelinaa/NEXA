using System;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using NEXA.Infrastructure.Adapters.Capture.Phone;
using Xunit;

namespace NEXA.Tests.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Unit tests for <see cref="PhoneCertificate"/>. Browsers check all of these values.
/// </summary>
public class PhoneCertificateTests
{
    private static readonly IPAddress Address = IPAddress.Parse("192.168.1.2");
    private static readonly DateTimeOffset Now = new(2030, 5, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Certificate_IsOnlyValidForThisAddressAndForServers()
    {
        using X509Certificate2 certificate = PhoneCertificate.Create(Address, Now);

        Assert.True(certificate.HasPrivateKey);
        Assert.True(certificate.MatchesHostname("192.168.1.2"));
        Assert.False(certificate.MatchesHostname("192.168.1.3"));
        Assert.False(certificate.MatchesHostname("example.com"));
        Assert.False(certificate.Extensions.OfType<X509BasicConstraintsExtension>().Single().CertificateAuthority);

        OidCollection usages = certificate.Extensions.OfType<X509EnhancedKeyUsageExtension>().Single().EnhancedKeyUsages;
        Assert.Equal("1.3.6.1.5.5.7.3.1", Assert.Single(usages.Cast<Oid>()).Value); // Server authentication
    }

    [Fact]
    public void Certificate_IsOnlyValidForAShortTime()
    {
        using X509Certificate2 certificate = PhoneCertificate.Create(Address, Now);

        Assert.Equal(Now.AddDays(-1).UtcDateTime, certificate.NotBefore.ToUniversalTime());
        Assert.Equal(Now.AddDays(7).UtcDateTime, certificate.NotAfter.ToUniversalTime());
    }

    [Fact]
    public void EveryCertificate_HasItsOwnKey()
    {
        using X509Certificate2 first = PhoneCertificate.Create(Address, Now);
        using X509Certificate2 second = PhoneCertificate.Create(Address, Now);

        Assert.NotEqual(first.GetPublicKey(), second.GetPublicKey());
    }
}
