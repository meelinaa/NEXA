namespace NEXA.Application.Abstractions;

/// <summary>
/// What another device needs to connect to NEXA and send frames.
/// </summary>
/// <param name="Url">The address that the device has to open. It contains the access code and must not be logged.</param>
/// <param name="CertificateFingerprint">
/// The SHA-256 fingerprint of the certificate as 64 hexadecimal digits. If the device shows a different one, someone
/// is intercepting the connection.
/// </param>
public sealed record ConnectInfo(string Url, string CertificateFingerprint)
{
    /// <summary>
    /// Returns only the name of the type. By default, the text would also contain the access code.
    /// </summary>
    /// <returns>The name of the type.</returns>
    public override string ToString()
    {
        return nameof(ConnectInfo);
    }
}
