namespace SLLM.Core.Interfaces;

public interface ICredentialStore
{
    string? Get(string credentialId);

    void Set(string credentialId, string secret);

    bool Remove(string credentialId);
}