using SLLM.Core.Interfaces;
using System.Collections.Concurrent;

namespace SLLM.Core.Storage;

public class MemoryCredentialStore : ICredentialStore
{
    private readonly ConcurrentDictionary<string, string>
        _credentials = new();

    public string? Get(string credentialId)
    {
        return _credentials.TryGetValue(
            credentialId, out var secret)
                ? secret
                : null;
    }

    public void Set(string credentialId, string secret)
    {
        _credentials[credentialId] = secret;
    }

    public bool Remove(string credentialId)
    {
        return _credentials.TryRemove(
            credentialId, out _);
    }
}