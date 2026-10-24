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
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="realmName"/> is null, empty or whitespace, or a realm with the same name (ordinal comparison) is already added.
    /// </exception>
    public static KeycloakOptions WithRealm(this KeycloakOptions options, string realmName, Action<KeycloakRealmDefinition>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(realmName);
        if (options.Realms.Any(existing => string.Equals(existing.Name, realmName, StringComparison.Ordinal)))
        {
            throw new ArgumentException($"A realm named '{realmName}' has already been added. Realm names must be unique.", nameof(realmName));
        }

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
    /// <exception cref="ArgumentNullException"><paramref name="realm"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="clientId"/> is null, empty or whitespace, or a client with the same id (ordinal comparison) is already added to the realm.
    /// </exception>
    public static KeycloakRealmDefinition WithClient(this KeycloakRealmDefinition realm, string clientId, Action<KeycloakClientDefinition>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(realm);
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        if (realm.Clients.Any(existing => string.Equals(existing.ClientId, clientId, StringComparison.Ordinal)))
        {
            throw new ArgumentException($"A client '{clientId}' has already been added to realm '{realm.Name}'. Client ids must be unique within a realm.", nameof(clientId));
        }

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
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="username"/> is null, empty, whitespace, or contains any whitespace character,
    /// or <paramref name="password"/> is null, empty or whitespace.
    /// </exception>
    public static KeycloakOptions WithAdminCredentials(this KeycloakOptions options, string username, string password)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        if (username.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException($"Admin username '{username}' must not contain whitespace.", nameof(username));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        options.AdminUsername = username;
        options.AdminPassword = password;
        return options;
    }
}
