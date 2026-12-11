using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests.Live;

/// <summary>
/// Verifies the Keycloak HTTP contract assumed by the library against a running instance. Every test is skipped
/// unless <c>KEYCLOAK_TEST_URL</c> and <c>KEYCLOAK_TEST_ADMIN_PASSWORD</c> are set. Realms created by a test are
/// deleted again in <see cref="DisposeAsync"/>.
/// </summary>
public sealed class LiveKeycloakTests : IAsyncLifetime
{
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromMinutes(2);

    private readonly LiveKeycloakSettings _settings = LiveKeycloakSettings.Load();
    private readonly HttpClient _http = new();
    private readonly KeycloakAdminTokenClient _tokenClient;
    private readonly HttpKeycloakRealmProvisioner _provisioner;
    private readonly Uri _root;
    private readonly List<string> _createdRealms = [];
    private string? _tempDirectory;

    /// <summary>
    /// Builds the clients under test from the configured settings. Only runs for tests that are not skipped.
    /// </summary>
    public LiveKeycloakTests()
    {
        _tokenClient = new KeycloakAdminTokenClient(_http, CreateOptions(_settings.AdminPassword));
        _provisioner = new HttpKeycloakRealmProvisioner(_http, _tokenClient);

        // A trailing slash makes relative admin paths keep the base path prefix, if the server has one.
        _root = new Uri(_settings.BaseAddress.AbsoluteUri.TrimEnd('/') + "/");
    }

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        try
        {
            foreach (var realm in _createdRealms)
            {
                using var response = await SendAdminAsync(HttpMethod.Delete, $"admin/realms/{realm}");
                if (response.StatusCode != HttpStatusCode.NotFound)
                {
                    response.EnsureSuccessStatusCode();
                }
            }
        }
        finally
        {
            if (_tempDirectory is not null && Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, recursive: true);
            }

            _http.Dispose();
        }
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task TokenClient_ReturnsNonEmptyToken()
    {
        var token = await _tokenClient.GetAccessTokenAsync(_settings.BaseAddress);

        Assert.False(string.IsNullOrWhiteSpace(token));
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task TokenClient_WrongPassword_ThrowsHttpRequestExceptionWith401()
    {
        var client = new KeycloakAdminTokenClient(_http, CreateOptions(Guid.NewGuid().ToString("N")));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAccessTokenAsync(_settings.BaseAddress));

        Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task HealthCheck_ManagementAddress_ReportsReady()
    {
        var healthCheck = new HttpKeycloakHealthCheck(_http);

        await healthCheck.WaitUntilReadyAsync(_settings.ManagementAddress, ReadyTimeout);
        var status = await healthCheck.CheckAsync(_settings.ManagementAddress);

        Assert.Equal(KeycloakHealthStatus.Ready, status);
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task EnsureRealm_CreatesRealmVisibleInList()
    {
        var realm = NewRealmName();

        await _provisioner.EnsureRealmAsync(_settings.BaseAddress, new KeycloakRealmDefinition(realm));
        var realms = await _provisioner.ListRealmsAsync(_settings.BaseAddress);

        Assert.Contains(realm, realms);
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task EnsureRealm_RunTwice_IsIdempotent()
    {
        var realm = NewRealmName();
        var definition = new KeycloakRealmDefinition(realm);
        await _provisioner.EnsureRealmAsync(_settings.BaseAddress, definition);

        var secondRun = await Record.ExceptionAsync(() => _provisioner.EnsureRealmAsync(_settings.BaseAddress, definition));
        var realms = await _provisioner.ListRealmsAsync(_settings.BaseAddress);

        Assert.Null(secondRun);
        Assert.Equal(1, realms.Count(name => name == realm));
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task EnsureRealm_PublicAndConfidentialClients_CanBeLookedUp()
    {
        var realm = NewRealmName();
        var definition = new KeycloakRealmDefinition(realm);
        definition.Clients.Add(new KeycloakClientDefinition("web") { RedirectUris = { "http://localhost:5000/*" } });
        definition.Clients.Add(new KeycloakClientDefinition("api") { Secret = Guid.NewGuid().ToString("N") });
        await _provisioner.EnsureRealmAsync(_settings.BaseAddress, definition);

        var web = await GetClientsAsync(realm, "web");
        var api = await GetClientsAsync(realm, "api");

        Assert.Single(web);
        Assert.True(web[0]!["publicClient"]!.GetValue<bool>());
        Assert.Single(api);
        Assert.False(api[0]!["publicClient"]!.GetValue<bool>());
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task EnsureRealm_UpdatesDisplayName()
    {
        var realm = NewRealmName();
        var definition = new KeycloakRealmDefinition(realm) { DisplayName = "First" };
        await _provisioner.EnsureRealmAsync(_settings.BaseAddress, definition);

        definition.DisplayName = "Second";
        await _provisioner.EnsureRealmAsync(_settings.BaseAddress, definition);
        var json = await GetJsonAsync($"admin/realms/{realm}");

        Assert.Equal("Second", json?["displayName"]?.GetValue<string>());
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task ImportRealm_FromExportFile_CreatesRealm()
    {
        var realm = NewRealmName();
        var path = WriteExportFile(realm, new JsonObject { ["realm"] = realm, ["enabled"] = true });

        await _provisioner.ImportRealmAsync(_settings.BaseAddress, path);
        var realms = await _provisioner.ListRealmsAsync(_settings.BaseAddress);

        Assert.Contains(realm, realms);
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task ImportRealm_OverwriteFalse_LeavesExistingRealm()
    {
        var realm = NewRealmName();
        await _provisioner.EnsureRealmAsync(_settings.BaseAddress, new KeycloakRealmDefinition(realm) { DisplayName = "Original" });
        var path = WriteExportFile(realm, new JsonObject { ["realm"] = realm, ["enabled"] = true, ["displayName"] = "Imported" });

        await _provisioner.ImportRealmAsync(_settings.BaseAddress, path, overwrite: false);
        var json = await GetJsonAsync($"admin/realms/{realm}");

        Assert.Equal("Original", json?["displayName"]?.GetValue<string>());
    }

    [LiveKeycloakFact]
    [Trait("Category", "Live")]
    public async Task ResourceInitialize_EndToEnd_AuthorityServesDiscoveryDocument()
    {
        var realm = NewRealmName();
        var options = CreateOptions(_settings.AdminPassword);
        options.StartupTimeout = ReadyTimeout;
        options.Realms.Add(new KeycloakRealmDefinition(realm));
        var resource = new KeycloakResource(
            "keycloak-live",
            options,
            new HttpKeycloakHealthCheck(_http),
            new HttpKeycloakRealmProvisioner(_http, _tokenClient));
        resource.SetBaseAddress(_settings.BaseAddress);

        // KNOWN DEFECT (library, src/ not changed): KeycloakResource.InitializeAsync gates on {base}/health/ready, the main
        // HTTP port. Keycloak 26.0 serves health only on the management port (9000), so on 26.0 the probe gets 404,
        // is counted as Unhealthy three times and InitializeAsync throws InvalidOperationException. Fixing it needs a
        // separate management address on KeycloakResource. Until then this test fails against 26.0.
        await resource.InitializeAsync();

        var authority = await resource.GetAuthorityAsync(realm);
        using var response = await _http.GetAsync($"{authority.AbsoluteUri}/.well-known/openid-configuration");
        var document = JsonNode.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(authority.AbsoluteUri, document?["issuer"]?.GetValue<string>());
    }

    private KeycloakOptions CreateOptions(string password) => new()
    {
        AdminUsername = _settings.AdminUsername,
        AdminPassword = password,
    };

    /// <summary>
    /// Returns a new realm name of the form <c>it-</c> plus 12 hex characters and registers it for deletion.
    /// </summary>
    private string NewRealmName()
    {
        var name = "it-" + Guid.NewGuid().ToString("N")[..12];
        _createdRealms.Add(name);
        return name;
    }

    private Uri Admin(string relativePath) => new(_root, relativePath);

    private async Task<HttpResponseMessage> SendAdminAsync(HttpMethod method, string relativePath)
    {
        var token = await _tokenClient.GetAccessTokenAsync(_settings.BaseAddress);
        using var request = new HttpRequestMessage(method, Admin(relativePath));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await _http.SendAsync(request);
    }

    private async Task<JsonNode?> GetJsonAsync(string relativePath)
    {
        using var response = await SendAdminAsync(HttpMethod.Get, relativePath);
        response.EnsureSuccessStatusCode();

        return JsonNode.Parse(await response.Content.ReadAsStringAsync());
    }

    private async Task<JsonArray> GetClientsAsync(string realm, string clientId) =>
        (JsonArray)(await GetJsonAsync($"admin/realms/{realm}/clients?clientId={clientId}"))!;

    private string WriteExportFile(string realm, JsonObject content)
    {
        _tempDirectory ??= Directory.CreateDirectory(
            Path.Combine(Path.GetTempPath(), "aspire-keycloak-live-" + Guid.NewGuid().ToString("N"))).FullName;

        var path = Path.Combine(_tempDirectory, realm + ".json");
        File.WriteAllText(path, content.ToJsonString());

        return path;
    }
}
