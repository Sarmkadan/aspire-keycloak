namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Default <see cref="IKeycloakResource"/> implementation backed by a Keycloak container.
/// Orchestrates startup: waits for health, then provisions configured realms.
/// </summary>
public sealed class KeycloakResource : IKeycloakResource
{
    private readonly IKeycloakHealthCheck _healthCheck;
    private readonly IKeycloakRealmProvisioner _provisioner;

    /// <summary>
    /// Creates a Keycloak resource.
    /// </summary>
    /// <param name="name">Resource name in the Aspire app model.</param>
    /// <param name="options">Effective options.</param>
    /// <param name="healthCheck">Health probe used to gate provisioning.</param>
    /// <param name="provisioner">Realm provisioner invoked once the instance is ready.</param>
    public KeycloakResource(
        string name,
        KeycloakOptions options,
        IKeycloakHealthCheck healthCheck,
        IKeycloakRealmProvisioner provisioner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(healthCheck);
        ArgumentNullException.ThrowIfNull(provisioner);

        Name = name;
        Options = options;
        _healthCheck = healthCheck;
        _provisioner = provisioner;
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public KeycloakOptions Options { get; }

    /// <inheritdoc />
    public Task<Uri> GetBaseAddressAsync(CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<Uri> GetAuthorityAsync(string realmName, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    /// <inheritdoc />
    public Task<string> GetConnectionStringAsync(string realmName, string? clientId = null, CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// Waits for the instance to become ready and applies every realm in <see cref="KeycloakOptions.Realms"/>.
    /// Intended to be invoked from an Aspire lifecycle hook after the container has started.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    public Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _ = _healthCheck;
        _ = _provisioner;
        throw new NotImplementedException();
    }
}
