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
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is empty or whitespace, contains <c>/</c>, <c>\</c>, <c>?</c>, <c>#</c>, <c>;</c>,
    /// whitespace or control characters, is <c>.</c> or <c>..</c>, or is longer than 255 characters.
    /// </exception>
    public KeycloakRealmDefinition(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var error = KeycloakRealmName.GetError(name);
        if (error is not null)
        {
            throw new ArgumentException(error, nameof(name));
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
    /// A redirect URI must be an absolute URI, or a wildcard pattern ending in <c>*</c>. The pattern <c>*</c> alone is
    /// allowed, and otherwise the text before the <c>*</c> must be an absolute URI or start with <c>/</c>.
    /// A web origin must be <c>+</c>, <c>*</c>, or an origin of the form <c>scheme://host[:port]</c> with no path,
    /// trailing slash, query or fragment, because Keycloak compares it with the browser's <c>Origin</c> header.
    /// Null, whitespace-containing and duplicate entries are rejected in both lists. This is stricter than earlier
    /// versions: web origins with a path, trailing slash, query or fragment, and malformed wildcard redirect URIs
    /// that were previously accepted now fail validation.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// A redirect URI or web origin is null, contains whitespace, is malformed, or is listed more than once.
    /// </exception>
    public void Validate()
    {
        var redirectUris = new HashSet<string>(StringComparer.Ordinal);
        foreach (var redirectUri in RedirectUris)
        {
            if (string.IsNullOrEmpty(redirectUri) || redirectUri.Any(char.IsWhiteSpace))
            {
                throw new InvalidOperationException($"Client '{ClientId}' has a null or whitespace-containing redirect URI.");
            }

            if (redirectUri.EndsWith('*'))
            {
                if (!IsValidWildcardRedirectUri(redirectUri))
                {
                    throw new InvalidOperationException(
                        $"Client '{ClientId}' has redirect URI '{redirectUri}' whose wildcard prefix must be '*', an absolute URI such as 'https://app.example.com/', or a rooted path such as '/app/*'.");
                }
            }
            else if (!IsAbsoluteUri(redirectUri))
            {
                throw new InvalidOperationException(
                    $"Client '{ClientId}' has redirect URI '{redirectUri}' that is neither an absolute URI nor a wildcard pattern ending in '*'.");
            }

            if (!redirectUris.Add(redirectUri))
            {
                throw new InvalidOperationException($"Client '{ClientId}' lists redirect URI '{redirectUri}' more than once.");
            }
        }

        var webOrigins = new HashSet<string>(StringComparer.Ordinal);
        foreach (var webOrigin in WebOrigins)
        {
            if (string.IsNullOrEmpty(webOrigin) || webOrigin.Any(char.IsWhiteSpace))
            {
                throw new InvalidOperationException($"Client '{ClientId}' has a null or whitespace-containing web origin.");
            }

            if (webOrigin is not ("+" or "*"))
            {
                if (!IsAbsoluteUri(webOrigin))
                {
                    throw new InvalidOperationException(
                        $"Client '{ClientId}' has web origin '{webOrigin}' that is neither an absolute URI, '+', nor '*'.");
                }

                var origin = new Uri(webOrigin).GetLeftPart(UriPartial.Authority);
                if (!string.Equals(webOrigin, origin, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Client '{ClientId}' has web origin '{webOrigin}' that must be an origin without path, such as '{origin}'.");
                }
            }

            if (!webOrigins.Add(webOrigin))
            {
                throw new InvalidOperationException($"Client '{ClientId}' lists web origin '{webOrigin}' more than once.");
            }
        }
    }

    private static bool IsValidWildcardRedirectUri(string redirectUri)
    {
        if (redirectUri == "*")
        {
            return true;
        }

        var prefix = redirectUri[..^1];
        return IsAbsoluteUri(prefix) || prefix.StartsWith('/');
    }

    // File URIs are excluded: on Unix, UriKind.Absolute also accepts rooted paths such as "/callback".
    private static bool IsAbsoluteUri(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.IsFile;
}
