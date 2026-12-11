using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class HttpKeycloakRealmProvisionerTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private const string TestPassword = "test-only-password";
    private const string TestClientSecret = "test-only-client-secret";
    private const string TestToken = "admin-token";
    private const string ClientUuid = "6f1c2a4e-0000-4000-8000-000000000001";

    [Fact]
    public async Task ListRealmsAsync_GetsAdminRealmsWithBearerToken()
    {
        HttpRequestMessage? captured = null;
        var provisioner = CreateProvisioner(
            request =>
            {
                captured = request;
                return JsonResponse(HttpStatusCode.OK, """[{"realm":"master"}]""");
            });

        await provisioner.ListRealmsAsync(BaseAddress);

        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Get, captured!.Method);
        Assert.Equal("http://localhost:8080/admin/realms", captured.RequestUri!.ToString());
        Assert.Equal("Bearer", captured.Headers.Authorization!.Scheme);
        Assert.Equal(TestToken, captured.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task ListRealmsAsync_ReturnsRealmNamesInServerOrder()
    {
        var provisioner = CreateProvisioner(
            _ => JsonResponse(HttpStatusCode.OK, """[{"realm":"master","enabled":true},{"realm":"tenant-a"},{"id":"x","realm":"tenant-b"}]"""));

        var realms = await provisioner.ListRealmsAsync(BaseAddress);

        Assert.Equal(["master", "tenant-a", "tenant-b"], realms);
    }

    [Fact]
    public async Task ListRealmsAsync_ReturnsEmptyListWhenNoRealms()
    {
        var provisioner = CreateProvisioner(_ => JsonResponse(HttpStatusCode.OK, "[]"));

        var realms = await provisioner.ListRealmsAsync(BaseAddress);

        Assert.Empty(realms);
    }

    [Fact]
    public async Task ListRealmsAsync_KeepsPathPrefixOfBaseAddress()
    {
        Uri? requested = null;
        var provisioner = CreateProvisioner(
            request =>
            {
                requested = request.RequestUri;
                return JsonResponse(HttpStatusCode.OK, "[]");
            });

        await provisioner.ListRealmsAsync(new Uri("http://localhost:8080/auth"));

        Assert.Equal("http://localhost:8080/auth/admin/realms", requested!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ListRealmsAsync_ThrowsHttpRequestExceptionOnFailureStatus(HttpStatusCode statusCode)
    {
        var provisioner = CreateProvisioner(_ => new HttpResponseMessage(statusCode));

        await Assert.ThrowsAsync<HttpRequestException>(() => provisioner.ListRealmsAsync(BaseAddress));
    }

    [Theory]
    [InlineData("""{"realm":"master"}""")]
    [InlineData("""[{"enabled":true}]""")]
    [InlineData("""[{"realm":42}]""")]
    [InlineData("""["master"]""")]
    public async Task ListRealmsAsync_ThrowsInvalidOperationExceptionForUnexpectedPayload(string body)
    {
        var provisioner = CreateProvisioner(_ => JsonResponse(HttpStatusCode.OK, body));

        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioner.ListRealmsAsync(BaseAddress));
    }

    [Fact]
    public async Task EnsureRealmAsync_CreatesRealmWhenMissing()
    {
        var (provisioner, requests) = CreateRecordingProvisioner(
            request => request.Method == HttpMethod.Get
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.Created));

        await provisioner.EnsureRealmAsync(BaseAddress, CreateRealm());

        Assert.Collection(
            requests,
            get =>
            {
                Assert.Equal(HttpMethod.Get, get.Method);
                Assert.Equal("/admin/realms/tenant-a", get.Target);
            },
            post =>
            {
                Assert.Equal(HttpMethod.Post, post.Method);
                Assert.Equal("/admin/realms", post.Target);

                var body = JsonNode.Parse(post.Body!)!;
                Assert.Equal("tenant-a", body["realm"]!.GetValue<string>());
                Assert.Equal("Tenant A", body["displayName"]!.GetValue<string>());
                Assert.True(body["enabled"]!.GetValue<bool>());
            });
    }

    [Fact]
    public async Task EnsureRealmAsync_UpdatesExistingRealmWithoutCreatingIt()
    {
        var (provisioner, requests) = CreateRecordingProvisioner(
            request => request.Method == HttpMethod.Get
                ? ExistingRealm()
                : new HttpResponseMessage(HttpStatusCode.NoContent));

        await provisioner.EnsureRealmAsync(BaseAddress, CreateRealm());

        Assert.Collection(
            requests,
            get => Assert.Equal(HttpMethod.Get, get.Method),
            put =>
            {
                Assert.Equal(HttpMethod.Put, put.Method);
                Assert.Equal("/admin/realms/tenant-a", put.Target);
                Assert.Equal("tenant-a", JsonNode.Parse(put.Body!)!["realm"]!.GetValue<string>());
            });
    }

    [Fact]
    public async Task EnsureRealmAsync_CreatesPublicClientWhenMissing()
    {
        var realm = CreateRealm();
        realm.Clients.Add(new KeycloakClientDefinition("spa")
        {
            RedirectUris = { "http://localhost:3000/*" },
            WebOrigins = { "http://localhost:3000" },
        });
        var (provisioner, requests) = CreateRecordingProvisioner(request => RespondToClientScenario(request, lookupBody: "[]"));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        var lookup = Assert.Single(requests, r => r.Target.Contains("/clients?", StringComparison.Ordinal));
        Assert.Equal(HttpMethod.Get, lookup.Method);
        Assert.Equal("/admin/realms/tenant-a/clients?clientId=spa", lookup.Target);

        var post = Assert.Single(requests, r => r.Method == HttpMethod.Post);
        Assert.Equal("/admin/realms/tenant-a/clients", post.Target);

        var body = JsonNode.Parse(post.Body!)!;
        Assert.Equal("spa", body["clientId"]!.GetValue<string>());
        Assert.True(body["enabled"]!.GetValue<bool>());
        Assert.True(body["publicClient"]!.GetValue<bool>());
        Assert.False(body.AsObject().ContainsKey("secret"));
        Assert.Equal("openid-connect", body["protocol"]!.GetValue<string>());
        Assert.Equal(["http://localhost:3000/*"], body["redirectUris"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(["http://localhost:3000"], body["webOrigins"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    [Fact]
    public async Task EnsureRealmAsync_UpdatesConfidentialClientByUuid()
    {
        var realm = CreateRealm();
        realm.Clients.Add(new KeycloakClientDefinition("api") { Secret = TestClientSecret });
        var lookupBody = $$"""[{"id":"{{ClientUuid}}","clientId":"api"}]""";
        var (provisioner, requests) = CreateRecordingProvisioner(request => RespondToClientScenario(request, lookupBody));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        Assert.DoesNotContain(requests, r => r.Method == HttpMethod.Post && r.Target.Contains("/clients", StringComparison.Ordinal));

        var put = Assert.Single(requests, r => r.Method == HttpMethod.Put && r.Target.Contains("/clients/", StringComparison.Ordinal));
        Assert.Equal($"/admin/realms/tenant-a/clients/{ClientUuid}", put.Target);

        var body = JsonNode.Parse(put.Body!)!;
        Assert.False(body["publicClient"]!.GetValue<bool>());
        Assert.Equal(TestClientSecret, body["secret"]!.GetValue<string>());
    }

    [Fact]
    public async Task EnsureRealmAsync_ThrowsHttpRequestExceptionWithStatusAndRealmOnFailure()
    {
        var provisioner = CreateProvisioner(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.EnsureRealmAsync(BaseAddress, CreateRealm()));

        Assert.Equal(HttpStatusCode.InternalServerError, exception.StatusCode);
        Assert.Contains("500", exception.Message, StringComparison.Ordinal);
        Assert.Contains("tenant-a", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnsureRealmAsync_ThrowsHttpRequestExceptionWhenClientCreationIsForbidden()
    {
        var realm = CreateRealm();
        realm.Clients.Add(new KeycloakClientDefinition("spa"));
        var (provisioner, _) = CreateRecordingProvisioner(request =>
            request.Method == HttpMethod.Post
                ? new HttpResponseMessage(HttpStatusCode.Forbidden)
                : RespondToClientScenario(request, lookupBody: "[]"));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => provisioner.EnsureRealmAsync(BaseAddress, realm));

        Assert.Equal(HttpStatusCode.Forbidden, exception.StatusCode);
        Assert.Contains("tenant-a", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnsureRealmAsync_ThrowsInvalidOperationExceptionWhenClientLookupLacksId()
    {
        var realm = CreateRealm();
        realm.Clients.Add(new KeycloakClientDefinition("spa"));
        var (provisioner, _) = CreateRecordingProvisioner(request => RespondToClientScenario(request, lookupBody: """[{"clientId":"spa"}]"""));

        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioner.EnsureRealmAsync(BaseAddress, realm));
    }

    [Fact]
    public async Task ImportRealmAsync_ThrowsFileNotFoundExceptionWhenFileIsMissing()
    {
        var provisioner = CreateProvisioner(_ => throw new InvalidOperationException("should not be called"));
        var missingPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing-realm.json");

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, missingPath));
    }

    [Fact]
    public async Task ImportRealmAsync_ThrowsInvalidDataExceptionWhenRealmPropertyIsMissing()
    {
        using var export = new TempExportFile("""{"displayName":"Tenant A"}""");
        var provisioner = CreateProvisioner(_ => throw new InvalidOperationException("should not be called"));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, export.FilePath));
    }

    [Theory]
    [InlineData("")]
    [InlineData("""{"realm":""")]
    [InlineData("""{"realm":"a",}""")]
    public async Task ImportRealmAsync_MalformedJson_ThrowsInvalidDataExceptionNamingFile(string content)
    {
        using var export = new TempExportFile(content);
        var (provisioner, requests) = CreateRecordingProvisioner(_ => throw new InvalidOperationException("should not be called"));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, export.FilePath));

        Assert.Contains(export.FilePath, exception.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<JsonException>(exception.InnerException);
        Assert.Empty(requests);
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("my realm")]
    public async Task ImportRealmAsync_InvalidRealmNameInFile_ThrowsInvalidDataExceptionBeforeAnyRequest(string realmName)
    {
        using var export = new TempExportFile($$"""{"realm":"{{realmName}}"}""");
        var (provisioner, requests) = CreateRecordingProvisioner(_ => throw new InvalidOperationException("should not be called"));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, export.FilePath, overwrite: true));

        Assert.Contains(export.FilePath, exception.Message, StringComparison.Ordinal);
        Assert.Contains(realmName, exception.Message, StringComparison.Ordinal);
        Assert.Empty(requests);
    }

    [Fact]
    public async Task ImportRealmAsync_MissingRealmProperty_MessageNamesFile()
    {
        using var export = new TempExportFile("""{"displayName":"Tenant A"}""");
        var (provisioner, requests) = CreateRecordingProvisioner(_ => throw new InvalidOperationException("should not be called"));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, export.FilePath));

        Assert.Contains(export.FilePath, exception.Message, StringComparison.Ordinal);
        Assert.Empty(requests);
    }

    [Fact]
    public async Task ImportRealmAsync_PostsFileContentWhenRealmIsMissing()
    {
        var json = CreateExportJson();
        using var export = new TempExportFile(json);
        var (provisioner, requests) = CreateRecordingProvisioner(request =>
            request.Method == HttpMethod.Get
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.Created));

        await provisioner.ImportRealmAsync(BaseAddress, export.FilePath);

        Assert.Collection(
            requests,
            lookup =>
            {
                Assert.Equal(HttpMethod.Get, lookup.Method);
                Assert.Equal("/admin/realms/tenant-a", lookup.Target);
            },
            post =>
            {
                Assert.Equal(HttpMethod.Post, post.Method);
                Assert.Equal("/admin/realms", post.Target);
                Assert.Equal(json, post.Body);
            });
    }

    [Fact]
    public async Task ImportRealmAsync_LeavesExistingRealmUntouchedWhenNotOverwriting()
    {
        using var export = new TempExportFile(CreateExportJson());
        var (provisioner, requests) = CreateRecordingProvisioner(_ => ExistingRealm());

        await provisioner.ImportRealmAsync(BaseAddress, export.FilePath, overwrite: false);

        var request = Assert.Single(requests);
        Assert.Equal(HttpMethod.Get, request.Method);
    }

    [Fact]
    public async Task ImportRealmAsync_DeletesExistingRealmBeforePostingWhenOverwriting()
    {
        var json = CreateExportJson();
        using var export = new TempExportFile(json);
        var (provisioner, requests) = CreateRecordingProvisioner(request =>
            request.Method == HttpMethod.Get
                ? ExistingRealm()
                : new HttpResponseMessage(request.Method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.NoContent));

        await provisioner.ImportRealmAsync(BaseAddress, export.FilePath, overwrite: true);

        Assert.Collection(
            requests,
            lookup => Assert.Equal(HttpMethod.Get, lookup.Method),
            delete =>
            {
                Assert.Equal(HttpMethod.Delete, delete.Method);
                Assert.Equal("/admin/realms/tenant-a", delete.Target);
            },
            post =>
            {
                Assert.Equal(HttpMethod.Post, post.Method);
                Assert.Equal(json, post.Body);
            });
    }

    [Fact]
    public async Task ImportRealmAsync_ThrowsHttpRequestExceptionWithStatusAndRealmWhenPostFails()
    {
        using var export = new TempExportFile(CreateExportJson());
        var provisioner = CreateProvisioner(request =>
            request.Method == HttpMethod.Get
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : JsonResponse(HttpStatusCode.Conflict, """{"errorMessage":"conflict"}"""));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, export.FilePath));

        Assert.Equal(HttpStatusCode.Conflict, exception.StatusCode);
        Assert.Contains("409", exception.Message, StringComparison.Ordinal);
        Assert.Contains("tenant-a", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportRealmAsync_PostFailsAfterDelete_MessageSaysRealmWasDeleted()
    {
        using var export = new TempExportFile(CreateExportJson());
        var provisioner = CreateProvisioner(request => request.Method switch
        {
            _ when request.Method == HttpMethod.Get => ExistingRealm(),
            _ when request.Method == HttpMethod.Delete => new HttpResponseMessage(HttpStatusCode.NoContent),
            _ => JsonResponse(HttpStatusCode.BadRequest, """{"errorMessage":"invalid"}"""),
        });

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, export.FilePath, overwrite: true));

        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.Contains("was deleted", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportRealmAsync_PostFailsWithoutDelete_MessageDoesNotMentionDeletion()
    {
        using var export = new TempExportFile(CreateExportJson());
        var provisioner = CreateProvisioner(request =>
            request.Method == HttpMethod.Get
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : JsonResponse(HttpStatusCode.BadRequest, """{"errorMessage":"invalid"}"""));

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, export.FilePath));

        Assert.Equal(HttpStatusCode.BadRequest, exception.StatusCode);
        Assert.DoesNotContain("deleted", exception.Message, StringComparison.Ordinal);
    }

    private static string CreateExportJson() => """{"realm":"tenant-a","enabled":true,"displayName":"Tenant A"}""";

    // Writes a realm export into a fresh temp directory and removes it on disposal.
    private sealed class TempExportFile : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        public TempExportFile(string content)
        {
            Directory.CreateDirectory(_directory);
            FilePath = Path.Combine(_directory, "realm-export.json");
            File.WriteAllText(FilePath, content, Encoding.UTF8);
        }

        public string FilePath { get; }

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }

    private static KeycloakRealmDefinition CreateRealm() => new("tenant-a") { DisplayName = "Tenant A" };

    private static HttpResponseMessage ExistingRealm() => JsonResponse(HttpStatusCode.OK, """{"realm":"tenant-a"}""");

    // Realm exists; client lookup answers with lookupBody; anything else succeeds.
    private static HttpResponseMessage RespondToClientScenario(RecordedRequest request, string lookupBody)
    {
        if (request.Method == HttpMethod.Get && request.Target.Contains("/clients?", StringComparison.Ordinal))
        {
            return JsonResponse(HttpStatusCode.OK, lookupBody);
        }

        if (request.Method == HttpMethod.Get)
        {
            return ExistingRealm();
        }

        return new HttpResponseMessage(request.Method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.NoContent);
    }

    private static HttpKeycloakRealmProvisioner CreateProvisioner(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        // Requests to the token endpoint get a token; everything else is answered by the test's delegate.
        var handler = new RoutingHttpMessageHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/protocol/openid-connect/token", StringComparison.Ordinal)
                ? JsonResponse(HttpStatusCode.OK, $$"""{"access_token":"{{TestToken}}","expires_in":300}""")
                : respond(request));

        var tokenClient = new KeycloakAdminTokenClient(
            new HttpClient(handler),
            new KeycloakOptions { AdminPassword = TestPassword });

        return new HttpKeycloakRealmProvisioner(new HttpClient(handler), tokenClient);
    }

    // Records every Admin API request (token requests excluded) with its body read while the request is still alive.
    private static (HttpKeycloakRealmProvisioner Provisioner, List<RecordedRequest> Requests) CreateRecordingProvisioner(
        Func<RecordedRequest, HttpResponseMessage> respond)
    {
        var requests = new List<RecordedRequest>();
        var handler = new RecordingHttpMessageHandler(async (request, body) =>
        {
            var recorded = new RecordedRequest(request.Method, request.RequestUri!.PathAndQuery, body);
            requests.Add(recorded);
            return respond(recorded);
        });

        var tokenClient = new KeycloakAdminTokenClient(
            new HttpClient(handler),
            new KeycloakOptions { AdminPassword = TestPassword });

        return (new HttpKeycloakRealmProvisioner(new HttpClient(handler), tokenClient), requests);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string body) =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record RecordedRequest(HttpMethod Method, string Target, string? Body);

    private sealed class RoutingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(respond(request));
        }
    }

    private sealed class RecordingHttpMessageHandler(Func<HttpRequestMessage, string?, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/protocol/openid-connect/token", StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, $$"""{"access_token":"{{TestToken}}","expires_in":300}""");
            }

            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return await respond(request, body);
        }
    }
}
