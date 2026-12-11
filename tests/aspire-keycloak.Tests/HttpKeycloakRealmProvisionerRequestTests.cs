using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class HttpKeycloakRealmProvisionerRequestTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private const string TestPassword = "test-only-password";
    private const string TestToken = "admin-token";
    private const string TokenPathSuffix = "/protocol/openid-connect/token";

    [Fact]
    public async Task EnsureRealmAsync_EscapesRealmNameInPath()
    {
        var realm = new KeycloakRealmDefinition("a+b&c%d");
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: false));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        Assert.Equal("GET http://localhost:8080/admin/realms/a%2Bb%26c%25d", Sequence(handler).First());
    }

    [Fact]
    public async Task EnsureRealmAsync_EscapesClientIdInLookupQuery()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        realm.Clients.Add(new KeycloakClientDefinition("web&first=1"));
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: true));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        var lookup = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Get && r.Uri.Contains("/clients?"));
        Assert.EndsWith("/clients?clientId=web%26first%3D1", lookup.Uri);
    }

    [Fact]
    public async Task EnsureRealmAsync_EscapesClientUuidInUpdatePath()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        realm.Clients.Add(new KeycloakClientDefinition("api"));
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: true, clientLookupBody: """[{"id":"a/b"}]"""));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        var update = Assert.Single(handler.Requests, r => r.Method == HttpMethod.Put && r.Uri.Contains("/clients/"));
        Assert.EndsWith("/clients/a%2Fb", update.Uri);
    }

    [Fact]
    public async Task EnsureRealmAsync_KeepsPathPrefix()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        realm.Clients.Add(new KeycloakClientDefinition("api"));
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: false));

        await provisioner.EnsureRealmAsync(new Uri("http://localhost:8080/auth"), realm);

        Assert.NotEmpty(handler.Requests);
        Assert.All(handler.Requests, r => Assert.StartsWith("http://localhost:8080/auth/admin/realms", r.Uri));
    }

    [Fact]
    public async Task EnsureRealmAsync_TwoNewClients_SendsSixRequestsInDeclarationOrder()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        realm.Clients.Add(new KeycloakClientDefinition("api"));
        realm.Clients.Add(new KeycloakClientDefinition("web"));
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: true, clientLookupBody: "[]"));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        Assert.Equal(
            new[]
            {
                "GET http://localhost:8080/admin/realms/tenant-a",
                "PUT http://localhost:8080/admin/realms/tenant-a",
                "GET http://localhost:8080/admin/realms/tenant-a/clients?clientId=api",
                "POST http://localhost:8080/admin/realms/tenant-a/clients",
                "GET http://localhost:8080/admin/realms/tenant-a/clients?clientId=web",
                "POST http://localhost:8080/admin/realms/tenant-a/clients",
            },
            Sequence(handler));
    }

    [Fact]
    public async Task EnsureRealmAsync_AllRequestsCarryBearerToken()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        realm.Clients.Add(new KeycloakClientDefinition("api"));
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: true));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        Assert.NotEmpty(handler.Requests);
        Assert.All(handler.Requests, r => Assert.Equal($"Bearer {TestToken}", r.Authorization));
    }

    [Fact]
    public async Task EnsureRealmAsync_RealmReadFails_SendsNoWrites()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        var (provisioner, handler) = CreateProvisioner(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => provisioner.EnsureRealmAsync(BaseAddress, realm));

        Assert.Contains("read realm", ex.Message);
        Assert.Contains("tenant-a", ex.Message);
        Assert.Single(handler.Requests);
        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post || r.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task EnsureRealmAsync_ClientLookupReturnsObject_ThrowsInvalidOperationException()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        realm.Clients.Add(new KeycloakClientDefinition("api"));
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: true, clientLookupBody: "{}"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => provisioner.EnsureRealmAsync(BaseAddress, realm));

        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task EnsureRealmAsync_SecondRunAgainstExistingClient_SendsPutNotPost()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        realm.Clients.Add(new KeycloakClientDefinition("api"));
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: true, clientLookupBody: """[{"id":"existing-uuid"}]"""));

        await provisioner.EnsureRealmAsync(BaseAddress, realm);

        Assert.DoesNotContain(handler.Requests, r => r.Method == HttpMethod.Post);
        Assert.Single(handler.Requests, r => r.Method == HttpMethod.Put && r.Uri.EndsWith("/clients/existing-uuid", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EnsureRealmAsync_NullArguments_ThrowArgumentNullException()
    {
        var realm = new KeycloakRealmDefinition("tenant-a");
        var (provisioner, handler) = CreateProvisioner(r => AdminResponse(r, realmExists: true));

        await Assert.ThrowsAsync<ArgumentNullException>(() => provisioner.EnsureRealmAsync(null!, realm));
        await Assert.ThrowsAsync<ArgumentNullException>(() => provisioner.EnsureRealmAsync(BaseAddress, null!));

        Assert.Empty(handler.Requests);
    }

    private static (HttpKeycloakRealmProvisioner Provisioner, RecordingHttpMessageHandler Handler) CreateProvisioner(
        Func<RecordedRequest, HttpResponseMessage> respond)
    {
        var handler = new RecordingHttpMessageHandler(respond);
        var tokenClient = new KeycloakAdminTokenClient(
            new HttpClient(handler),
            new KeycloakOptions { AdminPassword = TestPassword });

        return (new HttpKeycloakRealmProvisioner(new HttpClient(handler), tokenClient), handler);
    }

    // Answers the Admin API the way a Keycloak server does for the calls EnsureRealmAsync makes.
    private static HttpResponseMessage AdminResponse(RecordedRequest request, bool realmExists, string clientLookupBody = "[]")
    {
        if (request.Method == HttpMethod.Get && request.Uri.Contains("/clients?", StringComparison.Ordinal))
        {
            return JsonResponse(HttpStatusCode.OK, clientLookupBody);
        }

        if (request.Method == HttpMethod.Get)
        {
            return realmExists
                ? JsonResponse(HttpStatusCode.OK, """{"realm":"tenant-a"}""")
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        return request.Method == HttpMethod.Post
            ? new HttpResponseMessage(HttpStatusCode.Created)
            : new HttpResponseMessage(HttpStatusCode.NoContent);
    }

    private static IEnumerable<string> Sequence(RecordingHttpMessageHandler handler) =>
        handler.Requests.Select(r => $"{r.Method} {r.Uri}");

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string body) =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed record RecordedRequest(HttpMethod Method, string Uri, string? Authorization, string? Body);

    // Answers token requests itself and records every other request, reading its body while the request is alive.
    private sealed class RecordingHttpMessageHandler(Func<RecordedRequest, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith(TokenPathSuffix, StringComparison.Ordinal))
            {
                return JsonResponse(HttpStatusCode.OK, $$"""{"access_token":"{{TestToken}}","expires_in":300}""");
            }

            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            var recorded = new RecordedRequest(
                request.Method,
                request.RequestUri!.AbsoluteUri,
                request.Headers.Authorization?.ToString(),
                body);
            Requests.Add(recorded);

            return respond(recorded);
        }
    }
}
