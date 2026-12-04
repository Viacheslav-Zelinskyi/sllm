namespace SLLM.Cli.Commands.Interfaces
{
    public interface ICliCommand
    {
        string Name { get; }

        string Description { get; }

        Task ExecuteAsync(string[] args);
    }
}
