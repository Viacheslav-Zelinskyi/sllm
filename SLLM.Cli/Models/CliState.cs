namespace SLLM.Cli.Models
{
    public class CliState
    {
        public Guid? ActiveSessionId { get; set; }
        
        public Guid? ActiveWorkspaceId { get; set; }

        public bool IsRunning { get; set; } = true;
    }
}
