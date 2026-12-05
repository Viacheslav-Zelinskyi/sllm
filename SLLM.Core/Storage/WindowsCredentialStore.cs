using SLLM.Core.Interfaces;
using SLLM.Core.Interop.Windows;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace SLLM.Core.Storage;

[SupportedOSPlatform("windows")]
public class WindowsCredentialStore : ICredentialStore
{
    private const string Prefix = "SLLM/";

    public string? Get(string credentialId)
    {
        if (!WinCred.CredRead(
            GetTargetName(credentialId),
            WinCred.CredentialTypeGeneric,
            0,
            out var pointer))
        {
            int error = Marshal.GetLastWin32Error();

            if (error == WinCred.ErrorNotFound)
            {
                return null;
            }

            throw new Win32Exception(error);
        }

        try
        {
            var credential =
                Marshal.PtrToStructure<WinCred.Credential>(
                    pointer);

            var bytes = new byte[credential.CredentialBlobSize];

            try
            {
                Marshal.Copy(
                    credential.CredentialBlob,
                    bytes,
                    0,
                    bytes.Length);

                return Encoding.UTF8.GetString(bytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        finally
        {
            WinCred.CredFree(pointer);
        }
    }

    public void Set(string credentialId, string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        byte[] bytes = Encoding.UTF8.GetBytes(secret);

        IntPtr pointer = IntPtr.Zero;

        try
        {
            if (bytes.Length > WinCred.MaxCredentialBlobSize)
            {
                throw new ArgumentException(
                    "Credential exceeds Windows storage limit.",
                    nameof(secret));
            }

            pointer = Marshal.AllocHGlobal(bytes.Length);

            Marshal.Copy(
                bytes, 0, pointer, bytes.Length);

            var credential = new WinCred.Credential
            {
                Type = WinCred.CredentialTypeGeneric,
                TargetName = GetTargetName(credentialId),
                CredentialBlob = pointer,
                CredentialBlobSize = (uint)bytes.Length,
                Persist = WinCred.PersistLocalMachine,
                UserName = "SLLM"
            };

            if (!WinCred.CredWrite(ref credential, 0))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);

            if (pointer != IntPtr.Zero)
            {
                for (int i = 0; i < bytes.Length; i++)
                {
                    Marshal.WriteByte(pointer, i, 0);
                }

                Marshal.FreeHGlobal(pointer);
            }
        }
    }

    public bool Remove(string credentialId)
    {
        if (WinCred.CredDelete(
            GetTargetName(credentialId),
            WinCred.CredentialTypeGeneric,
            0))
        {
            return true;
        }

        int error = Marshal.GetLastWin32Error();

        if (error == WinCred.ErrorNotFound)
        {
            return false;
        }

        throw new Win32Exception(error);
    }

    private static string GetTargetName(string credentialId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            credentialId);

        return $"{Prefix}{credentialId}";
    }
}