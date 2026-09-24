namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Creates or updates realms and clients on a running Keycloak instance through its Admin REST API.
/// </summary>
public interface IKeycloakRealmProvisioner
{
    /// <summary>
    /// Ensures that the given realm exists and matches the definition. Idempotent: existing realms are updated, not duplicated.
    /// </summary>
    /// <param name="baseAddress">Base URL of the Keycloak instance.</param>
    /// <param name="realm">Realm definition to apply.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task EnsureRealmAsync(Uri baseAddress, KeycloakRealmDefinition realm, CancellationToken cancellationToken = default);

    /// <summary>
    /// Imports a realm from a Keycloak export JSON file.
    /// </summary>
    /// <param name="baseAddress">Base URL of the Keycloak instance.</param>
    /// <param name="exportFilePath">Path to the exported realm JSON.</param>
    /// <param name="overwrite">Whether to replace an existing realm with the same name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task ImportRealmAsync(Uri baseAddress, string exportFilePath, bool overwrite = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the names of realms currently present on the instance.
    /// </summary>
    /// <param name="baseAddress">Base URL of the Keycloak instance.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<IReadOnlyList<string>> ListRealmsAsync(Uri baseAddress, CancellationToken cancellationToken = default);
}
