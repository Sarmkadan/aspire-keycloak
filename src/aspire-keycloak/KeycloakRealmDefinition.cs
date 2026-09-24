namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Declarative description of a Keycloak realm that should exist after startup.
/// </summary>
public sealed class KeycloakRealmDefinition
{
    /// <summary>
    /// Creates a realm definition.
    /// </summary>
    /// <param name="name">Realm name (used as the realm id and in issuer URLs).</param>
    public KeycloakRealmDefinition(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>
    /// Realm name.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Human-readable display name shown in the Keycloak UI.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Whether the realm is enabled after creation.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// OIDC clients created inside the realm.
    /// </summary>
    public IList<KeycloakClientDefinition> Clients { get; } = [];

    /// <summary>
    /// Optional path to a realm export JSON file that is imported instead of the declarative settings.
    /// </summary>
    public string? ImportFilePath { get; set; }
}

/// <summary>
/// Declarative description of an OIDC client inside a realm.
/// </summary>
public sealed class KeycloakClientDefinition
{
    /// <summary>
    /// Creates a client definition.
    /// </summary>
    /// <param name="clientId">OIDC client id.</param>
    public KeycloakClientDefinition(string clientId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ClientId = clientId;
    }

    /// <summary>
    /// OIDC client id.
    /// </summary>
    public string ClientId { get; }

    /// <summary>
    /// Client secret for confidential clients. <c>null</c> marks the client as public.
    /// </summary>
    public string? Secret { get; set; }

    /// <summary>
    /// Allowed redirect URIs.
    /// </summary>
    public IList<string> RedirectUris { get; } = [];

    /// <summary>
    /// Allowed web origins for CORS.
    /// </summary>
    public IList<string> WebOrigins { get; } = [];
}
