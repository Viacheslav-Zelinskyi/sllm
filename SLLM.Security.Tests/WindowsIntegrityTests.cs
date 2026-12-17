using SLLM.Core.Security.Sandbox.Windows;
using System.Security.AccessControl;

namespace SLLM.Security.Tests;

public class WindowsIntegrityTests : IDisposable
{
    private readonly string _root =
        Directory.CreateTempSubdirectory(
            "SLLM-Integrity-").FullName;

    [Fact]
    public void Workspace_HasLowIntegrityLabel()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            container);

        string label = WindowsIntegrity.GetLabel(path);

        AssertLowIntegrity(label);
    }

    [Fact]
    public void NewFile_InheritsLowIntegrityLabel()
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

        string label =
            WindowsIntegrity.GetLabel(filePath);

        AssertLowIntegrity(label);
    }

    [Fact]
    public void NewDirectory_InheritsLowIntegrityLabel()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            container);

        string childPath = Path.Combine(
            path,
            "child");

        Directory.CreateDirectory(childPath);

        string label =
            WindowsIntegrity.GetLabel(childPath);

        AssertLowIntegrity(label);
    }

    [Fact]
    public void SetLow_DoesNotModifyDacl()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        string path = WindowsWorkspaceAcl.Create(
            _root,
            container);

        var directory = new DirectoryInfo(path);

        string before = directory
            .GetAccessControl()
            .GetSecurityDescriptorSddlForm(
                AccessControlSections.Access);

        WindowsIntegrity.SetLow(path);

        string after = directory
            .GetAccessControl()
            .GetSecurityDescriptorSddlForm(
                AccessControlSections.Access);

        Assert.Equal(before, after);
    }

    private static void AssertLowIntegrity(
        string label)
    {
        Assert.Contains("(ML;", label);

        Assert.Contains(";NW;", label);

        Assert.True(
            label.Contains(";;;LW)") ||
            label.Contains(";;;S-1-16-4096)"),
            $"Expected Low Integrity: {label}");
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(
                _root,
                recursive: true);
        }
    }
}