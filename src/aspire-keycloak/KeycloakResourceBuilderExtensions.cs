namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Fluent helpers for configuring a Keycloak resource. These mirror the shape of Aspire's
/// <c>IResourceBuilder&lt;T&gt;</c> extension pattern and will be bound to <c>Aspire.Hosting</c> once the package reference is added.
/// </summary>
public static class KeycloakResourceBuilderExtensions
{
    /// <summary>
    /// Adds a realm that is provisioned automatically after the instance reports healthy.
    /// </summary>
    /// <param name="options">Options to mutate.</param>
    /// <param name="realmName">Realm name.</param>
    /// <param name="configure">Optional callback to configure clients and display settings.</param>
    /// <returns>The same options instance for chaining.</returns>
    public static KeycloakOptions WithRealm(this KeycloakOptions options, string realmName, Action<KeycloakRealmDefinition>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var realm = new KeycloakRealmDefinition(realmName);
        configure?.Invoke(realm);
        options.Realms.Add(realm);
        return options;
    }

    /// <summary>
    /// Adds an OIDC client to the realm.
    /// </summary>
    /// <param name="realm">Realm to mutate.</param>
    /// <param name="clientId">Client id.</param>
    /// <param name="configure">Optional callback to set secret, redirect URIs and web origins.</param>
    /// <returns>The same realm instance for chaining.</returns>
    public static KeycloakRealmDefinition WithClient(this KeycloakRealmDefinition realm, string clientId, Action<KeycloakClientDefinition>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(realm);
        var client = new KeycloakClientDefinition(clientId);
        configure?.Invoke(client);
        realm.Clients.Add(client);
        return realm;
    }

    /// <summary>
    /// Sets explicit bootstrap admin credentials instead of a generated password.
    /// </summary>
    /// <param name="options">Options to mutate.</param>
    /// <param name="username">Admin user name.</param>
    /// <param name="password">Admin password.</param>
    /// <returns>The same options instance for chaining.</returns>
    public static KeycloakOptions WithAdminCredentials(this KeycloakOptions options, string username, string password)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        options.AdminUsername = username;
        options.AdminPassword = password;
        return options;
    }
}
