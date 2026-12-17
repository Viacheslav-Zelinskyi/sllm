using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SLLM.Core.Security.Sandbox.Windows;

[SupportedOSPlatform("windows")]
internal static class WindowsWorkspaceAcl
{
    private const InheritanceFlags Descendants =
        InheritanceFlags.ContainerInherit |
        InheritanceFlags.ObjectInherit;

    public static string Create(
        string trustedParentPath,
        WindowsAppContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            trustedParentPath);

        if (!Path.IsPathFullyQualified(trustedParentPath))
        {
            throw new ArgumentException(
                "Parent path must be absolute.",
                nameof(trustedParentPath));
        }

        var parent = new DirectoryInfo(
            Path.GetFullPath(trustedParentPath));

        if (!parent.Exists)
        {
            throw new DirectoryNotFoundException(
                parent.FullName);
        }

        if (parent.Attributes.HasFlag(
                FileAttributes.ReparsePoint))
        {
            throw new UnauthorizedAccessException(
                "Workspace parent cannot be a reparse point.");
        }

        // Ensure that the AppContainer is still alive.
        _ = container.SidHandle;

        string path = Path.Combine(
            parent.FullName,
            Guid.NewGuid().ToString("N"));

        var security = BuildSecurity(
            new SecurityIdentifier(container.Sid));

        CreateDirectory(path, security);

        try
        {
            WindowsIntegrity.SetLow(path);

            return path;
        }
        catch (Exception initializationError)
        {
            try
            {
                Directory.Delete(
                    path,
                    recursive: false);
            }
            catch (Exception cleanupError)
            {
                throw new AggregateException(
                    initializationError,
                    cleanupError);
            }

            throw;
        }
    }

    private static DirectorySecurity BuildSecurity(
        SecurityIdentifier containerSid)
    {
        using var identity =
            WindowsIdentity.GetCurrent();

        var userSid = identity.User
            ?? throw new InvalidOperationException(
                "Current user SID is unavailable.");

        var systemSid = new SecurityIdentifier(
            WellKnownSidType.LocalSystemSid,
            null);

        var security = new DirectorySecurity();

        security.SetAccessRuleProtection(
            isProtected: true,
            preserveInheritance: false);

        // Host user.
        security.AddAccessRule(
            new FileSystemAccessRule(
                userSid,
                FileSystemRights.FullControl,
                Descendants,
                PropagationFlags.None,
                AccessControlType.Allow));

        // Operating system.
        security.AddAccessRule(
            new FileSystemAccessRule(
                systemSid,
                FileSystemRights.FullControl,
                Descendants,
                PropagationFlags.None,
                AccessControlType.Allow));

        // Access to the workspace root.
        security.AddAccessRule(
            new FileSystemAccessRule(
                containerSid,
                FileSystemRights.ReadAndExecute |
                FileSystemRights.Write,
                InheritanceFlags.None,
                PropagationFlags.None,
                AccessControlType.Allow));

        // Access to files and subdirectories.
        security.AddAccessRule(
            new FileSystemAccessRule(
                containerSid,
                FileSystemRights.Modify,
                Descendants,
                PropagationFlags.InheritOnly,
                AccessControlType.Allow));

        return security;
    }

    private static void CreateDirectory(
        string path,
        DirectorySecurity security)
    {
        byte[] descriptor =
            security.GetSecurityDescriptorBinaryForm();

        var pinned = GCHandle.Alloc(
            descriptor,
            GCHandleType.Pinned);

        try
        {
            var attributes =
                new WindowsWorkspaceNative.SecurityAttributes
                {
                    Length = (uint)Marshal.SizeOf<
                        WindowsWorkspaceNative
                            .SecurityAttributes>(),

                    SecurityDescriptor =
                        pinned.AddrOfPinnedObject(),

                    InheritHandle = false
                };

            if (!WindowsWorkspaceNative.CreateDirectory(
                    path,
                    ref attributes))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error());
            }
        }
        finally
        {
            pinned.Free();
        }
    }
}