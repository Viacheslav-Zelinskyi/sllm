using SLLM.Core.Interfaces;
using SLLM.Core.Interop.Linux;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SLLM.Core.Storage;

[SupportedOSPlatform("linux")]
public class LinuxCredentialStore : ICredentialStore
{
    private const string ApplicationName = "SLLM";
    private const string Collection = "default";

    private static readonly IntPtr GLibHandle =
        NativeLibrary.Load("libglib-2.0.so.0");

    private static readonly IntPtr StringHash =
        NativeLibrary.GetExport(GLibHandle, "g_str_hash");

    private static readonly IntPtr StringEqual =
        NativeLibrary.GetExport(GLibHandle, "g_str_equal");

    private static readonly IntPtr Free =
        NativeLibrary.GetExport(GLibHandle, "g_free");

    public string? Get(string credentialId)
    {
        var attributes = CreateAttributes(credentialId);

        try
        {
            var password = LibSecret.secret_password_lookupv_sync(
                IntPtr.Zero,
                attributes,
                IntPtr.Zero,
                out var error);

            try
            {
                ThrowIfError(error);

                return password == IntPtr.Zero
                    ? null
                    : Marshal.PtrToStringUTF8(password);
            }
            finally
            {
                if (password != IntPtr.Zero)
                {
                    LibSecret.secret_password_free(password);
                }
            }
        }
        finally
        {
            GLib.g_hash_table_unref(attributes);
        }
    }

    public void Set(string credentialId, string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);

        if (secret.Contains('\0'))
        {
            throw new ArgumentException(
                "Secret cannot contain null characters.",
                nameof(secret));
        }

        var attributes = CreateAttributes(credentialId);

        try
        {
            int result = LibSecret.secret_password_storev_sync(
                IntPtr.Zero,
                attributes,
                Collection,
                $"{ApplicationName}/{credentialId}",
                secret,
                IntPtr.Zero,
                out var error);

            ThrowIfError(error);

            if (result == 0)
            {
                throw new InvalidOperationException(
                    "Failed to store credential.");
            }
        }
        finally
        {
            GLib.g_hash_table_unref(attributes);
        }
    }

    public bool Remove(string credentialId)
    {
        var attributes = CreateAttributes(credentialId);

        try
        {
            int result = LibSecret.secret_password_clearv_sync(
                IntPtr.Zero,
                attributes,
                IntPtr.Zero,
                out var error);

            ThrowIfError(error);

            return result != 0;
        }
        finally
        {
            GLib.g_hash_table_unref(attributes);
        }
    }

    private static IntPtr CreateAttributes(string credentialId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(credentialId);

        if (credentialId.Contains('\0'))
        {
            throw new ArgumentException(
                "Invalid credential ID.",
                nameof(credentialId));
        }

        var attributes = GLib.g_hash_table_new_full(
            StringHash,
            StringEqual,
            Free,
            Free);

        try
        {
            AddAttribute(
                attributes, "application", ApplicationName);

            AddAttribute(
                attributes, "credential-id", credentialId);

            return attributes;
        }
        catch
        {
            GLib.g_hash_table_unref(attributes);

            throw;
        }
    }

    private static void AddAttribute(
        IntPtr attributes,
        string key,
        string value)
    {
        GLib.g_hash_table_insert(
            attributes,
            GLib.g_strdup(key),
            GLib.g_strdup(value));
    }

    private static void ThrowIfError(IntPtr error)
    {
        if (error == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var nativeError =
                Marshal.PtrToStructure<GLib.GError>(error);

            string? message =
                Marshal.PtrToStringUTF8(nativeError.Message);

            throw new InvalidOperationException(
                $"Secret Service error ({nativeError.Code}): {message}");
        }
        finally
        {
            GLib.g_error_free(error);
        }
    }
}