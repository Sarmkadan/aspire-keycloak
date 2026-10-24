using System.Net.Http.Headers;
using System.Text.Json;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// <see cref="IKeycloakRealmProvisioner"/> implementation that manages realms through the Keycloak Admin REST API
/// (<c>{baseAddress}/admin/realms</c>), authenticating each call with a bearer token from <see cref="KeycloakAdminTokenClient"/>.
/// </summary>
public sealed class HttpKeycloakRealmProvisioner : IKeycloakRealmProvisioner
{
    private const string AdminRealmsPath = "admin/realms";
    private const string RealmProperty = "realm";

    private readonly HttpClient _httpClient;
    private readonly KeycloakAdminTokenClient _tokenClient;

    /// <summary>
    /// Creates an HTTP-based realm provisioner.
    /// </summary>
    /// <param name="httpClient">Client used to call the Keycloak Admin REST API.</param>
    /// <param name="tokenClient">Source of admin bearer tokens for the Admin REST API.</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> or <paramref name="tokenClient"/> is <see langword="null"/>.</exception>
    public HttpKeycloakRealmProvisioner(HttpClient httpClient, KeycloakAdminTokenClient tokenClient)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(tokenClient);

        _httpClient = httpClient;
        _tokenClient = tokenClient;
    }

    /// <inheritdoc />
    /// <exception cref="NotImplementedException">Realm upsert is not implemented yet.</exception>
    public Task EnsureRealmAsync(Uri baseAddress, KeycloakRealmDefinition realm, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    /// <exception cref="NotImplementedException">Realm import is not implemented yet.</exception>
    public Task ImportRealmAsync(Uri baseAddress, string exportFilePath, bool overwrite = false, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException();

    /// <inheritdoc />
    /// <remarks>
    /// Issues <c>GET {baseAddress}/admin/realms</c> and returns the <c>realm</c> property of each element, in the order the server returned them.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> is not an absolute URI.</exception>
    /// <exception cref="HttpRequestException">The Admin REST API returned a non-success status code.</exception>
    /// <exception cref="InvalidOperationException">The response is not a JSON array of objects with a string <c>realm</c> property.</exception>
    /// <exception cref="OperationCanceledException">The caller's <paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<IReadOnlyList<string>> ListRealmsAsync(Uri baseAddress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);

        var token = await _tokenClient.GetAccessTokenAsync(baseAddress, cancellationToken).ConfigureAwait(false);

        using var request = CreateAuthorizedRequest(HttpMethod.Get, BuildAdminUri(baseAddress, AdminRealmsPath), token);
        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("Keycloak realm list response is not a JSON array.");
        }

        var realms = new List<string>();
        foreach (var element in root.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(RealmProperty, out var nameElement)
                || nameElement.ValueKind != JsonValueKind.String)
            {
                throw new InvalidOperationException("Keycloak realm list entry does not contain a string 'realm' property.");
            }

            realms.Add(nameElement.GetString()!);
        }

        return realms;
    }

    private static HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, Uri requestUri, string token)
    {
        var request = new HttpRequestMessage(method, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static Uri BuildAdminUri(Uri baseAddress, string relativePath)
    {
        // Keep a path prefix (e.g. /auth): without a trailing slash, Uri would replace the last segment.
        var root = baseAddress.AbsolutePath.EndsWith('/')
            ? baseAddress
            : new UriBuilder(baseAddress) { Path = baseAddress.AbsolutePath + "/" }.Uri;

        return new Uri(root, relativePath);
    }
}
