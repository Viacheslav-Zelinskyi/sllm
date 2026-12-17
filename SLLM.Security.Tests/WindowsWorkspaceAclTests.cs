using SLLM.Core.Security.Sandbox.Windows;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SLLM.Security.Tests;

public class WindowsWorkspaceAclTests : IDisposable
{
    private readonly string _root =
        Directory.CreateTempSubdirectory(
            "SLLM-Acl-").FullName;

    [Fact]
    public void Create_CreatesDirectory()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            container);

        Assert.True(Directory.Exists(path));

        Assert.Equal(
            _root,
            Path.GetDirectoryName(path));
    }

    [Fact]
    public void Create_ProtectsDirectoryAcl()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            container);

        var security = new DirectoryInfo(path)
            .GetAccessControl();

        Assert.True(
            security.AreAccessRulesProtected);
    }

    [Fact]
    public void Create_RootDoesNotGrantDeleteOrChangePermissions()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            container);

        var security = new DirectoryInfo(path)
            .GetAccessControl();

        var rules = GetRules(
            security,
            container.Sid);

        var rootRules = new List<FileSystemAccessRule>();

        foreach (var rule in rules)
        {
            if (!rule.PropagationFlags.HasFlag(
                    PropagationFlags.InheritOnly))
            {
                rootRules.Add(rule);
            }
        }

        var rootRule = Assert.Single(rootRules);

        var forbidden =
            FileSystemRights.Delete |
            FileSystemRights.ChangePermissions |
            FileSystemRights.TakeOwnership;

        Assert.Equal(
            (FileSystemRights)0,
            rootRule.FileSystemRights & forbidden);

        Assert.Equal(
            AccessControlType.Allow,
            rootRule.AccessControlType);
    }

    [Fact]
    public void Create_NewFilesInheritContainerPermissions()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            container);

        string filePath = Path.Combine(
            path,
            "test.txt");

        File.WriteAllText(filePath, "Test");

        var security = new FileInfo(filePath)
            .GetAccessControl();

        var rules = GetRules(
            security,
            container.Sid);

        var rule = Assert.Single(rules);

        Assert.True(rule.IsInherited);

        Assert.True(
            rule.FileSystemRights.HasFlag(
                FileSystemRights.Modify));
    }

    [Fact]
    public void Create_DoesNotModifyParentAcl()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        var parent = new DirectoryInfo(_root);

        string before = parent
            .GetAccessControl()
            .GetSecurityDescriptorSddlForm(
                AccessControlSections.Access);

        WindowsWorkspaceAcl.Create(
            _root,
            container);

        string after = parent
            .GetAccessControl()
            .GetSecurityDescriptorSddlForm(
                AccessControlSections.Access);

        Assert.Equal(before, after);
    }

    [Fact]
    public void Create_DoesNotGrantOtherContainerAccess()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var first =
            WindowsAppContainer.Create();

        using var second =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            first);

        var security = new DirectoryInfo(path)
            .GetAccessControl();

        Assert.NotEmpty(
            GetRules(security, first.Sid));

        Assert.Empty(
            GetRules(security, second.Sid));
    }

    [SupportedOSPlatform("windows")]
    private static List<FileSystemAccessRule> GetRules(
        FileSystemSecurity security,
        string sid)
    {
        var result =
            new List<FileSystemAccessRule>();

        var identity = new SecurityIdentifier(sid);

        var rules = security.GetAccessRules(
            includeExplicit: true,
            includeInherited: true,
            targetType: typeof(SecurityIdentifier));

        foreach (FileSystemAccessRule rule in rules)
        {
            if (rule.IdentityReference.Equals(identity))
            {
                result.Add(rule);
            }
        }

        return result;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}