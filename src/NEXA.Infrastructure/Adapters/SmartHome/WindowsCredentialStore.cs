using System;
using System.Runtime.InteropServices;
using System.Text;
using NEXA.Application.Abstractions;

namespace NEXA.Infrastructure.Adapters.SmartHome;

/// <summary>
/// Reads logins from the Windows Credential Manager ("Anmeldeinformationsverwaltung"). Windows keeps them encrypted
/// for the user, so no password is in <c>appsettings.json</c>. A login is added there as a generic credential.
/// </summary>
public sealed partial class WindowsCredentialStore : ICredentialStore
{
    private const int GenericCredential = 1;

    /// <inheritdoc />
    public (string UserName, string Password)? Read(string target)
    {
        if (!CredRead(target, GenericCredential, 0, out IntPtr pointer))
        {
            return null;
        }

        try
        {
            Credential credential = Marshal.PtrToStructure<Credential>(pointer);
            string userName = Marshal.PtrToStringUni(credential.UserName) ?? string.Empty;
            string password = credential.BlobSize == 0
                ? string.Empty
                : Encoding.Unicode.GetString(GetBytes(credential.Blob, credential.BlobSize));
            return (userName, password);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    private static byte[] GetBytes(IntPtr blob, int size)
    {
        byte[] bytes = new byte[size];
        Marshal.Copy(blob, bytes, 0, size);
        return bytes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public long LastWritten;
        public int BlobSize;
        public IntPtr Blob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredRead(string target, int type, int flags, out IntPtr credential);

    [LibraryImport("advapi32.dll")]
    private static partial void CredFree(IntPtr buffer);
}
