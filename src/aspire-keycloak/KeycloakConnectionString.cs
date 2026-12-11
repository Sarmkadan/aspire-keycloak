namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Parsed form of the <c>Endpoint=...;Realm=...;ClientId=...</c> connection string consumed by dependent projects.
/// </summary>
/// <param name="Endpoint">Absolute base URL of the Keycloak instance, e.g. <c>http://localhost:8080</c>.</param>
/// <param name="Realm">Realm name.</param>
/// <param name="ClientId">Optional OIDC client id; <c>null</c> when not specified.</param>
public sealed record KeycloakConnectionString(Uri Endpoint, string Realm, string? ClientId)
{
    private const string EndpointKey = "Endpoint";
    private const string RealmKey = "Realm";
    private const string ClientIdKey = "ClientId";

    /// <summary>
    /// OIDC authority for the realm: <c>{Endpoint}/realms/{Realm}</c>. The realm is percent-encoded, so characters such as
    /// <c>/</c>, <c>#</c> or space stay within one path segment. The query and fragment of <see cref="Endpoint"/> are ignored;
    /// its path prefix is kept.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when <see cref="Endpoint"/> is not an absolute URI.</exception>
    public Uri Authority => new($"{BaseAddress}/realms/{Uri.EscapeDataString(Realm)}");

    private string BaseAddress
    {
        get
        {
            if (!Endpoint.IsAbsoluteUri)
            {
                throw new InvalidOperationException($"'{EndpointKey}' must be an absolute URI to build the Keycloak authority, got '{Endpoint}'.");
            }

            return Endpoint.GetLeftPart(UriPartial.Path).TrimEnd('/');
        }
    }

    /// <summary>
    /// Parses a connection string. Keys are case-insensitive, segments are separated by <c>;</c>,
    /// whitespace around keys and values is trimmed, and empty segments are ignored.
    /// </summary>
    /// <param name="value">Connection string to parse.</param>
    /// <returns>The parsed connection string.</returns>
    /// <exception cref="FormatException">
    /// Thrown when <c>Endpoint</c> or <c>Realm</c> is missing, <c>Endpoint</c> is not an absolute http or https URI
    /// or contains user info, or <c>Endpoint</c>, <c>Realm</c> or <c>ClientId</c> is specified more than once.
    /// The message names the offending key but never echoes the user info.
    /// </exception>
    public static KeycloakConnectionString Parse(string value)
    {
        if (!TryCreate(value, out var result, out var error))
        {
            throw new FormatException(error);
        }

        return result!;
    }

    /// <summary>
    /// Attempts to parse a connection string without throwing.
    /// </summary>
    /// <param name="value">Connection string to parse.</param>
    /// <param name="result">The parsed connection string, or <c>null</c> when parsing fails.</param>
    /// <returns><c>true</c> when the value was parsed successfully; otherwise <c>false</c>.</returns>
    public static bool TryParse(string? value, out KeycloakConnectionString? result)
    {
        return TryCreate(value, out result, out _);
    }

    /// <summary>
    /// Formats the connection string as <c>Endpoint=...;Realm=...</c>, appending <c>;ClientId=...</c> when a client id is set.
    /// The endpoint is written without a trailing slash.
    /// </summary>
    /// <returns>The connection string.</returns>
    public override string ToString()
    {
        var text = $"{EndpointKey}={BaseAddress};{RealmKey}={Realm}";
        return string.IsNullOrEmpty(ClientId) ? text : $"{text};{ClientIdKey}={ClientId}";
    }

    private static bool TryCreate(string? value, out KeycloakConnectionString? result, out string? error)
    {
        result = null;
        error = null;

        string? endpoint = null;
        string? realm = null;
        string? clientId = null;
        var endpointSeen = false;
        var realmSeen = false;
        var clientIdSeen = false;

        foreach (var segment in (value ?? string.Empty).Split(';'))
        {
            var trimmed = segment.Trim();
            var separator = trimmed.IndexOf('=');
            if (trimmed.Length == 0 || separator < 0)
            {
                continue;
            }

            var key = trimmed[..separator].Trim();
            var segmentValue = trimmed[(separator + 1)..].Trim();

            if (key.Equals(EndpointKey, StringComparison.OrdinalIgnoreCase))
            {
                if (endpointSeen)
                {
                    error = $"Connection string specifies '{EndpointKey}' more than once.";
                    return false;
                }

                endpointSeen = true;
                endpoint = segmentValue;
            }
            else if (key.Equals(RealmKey, StringComparison.OrdinalIgnoreCase))
            {
                if (realmSeen)
                {
                    error = $"Connection string specifies '{RealmKey}' more than once.";
                    return false;
                }

                realmSeen = true;
                realm = segmentValue;
            }
            else if (key.Equals(ClientIdKey, StringComparison.OrdinalIgnoreCase))
            {
                if (clientIdSeen)
                {
                    error = $"Connection string specifies '{ClientIdKey}' more than once.";
                    return false;
                }

                clientIdSeen = true;
                clientId = segmentValue;
            }
        }

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            error = $"Connection string is missing '{EndpointKey}'.";
            return false;
        }

        // On Unix, "/path" also parses as an absolute file:// URI; a local path is not a Keycloak endpoint.
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var endpointUri) || endpointUri.IsFile)
        {
            error = $"'{EndpointKey}' must be an absolute URI, got '{endpoint}'.";
            return false;
        }

        if (endpointUri.Scheme != Uri.UriSchemeHttp && endpointUri.Scheme != Uri.UriSchemeHttps)
        {
            error = $"'{EndpointKey}' must use the http or https scheme, got '{endpointUri.Scheme}'.";
            return false;
        }

        if (endpointUri.UserInfo.Length > 0)
        {
            error = $"'{EndpointKey}' must not contain user info.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(realm))
        {
            error = $"Connection string is missing '{RealmKey}'.";
            return false;
        }

        result = new KeycloakConnectionString(
            endpointUri,
            realm,
            string.IsNullOrWhiteSpace(clientId) ? null : clientId);
        return true;
    }
}
