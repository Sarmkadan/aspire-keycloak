namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Declarative description of a Keycloak realm that should exist after startup.
/// </summary>
public sealed class KeycloakRealmDefinition
{
    private const int MaxNameLength = 255;

    /// <summary>
    /// Creates a realm definition.
    /// </summary>
    /// <param name="name">Realm name (used as the realm id and in issuer URLs).</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty or whitespace, contains <c>/</c>, <c>?</c>, <c>#</c>, <c>\</c> or whitespace,
    /// or is longer than 255 characters.
    /// </exception>
    public KeycloakRealmDefinition(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Any(c => char.IsWhiteSpace(c) || c is '/' or '?' or '#' or '\\'))
        {
            throw new ArgumentException("Realm name must not contain '/', '\\', '?', '#' or whitespace.", nameof(name));
        }

        if (name.Length > MaxNameLength)
        {
            throw new ArgumentException($"Realm name must not exceed {MaxNameLength} characters.", nameof(name));
        }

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

    private string? _importFilePath;

    /// <summary>
    /// Optional path to a realm export JSON file that is imported instead of the declarative settings.
    /// <c>null</c> means no import.
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty or whitespace-only.</exception>
    public string? ImportFilePath
    {
        get => _importFilePath;
        set
        {
            if (value is not null && string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("Import file path must not be empty or whitespace. Use null for no import.", nameof(value));
            }

            _importFilePath = value;
        }
    }

    /// <summary>
    /// Validates the realm definition and every client it declares.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The definition is inconsistent. The message always names the realm.
    /// </exception>
    public void Validate()
    {
        var clientIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var client in Clients)
        {
            if (!clientIds.Add(client.ClientId))
            {
                throw new InvalidOperationException($"Realm '{Name}' declares client '{client.ClientId}' more than once.");
            }
        }

        if (!string.IsNullOrEmpty(ImportFilePath) && Clients.Count > 0)
        {
            throw new InvalidOperationException(
                $"Realm '{Name}' sets ImportFilePath and also declares clients. The import replaces declarative settings, so use one or the other.");
        }

        foreach (var client in Clients)
        {
            try
            {
                client.Validate();
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"Realm '{Name}': {ex.Message}", ex);
            }
        }
    }
}

/// <summary>
/// Declarative description of an OIDC client inside a realm.
/// </summary>
public sealed class KeycloakClientDefinition
{
    private const int MaxClientIdLength = 255;

    /// <summary>
    /// Creates a client definition.
    /// </summary>
    /// <param name="clientId">OIDC client id.</param>
    /// <exception cref="ArgumentNullException"><paramref name="clientId"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="clientId"/> is empty or whitespace, contains whitespace,
    /// or is longer than 255 characters.
    /// </exception>
    public KeycloakClientDefinition(string clientId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        if (clientId.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException("Client id must not contain whitespace.", nameof(clientId));
        }

        if (clientId.Length > MaxClientIdLength)
        {
            throw new ArgumentException($"Client id must not exceed {MaxClientIdLength} characters.", nameof(clientId));
        }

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

    /// <summary>
    /// Validates the client's redirect URIs and web origins.
    /// </summary>
    /// <remarks>
    /// A redirect URI must be an absolute URI or a wildcard pattern ending in <c>*</c>.
    /// A web origin must be an absolute URI, <c>+</c>, or <c>*</c>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A redirect URI or web origin is malformed.</exception>
    public void Validate()
    {
        foreach (var redirectUri in RedirectUris)
        {
            if (!redirectUri.EndsWith('*') && !IsAbsoluteUri(redirectUri))
            {
                throw new InvalidOperationException(
                    $"Client '{ClientId}' has redirect URI '{redirectUri}' that is neither an absolute URI nor a wildcard pattern ending in '*'.");
            }
        }

        foreach (var webOrigin in WebOrigins)
        {
            if (webOrigin is not ("+" or "*") && !IsAbsoluteUri(webOrigin))
            {
                throw new InvalidOperationException(
                    $"Client '{ClientId}' has web origin '{webOrigin}' that is neither an absolute URI, '+', nor '*'.");
            }
        }
    }

    // File URIs are excluded: on Unix, UriKind.Absolute also accepts rooted paths such as "/callback".
    private static bool IsAbsoluteUri(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.IsFile;
}
