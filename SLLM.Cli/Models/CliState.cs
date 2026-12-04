namespace SLLM.Cli.Models
{
    public class CliState
    {
        public Guid? ActiveSessionId { get; set; }

        public bool IsRunning { get; set; } = true;
    }
}
