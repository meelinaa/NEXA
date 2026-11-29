using System;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace NEXA.Infrastructure.Adapters.Capture.Phone;

/// <summary>
/// Creates the certificate for the HTTPS connection to the phone. Browsers only allow websites to use the camera over HTTPS.
/// <para>
/// No official authority issues certificates for addresses in a local network, so NEXA signs it itself. The browser
/// shows a warning because of this. A new certificate is created every time the receiver starts.
/// </para>
/// </summary>
internal static class PhoneCertificate
{
    private const string ServerAuthentication = "1.3.6.1.5.5.7.3.1";

    /// <summary>
    /// Creates a new certificate.
    /// </summary>
    /// <param name="address">The address of this PC in the local network.</param>
    /// <param name="now">The current time.</param>
    /// <returns>The certificate with its private key. Disposing it also deletes the key.</returns>
    public static X509Certificate2 Create(IPAddress address, DateTimeOffset now)
    {
        using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        CertificateRequest request = new("CN=NEXA phone camera", key, HashAlgorithmName.SHA256);

        SubjectAlternativeNameBuilder names = new();
        names.AddIpAddress(address);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(ServerAuthentication)], critical: false));

        // The clock of the phone may be slightly different
        using X509Certificate2 certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(7));

        // Windows cannot use a key that only exists in memory for a server, so the certificate is exported and loaded again
        byte[] exported = certificate.Export(X509ContentType.Pkcs12);
        try
        {
            return X509CertificateLoader.LoadPkcs12(exported, password: null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(exported);
        }
    }
}
