namespace Aspire.Hosting.Keycloak;

/// <summary>
/// A Keycloak instance modelled as an Aspire resource: exposes connection details and lifecycle hooks
/// that the app host uses to wire dependent projects.
/// </summary>
public interface IKeycloakResource
{
    /// <summary>
    /// Resource name as registered in the Aspire app model.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Effective options after defaults and overrides have been applied.
    /// </summary>
    KeycloakOptions Options { get; }

    /// <summary>
    /// Resolves the externally reachable base URL of the instance. Available only after the resource has started.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Uri> GetBaseAddressAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds the OIDC authority URL (<c>{base}/realms/{realm}</c>) for the given realm.
    /// </summary>
    /// <param name="realmName">Realm name.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<Uri> GetAuthorityAsync(string realmName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Produces a connection string in the form <c>Endpoint=...;Realm=...;ClientId=...</c> that dependent projects consume.
    /// </summary>
    /// <param name="realmName">Realm name.</param>
    /// <param name="clientId">Optional client id to embed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<string> GetConnectionStringAsync(string realmName, string? clientId = null, CancellationToken cancellationToken = default);
}
