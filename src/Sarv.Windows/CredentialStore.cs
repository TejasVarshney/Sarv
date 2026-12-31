using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Sarv.Core.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security.Credentials;

namespace Sarv.Windows;

/// <summary>Keeps secrets in Windows Credential Manager, which encrypts them for this user of this PC.</summary>
/// <param name="prefix">Before every name, so that people can see in Credential Manager whose they are.</param>
public sealed class CredentialStore(string prefix = "Sarv/") : ISecretStore
{
    public bool Has(string name) => Read(name) is not null;

    public unsafe string? Read(string name)
    {
        if (!PInvoke.CredRead(prefix + name, CRED_TYPE.CRED_TYPE_GENERIC, out var found))
        {
            return Marshal.GetLastPInvokeError() == (int)WIN32_ERROR.ERROR_NOT_FOUND ? null : throw Failure("read");
        }

        using (found)
        {
            var credential = (CREDENTIALW*)found.DangerousGetHandle();
            var bytes = new Span<byte>(credential->CredentialBlob, (int)credential->CredentialBlobSize);
            var secret = Encoding.Unicode.GetString(bytes);
            CryptographicOperations.ZeroMemory(bytes);
            return secret;
        }
    }

    public unsafe void Write(string name, string secret)
    {
        var bytes = Encoding.Unicode.GetBytes(secret);
        try
        {
            fixed (char* target = prefix + name)
            fixed (char* user = Environment.UserName)
            fixed (byte* blob = bytes)
            {
                var credential = new CREDENTIALW
                {
                    Type = CRED_TYPE.CRED_TYPE_GENERIC,
                    Persist = CRED_PERSIST.CRED_PERSIST_LOCAL_MACHINE,
                    TargetName = target,
                    UserName = user,
                    CredentialBlob = blob,
                    CredentialBlobSize = (uint)bytes.Length,
                };
                if (!PInvoke.CredWrite(credential, 0))
                {
                    throw Failure("keep");
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public void Delete(string name)
    {
        if (!PInvoke.CredDelete(prefix + name, CRED_TYPE.CRED_TYPE_GENERIC) && Marshal.GetLastPInvokeError() != (int)WIN32_ERROR.ERROR_NOT_FOUND)
        {
            throw Failure("delete");
        }
    }

    /// <summary>Says what failed, never which secret.</summary>
    private static Win32Exception Failure(string doing) =>
        new(Marshal.GetLastPInvokeError(), $"Windows Credential Manager could not {doing} a key (error {Marshal.GetLastPInvokeError()}).");
}
