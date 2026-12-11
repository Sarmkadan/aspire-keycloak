using System.Text.Json;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Obtains admin access tokens from the Keycloak <c>master</c> realm via the <c>admin-cli</c> password grant,
/// and caches the most recent token in memory until shortly before it expires.
/// </summary>
public sealed class KeycloakAdminTokenClient
{
    private const string TokenPath = "realms/master/protocol/openid-connect/token";
    private const string AdminClientId = "admin-cli";
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(30);
    private const int MaxErrorBodyBytes = 4 * 1024;
    private const long MaxExpiresInSeconds = 86_400;

    private readonly HttpClient _httpClient;
    private readonly KeycloakOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private Uri? _cachedBaseAddress;
    private string? _cachedToken;
    private DateTimeOffset _refreshAt;

    /// <summary>
    /// Creates an admin token client.
    /// </summary>
    /// <param name="httpClient">Client used to call the Keycloak token endpoint.</param>
    /// <param name="options">Options supplying the admin username and password.</param>
    /// <param name="timeProvider">Clock used to decide when a cached token must be refreshed; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    public KeycloakAdminTokenClient(HttpClient httpClient, KeycloakOptions options, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _httpClient = httpClient;
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Returns a valid admin access token for the Keycloak instance at <paramref name="baseAddress"/>.
    /// A cached token is returned while it has more than 30 seconds left to live; otherwise a new one is requested.
    /// </summary>
    /// <param name="baseAddress">Absolute base address of the Keycloak server (for example <c>http://localhost:8080</c>).</param>
    /// <param name="cancellationToken">Token that cancels the wait for the lock and the token request.</param>
    /// <returns>The access token string.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> is not an absolute URI.</exception>
    /// <exception cref="InvalidOperationException"><see cref="KeycloakOptions.AdminPassword"/> is <see langword="null"/>, or the token response lacks <c>access_token</c> or <c>expires_in</c>.</exception>
    /// <exception cref="HttpRequestException">The token endpoint returned a non-success status code.</exception>
    /// <exception cref="OperationCanceledException">The caller's <paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<string> GetAccessTokenAsync(Uri baseAddress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        if (!baseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("Base address must be an absolute URI.", nameof(baseAddress));
        }

        if (_options.AdminPassword is null)
        {
            throw new InvalidOperationException("KeycloakOptions.AdminPassword must be set before requesting an admin token.");
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _timeProvider.GetUtcNow();
            if (_cachedToken is not null && baseAddress == _cachedBaseAddress && now < _refreshAt)
            {
                return _cachedToken;
            }

            var (token, refreshAt) = await RequestTokenAsync(baseAddress, _options.AdminPassword, now, cancellationToken).ConfigureAwait(false);

            _cachedBaseAddress = baseAddress;
            _cachedToken = token;
            _refreshAt = refreshAt;
            return token;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(string Token, DateTimeOffset RefreshAt)> RequestTokenAsync(
        Uri baseAddress,
        string password,
        DateTimeOffset requestedAt,
        CancellationToken cancellationToken)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = AdminClientId,
            ["username"] = _options.AdminUsername,
            ["password"] = password,
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, BuildTokenUri(baseAddress)) { Content = form };
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var status = $"{(int)response.StatusCode} {response.StatusCode}";
            var detail = await ReadErrorDetailAsync(response, cancellationToken).ConfigureAwait(false);
            var message = detail is null
                ? $"Keycloak rejected the admin token request for user '{_options.AdminUsername}' at '{request.RequestUri}': {status}."
                : $"Keycloak rejected the admin token request for user '{_options.AdminUsername}' at '{request.RequestUri}': {status} ({detail}).";
            throw new HttpRequestException(message, null, response.StatusCode);
        }

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await ParseJsonObjectAsync(stream, cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;

        var token = root.TryGetProperty("access_token", out var tokenElement) && tokenElement.ValueKind == JsonValueKind.String
            ? tokenElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Keycloak token response does not contain a non-empty access_token string.");
        }

        if (!root.TryGetProperty("expires_in", out var expiresElement)
            || expiresElement.ValueKind != JsonValueKind.Number
            || !expiresElement.TryGetInt64(out var expiresInSeconds))
        {
            throw new InvalidOperationException("Keycloak token response does not contain an integer expires_in value.");
        }

        // Clamp before the TimeSpan/DateTimeOffset arithmetic so out-of-range values cannot overflow it.
        expiresInSeconds = Math.Clamp(expiresInSeconds, 0, MaxExpiresInSeconds);

        // The token is issued no earlier than the request was sent, so measuring from requestedAt is the conservative choice.
        var refreshAt = requestedAt + TimeSpan.FromSeconds(expiresInSeconds) - RefreshMargin;
        return (token, refreshAt);
    }

    private static async Task<string?> ReadErrorDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxErrorBodyBytes];
        var length = 0;
        using (var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        {
            while (length < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                length += read;
            }
        }

        try
        {
            using var document = JsonDocument.Parse(buffer.AsMemory(0, length));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var error = root.TryGetProperty("error", out var errorElement) && errorElement.ValueKind == JsonValueKind.String
                ? errorElement.GetString()
                : null;
            var description = root.TryGetProperty("error_description", out var descriptionElement) && descriptionElement.ValueKind == JsonValueKind.String
                ? descriptionElement.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(error))
            {
                return string.IsNullOrWhiteSpace(description) ? null : description;
            }

            return string.IsNullOrWhiteSpace(description) ? error : $"{error}: {description}";
        }
        catch (JsonException)
        {
            // Not JSON (for example an HTML page from a proxy): the status code alone is reported.
            return null;
        }
    }

    private static async Task<JsonDocument> ParseJsonObjectAsync(Stream stream, CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException("Keycloak token response is not a JSON object.", exception);
        }

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw new InvalidOperationException("Keycloak token response is not a JSON object.");
        }

        return document;
    }

    private static Uri BuildTokenUri(Uri baseAddress)
    {
        // Keep a path prefix (e.g. /auth): without a trailing slash, Uri would replace the last segment.
        var root = baseAddress.AbsolutePath.EndsWith('/')
            ? baseAddress
            : new UriBuilder(baseAddress) { Path = baseAddress.AbsolutePath + "/" }.Uri;

        return new Uri(root, TokenPath);
    }
}
