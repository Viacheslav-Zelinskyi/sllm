namespace SLLM.Core.Storage;

public static class SllmPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "SLLM");

    public static string ProvidersFile =>
        Path.Combine(DataDirectory, "providers.json");

    public static string SettingsFile =>
        Path.Combine(DataDirectory, "settings.json");

    public static string DbFile =>
        Path.Combine(DataDirectory, "session.db");

    public static string AgentsDirectory =>
        Path.Combine(DataDirectory, "agents");

    public static string WorkspacesDirectory =>
        Path.Combine(DataDirectory, "workspaces");

    public static string TempDirectory =>
        Path.Combine(DataDirectory, "temp");

    public static string TemporaryWorkspacesDirectory =>
        Path.Combine(TempDirectory, "workspaces");

    public static string WorkspaceLeasesDirectory =>
        Path.Combine(TempDirectory, "leases");

    public static void Initialize()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(AgentsDirectory);
        Directory.CreateDirectory(WorkspacesDirectory);
        Directory.CreateDirectory(TemporaryWorkspacesDirectory);
        Directory.CreateDirectory(WorkspaceLeasesDirectory);
    }
}

