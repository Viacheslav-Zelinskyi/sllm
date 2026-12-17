using SLLM.Core.Security.Sandbox.Windows;

namespace SLLM.Security.Tests;

public class WindowsAppContainerTests
{
    [Fact]
    public void Create_ReturnsValidProfile()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        Assert.False(
            string.IsNullOrWhiteSpace(container.Name));

        Assert.StartsWith(
            "SLLM.Sandbox.",
            container.Name);

        Assert.StartsWith(
            "S-1-15-2-",
            container.Sid);

        Assert.False(
            container.SidHandle.IsInvalid);
    }

    [Fact]
    public void Create_MultipleProfiles_HaveUniqueSids()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var first =
            WindowsAppContainer.Create();

        using var second =
            WindowsAppContainer.Create();

        Assert.NotEqual(first.Name, second.Name);

        Assert.NotEqual(first.Sid, second.Sid);
    }

    [Fact]
    public void Dispose_AllowsProfileRecreation()
    {
        if (!OperatingSystem.IsWindows())
            return;

        string name;

        string sid;

        using (var container =
               WindowsAppContainer.Create())
        {
            name = container.Name;
            sid = container.Sid;
        }

        using var recreated =
            WindowsAppContainer.Create(name);

        Assert.Equal(name, recreated.Name);

        Assert.Equal(sid, recreated.Sid);
    }

    [Fact]
    public void Dispose_MultipleTimes_IsSafe()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        container.Dispose();

        container.Dispose();
    }

    [Fact]
    public void Dispose_ReleasesSidHandle()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var container =
            WindowsAppContainer.Create();

        var handle = container.SidHandle;

        container.Dispose();

        Assert.True(handle.IsClosed);
    }
}