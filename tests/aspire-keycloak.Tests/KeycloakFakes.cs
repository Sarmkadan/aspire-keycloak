using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

/// <summary>
/// Health probe that records every call and returns <see cref="StatusToReturn"/>.
/// </summary>
internal sealed class FakeHealthCheck : IKeycloakHealthCheck
{
    public List<Uri> CheckCalls { get; } = [];

    public List<(Uri BaseAddress, TimeSpan Timeout)> WaitCalls { get; } = [];

    public KeycloakHealthStatus StatusToReturn { get; set; } = KeycloakHealthStatus.Ready;

    public Task<KeycloakHealthStatus> CheckAsync(Uri baseAddress, CancellationToken cancellationToken = default)
    {
        CheckCalls.Add(baseAddress);
        return Task.FromResult(StatusToReturn);
    }

    public Task WaitUntilReadyAsync(Uri baseAddress, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        WaitCalls.Add((baseAddress, timeout));
        return Task.CompletedTask;
    }
}

/// <summary>
/// Realm provisioner that records every call and returns <see cref="RealmsToReturn"/> from <see cref="ListRealmsAsync"/>.
/// </summary>
internal sealed class FakeProvisioner : IKeycloakRealmProvisioner
{
    public List<(Uri BaseAddress, KeycloakRealmDefinition Realm)> EnsureCalls { get; } = [];

    public List<(Uri BaseAddress, string ExportFilePath, bool Overwrite)> ImportCalls { get; } = [];

    public List<Uri> ListCalls { get; } = [];

    public IReadOnlyList<string> RealmsToReturn { get; set; } = [];

    public Task EnsureRealmAsync(Uri baseAddress, KeycloakRealmDefinition realm, CancellationToken cancellationToken = default)
    {
        EnsureCalls.Add((baseAddress, realm));
        return Task.CompletedTask;
    }

    public Task ImportRealmAsync(Uri baseAddress, string exportFilePath, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        ImportCalls.Add((baseAddress, exportFilePath, overwrite));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListRealmsAsync(Uri baseAddress, CancellationToken cancellationToken = default)
    {
        ListCalls.Add(baseAddress);
        return Task.FromResult(RealmsToReturn);
    }
}
