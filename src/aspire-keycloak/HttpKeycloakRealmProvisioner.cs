using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// <see cref="IKeycloakRealmProvisioner"/> implementation that manages realms through the Keycloak Admin REST API
/// (<c>{baseAddress}/admin/realms</c>), authenticating each call with a bearer token from <see cref="KeycloakAdminTokenClient"/>.
/// </summary>
public sealed class HttpKeycloakRealmProvisioner : IKeycloakRealmProvisioner
{
    private const string AdminRealmsPath = "admin/realms";
    private const string ClientsSegment = "clients";
    private const string RealmProperty = "realm";
    private const string OpenIdConnectProtocol = "openid-connect";
    private const string JsonMediaType = "application/json";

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
    /// <remarks>
    /// Reads <c>GET {baseAddress}/admin/realms/{name}</c>: on 404 the realm is created with <c>POST {baseAddress}/admin/realms</c>,
    /// otherwise it is updated with <c>PUT</c>. Each client in <see cref="KeycloakRealmDefinition.Clients"/> is then looked up by
    /// <c>clientId</c> and created or updated the same way, so re-running against an existing realm never duplicates anything.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> or <paramref name="realm"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> is not an absolute URI.</exception>
    /// <exception cref="HttpRequestException">The Admin REST API returned a non-success status code; the message includes the status code and realm name.</exception>
    /// <exception cref="InvalidOperationException">The Admin REST API returned an unexpected client lookup payload.</exception>
    /// <exception cref="OperationCanceledException">The caller's <paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task EnsureRealmAsync(Uri baseAddress, KeycloakRealmDefinition realm, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentNullException.ThrowIfNull(realm);

        var token = await _tokenClient.GetAccessTokenAsync(baseAddress, cancellationToken).ConfigureAwait(false);
        var realmPath = $"{AdminRealmsPath}/{Uri.EscapeDataString(realm.Name)}";
        var realmBody = CreateRealmBody(realm);

        using var existing = await SendAdminRequestAsync(HttpMethod.Get, BuildAdminUri(baseAddress, realmPath), token, null, cancellationToken).ConfigureAwait(false);
        if (existing.StatusCode == HttpStatusCode.NotFound)
        {
            using var created = await SendAdminRequestAsync(HttpMethod.Post, BuildAdminUri(baseAddress, AdminRealmsPath), token, realmBody, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(created, realm.Name, "create realm");
        }
        else
        {
            EnsureSuccess(existing, realm.Name, "read realm");

            using var updated = await SendAdminRequestAsync(HttpMethod.Put, BuildAdminUri(baseAddress, realmPath), token, realmBody, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(updated, realm.Name, "update realm");
        }

        foreach (var client in realm.Clients)
        {
            await EnsureClientAsync(baseAddress, realm.Name, realmPath, client, token, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Reads the realm name from the top-level <c>realm</c> property of the export file and checks <c>GET {baseAddress}/admin/realms/{name}</c>.
    /// If the realm exists and <paramref name="overwrite"/> is <see langword="false"/>, nothing is changed. If it exists and
    /// <paramref name="overwrite"/> is <see langword="true"/>, it is deleted with <c>DELETE</c> first. The file content is then
    /// posted unchanged to <c>POST {baseAddress}/admin/realms</c>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="exportFilePath"/> is <see langword="null"/>, empty, or white space.</exception>
    /// <exception cref="FileNotFoundException">No file exists at <paramref name="exportFilePath"/>.</exception>
    /// <exception cref="InvalidDataException">
    /// The file is not valid JSON, is not a JSON object with a non-empty string <c>realm</c> property, or its <c>realm</c> value is not a valid realm name.
    /// Thrown before any HTTP request is sent; the message names the file.
    /// </exception>
    /// <exception cref="HttpRequestException">The Admin REST API returned a non-success status code; the message includes the status code and realm name. If the existing realm was deleted and the import then failed, the message says so.</exception>
    /// <exception cref="OperationCanceledException">The caller's <paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task ImportRealmAsync(Uri baseAddress, string exportFilePath, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportFilePath);

        if (!File.Exists(exportFilePath))
        {
            throw new FileNotFoundException("Realm export file was not found.", exportFilePath);
        }

        var content = await File.ReadAllTextAsync(exportFilePath, cancellationToken).ConfigureAwait(false);
        var realmName = ReadRealmName(exportFilePath, content);

        var token = await _tokenClient.GetAccessTokenAsync(baseAddress, cancellationToken).ConfigureAwait(false);
        var realmUri = BuildAdminUri(baseAddress, $"{AdminRealmsPath}/{Uri.EscapeDataString(realmName)}");

        var realmDeleted = false;
        using var existing = await _httpClient.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, realmUri, token), cancellationToken).ConfigureAwait(false);
        if (existing.StatusCode != HttpStatusCode.NotFound)
        {
            EnsureSuccess(existing, realmName, "read realm");

            if (!overwrite)
            {
                return;
            }

            using var deleted = await _httpClient.SendAsync(CreateAuthorizedRequest(HttpMethod.Delete, realmUri, token), cancellationToken).ConfigureAwait(false);
            EnsureSuccess(deleted, realmName, "delete realm");
            realmDeleted = true;
        }

        using var importRequest = CreateAuthorizedRequest(HttpMethod.Post, BuildAdminUri(baseAddress, AdminRealmsPath), token);
        importRequest.Content = new StringContent(content, Encoding.UTF8, JsonMediaType);

        using var imported = await _httpClient.SendAsync(importRequest, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(
            imported,
            realmName,
            "import realm",
            realmDeleted ? $" The existing realm '{realmName}' was deleted before the import failed." : string.Empty);
    }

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

    private async Task EnsureClientAsync(
        Uri baseAddress,
        string realmName,
        string realmPath,
        KeycloakClientDefinition client,
        string token,
        CancellationToken cancellationToken)
    {
        var clientsPath = $"{realmPath}/{ClientsSegment}";
        var lookupUri = BuildAdminUri(baseAddress, $"{clientsPath}?clientId={Uri.EscapeDataString(client.ClientId)}");
        var clientBody = CreateClientBody(client);

        using var lookup = await SendAdminRequestAsync(HttpMethod.Get, lookupUri, token, null, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(lookup, realmName, $"look up client '{client.ClientId}'");

        var matches = JsonNode.Parse(await lookup.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)) as JsonArray
            ?? throw new InvalidOperationException("Keycloak client lookup response is not a JSON array.");

        if (matches.Count == 0)
        {
            using var created = await SendAdminRequestAsync(HttpMethod.Post, BuildAdminUri(baseAddress, clientsPath), token, clientBody, cancellationToken).ConfigureAwait(false);
            EnsureSuccess(created, realmName, $"create client '{client.ClientId}'");
            return;
        }

        if (matches[0]?["id"] is not JsonValue idValue || !idValue.TryGetValue(out string? id) || string.IsNullOrEmpty(id))
        {
            throw new InvalidOperationException("Keycloak client lookup entry does not contain a string 'id' property.");
        }

        var clientPath = $"{clientsPath}/{Uri.EscapeDataString(id)}";
        using var updated = await SendAdminRequestAsync(HttpMethod.Put, BuildAdminUri(baseAddress, clientPath), token, clientBody, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(updated, realmName, $"update client '{client.ClientId}'");
    }

    private async Task<HttpResponseMessage> SendAdminRequestAsync(
        HttpMethod method,
        Uri requestUri,
        string token,
        JsonNode? body,
        CancellationToken cancellationToken)
    {
        using var request = CreateAuthorizedRequest(method, requestUri, token);
        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, JsonMediaType);
        }

        return await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private static void EnsureSuccess(HttpResponseMessage response, string realmName, string operation, string detail = "")
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        throw new HttpRequestException(
            $"Keycloak Admin API failed to {operation} in realm '{realmName}': {(int)response.StatusCode} {response.ReasonPhrase}.{detail}",
            null,
            response.StatusCode);
    }

    private static string ReadRealmName(string exportFilePath, string content)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(content);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Realm export file '{exportFilePath}' is not valid JSON: {ex.Message}", ex);
        }

        using (document)
        {
            var root = document.RootElement;

            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty(RealmProperty, out var nameElement)
                && nameElement.ValueKind == JsonValueKind.String
                && nameElement.GetString() is { Length: > 0 } realmName)
            {
                try
                {
                    _ = new KeycloakRealmDefinition(realmName);
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidDataException($"Realm export file '{exportFilePath}' has an invalid realm name '{realmName}': {ex.Message}", ex);
                }

                return realmName;
            }
        }

        throw new InvalidDataException($"Realm export file '{exportFilePath}' does not contain a non-empty string 'realm' property.");
    }

    private static JsonObject CreateRealmBody(KeycloakRealmDefinition realm) => new()
    {
        [RealmProperty] = realm.Name,
        ["displayName"] = realm.DisplayName,
        ["enabled"] = realm.Enabled,
    };

    private static JsonObject CreateClientBody(KeycloakClientDefinition client)
    {
        var body = new JsonObject
        {
            ["clientId"] = client.ClientId,
            ["enabled"] = true,
            ["publicClient"] = client.Secret is null,
            ["redirectUris"] = ToJsonArray(client.RedirectUris),
            ["webOrigins"] = ToJsonArray(client.WebOrigins),
            ["protocol"] = OpenIdConnectProtocol,
        };

        // Confidential clients only: a null secret keeps the client public and must not be sent at all.
        if (client.Secret is not null)
        {
            body["secret"] = client.Secret;
        }

        return body;
    }

    private static JsonArray ToJsonArray(IEnumerable<string> values) =>
        new(values.Select(value => (JsonNode?)value).ToArray());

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
