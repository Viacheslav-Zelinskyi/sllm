using SLLM.Cli.Commands.Interfaces;
using SLLM.Cli.Models;

namespace SLLM.Cli.Commands
{
    public class ExitCommand : ICliCommand
    {
        private readonly CliState _state;

        public string Name => "/exit";

        public string Description => "Exit application";

        public ExitCommand(CliState state)
        {
            _state = state;
        }

        public Task ExecuteAsync(string[] args)
        {
            _state.IsRunning = false;

            return Task.CompletedTask;
        }
    }
}
