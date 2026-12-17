using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace SLLM.Core.Security.Sandbox.Windows;

[SupportedOSPlatform("windows")]
internal sealed class WindowsAppContainer : IDisposable
{
    private const string ProfilePrefix = "SLLM.Sandbox.";

    private readonly SafeSidHandle _sidHandle;

    private bool _deleted;

    public string Name { get; }

    public string Sid { get; }

    private WindowsAppContainer(
        string name,
        SafeSidHandle sidHandle,
        string sid)
    {
        Name = name;
        _sidHandle = sidHandle;
        Sid = sid;
    }

    internal SafeSidHandle SidHandle
    {
        get
        {
            ObjectDisposedException.ThrowIf(
                _sidHandle.IsClosed,
                this);

            return _sidHandle;
        }
    }

    public static WindowsAppContainer Create()
    {
        return Create(
            $"{ProfilePrefix}{Guid.NewGuid():N}");
    }

    internal static WindowsAppContainer Create(
        string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (!name.StartsWith(
                ProfilePrefix,
                StringComparison.Ordinal) ||
            !Guid.TryParseExact(
                name.AsSpan(ProfilePrefix.Length),
                "N",
                out _))
        {
            throw new ArgumentException(
                "Invalid SLLM sandbox profile name.",
                nameof(name));
        }

        int result =
            WindowsAppContainerNative.CreateAppContainerProfile(
                name,
                "SLLM Sandbox",
                "Isolated SLLM execution environment",
                IntPtr.Zero,
                0,
                out var rawSid);

        Marshal.ThrowExceptionForHR(
            result,
            new IntPtr(-1));

        var handle = new SafeSidHandle(rawSid);

        try
        {
            if (handle.IsInvalid)
            {
                throw new InvalidOperationException(
                    "AppContainer SID is invalid.");
            }

            string sid =
                new SecurityIdentifier(rawSid).Value;

            return new WindowsAppContainer(
                name,
                handle,
                sid);
        }
        catch
        {
            handle.Dispose();

            int cleanupResult =
                WindowsAppContainerNative
                    .DeleteAppContainerProfile(name);

            Marshal.ThrowExceptionForHR(
                cleanupResult,
                new IntPtr(-1));

            throw;
        }
    }

    public void Dispose()
    {
        if (_deleted)
        {
            return;
        }

        try
        {
            int result =
                WindowsAppContainerNative
                    .DeleteAppContainerProfile(Name);

            Marshal.ThrowExceptionForHR(
                result,
                new IntPtr(-1));

            _deleted = true;
        }
        finally
        {
            _sidHandle.Dispose();
        }
    }
}