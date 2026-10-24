namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Default <see cref="IKeycloakResource"/> implementation backed by a Keycloak container.
/// Orchestrates startup: waits for health, then provisions configured realms.
/// </summary>
public sealed class KeycloakResource : IKeycloakResource
{
    private readonly IKeycloakHealthCheck _healthCheck;
    private readonly IKeycloakRealmProvisioner _provisioner;
    private Uri? _baseAddress;
    private bool _initialized;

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

    /// <summary>
    /// Called by the app host once the container endpoint is allocated.
    /// </summary>
    /// <param name="baseAddress">Absolute URI of the Keycloak instance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> is not an absolute URI.</exception>
    public void SetBaseAddress(Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        if (!baseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("Base address must be an absolute URI.", nameof(baseAddress));
        }

        _baseAddress = baseAddress;
    }

    /// <inheritdoc />
    public Task<Uri> GetBaseAddressAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_baseAddress is null)
        {
            throw new InvalidOperationException(
                "The base address is not available because the Keycloak resource has not started yet.");
        }

        return Task.FromResult(_baseAddress);
    }

    /// <inheritdoc />
    public async Task<Uri> GetAuthorityAsync(string realmName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(realmName);

        var baseAddress = await GetBaseAddressAsync(cancellationToken).ConfigureAwait(false);

        // A base without a trailing slash (e.g. http://host/auth) would make Uri drop its last segment,
        // so normalize it before appending the realm path.
        var root = baseAddress.AbsolutePath.EndsWith('/')
            ? baseAddress
            : new UriBuilder(baseAddress) { Path = baseAddress.AbsolutePath + "/" }.Uri;

        return new Uri(root, $"realms/{Uri.EscapeDataString(realmName)}");
    }

    /// <inheritdoc />
    public async Task<string> GetConnectionStringAsync(string realmName, string? clientId = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(realmName);

        var baseAddress = await GetBaseAddressAsync(cancellationToken).ConfigureAwait(false);

        // Keep any path prefix (e.g. /auth) but drop the trailing slash so the endpoint has a single canonical form.
        var endpoint = baseAddress.GetLeftPart(UriPartial.Authority) + baseAddress.AbsolutePath.TrimEnd('/');
        var connectionString = $"Endpoint={endpoint};Realm={realmName}";

        return string.IsNullOrWhiteSpace(clientId)
            ? connectionString
            : $"{connectionString};ClientId={clientId}";
    }

    /// <summary>
    /// Waits for the instance to become ready and applies every realm in <see cref="KeycloakOptions.Realms"/>.
    /// Intended to be invoked from an Aspire lifecycle hook after the container has started.
    /// Subsequent calls after a successful initialization are no-ops.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_initialized)
        {
            return;
        }

        var baseAddress = await GetBaseAddressAsync(cancellationToken).ConfigureAwait(false);

        await _healthCheck
            .WaitUntilReadyAsync(baseAddress, Options.StartupTimeout, cancellationToken)
            .ConfigureAwait(false);

        // Realms are applied sequentially, in declaration order, so that later definitions can rely on earlier ones.
        foreach (var realm in Options.Realms)
        {
            if (!string.IsNullOrEmpty(realm.ImportFilePath))
            {
                await _provisioner
                    .ImportRealmAsync(baseAddress, realm.ImportFilePath, overwrite: true, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                await _provisioner
                    .EnsureRealmAsync(baseAddress, realm, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        _initialized = true;
    }
}
