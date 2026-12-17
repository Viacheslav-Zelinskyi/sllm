namespace SLLM.Core.Workspaces.Models;

public enum WorkspaceRecoveryStatus
{
    Candidate,
    LeaseUnavailable,
    MissingLease,
    InvalidDirectoryName,
    UnsafePath,
    InspectionFailed
}
