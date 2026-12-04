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

    public static void Initialize()
    {
        Directory.CreateDirectory(DataDirectory);
    }
}

