using SLLM.Core.Storage;
using SLLM.Core.Workspaces;

namespace SLLM.Security.TestWorker;

public static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 2 &&
            args[0] == "sandbox-probe")
        {
            return SandboxProbeOperations.Run(args[1]);
        }

        if (args.Length == 2 &&
            args[0] == "hold-sandbox-job")
        {
            if (!OperatingSystem.IsWindows())
                return 2;

            try
            {
                return JobCrashProbe.Run(args[1]);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 99;
            }
        }

        if (args.Length != 2 ||
            !Guid.TryParse(args[1], out Guid workspaceId) ||
            workspaceId == Guid.Empty)
        {
            Console.Error.WriteLine("Invalid arguments.");
            return 2;
        }

        try
        {
            SllmPaths.Initialize();

            return args[0] switch
            {
                "hold-lease" => HoldLease(workspaceId),
                _ => 2
            };
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }

    private static int HoldLease(Guid workspaceId)
    {
        using var lease =
            WorkspaceLease.Acquire(workspaceId);

        Console.WriteLine("LEASE_ACQUIRED");
        Console.Out.Flush();

        string? command = Console.ReadLine();

        return command == "release" ? 0 : 3;
    }
}