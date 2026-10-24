using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class HttpKeycloakRealmProvisionerTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private const string TestPassword = "test-only-password";
    private const string TestToken = "admin-token";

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
    public async Task EnsureRealmAsync_IsNotImplementedYet()
    {
        var provisioner = CreateProvisioner(_ => throw new InvalidOperationException("should not be called"));

        await Assert.ThrowsAsync<NotImplementedException>(() =>
            provisioner.EnsureRealmAsync(BaseAddress, new KeycloakRealmDefinition("tenant-a")));
    }

    [Fact]
    public async Task ImportRealmAsync_IsNotImplementedYet()
    {
        var provisioner = CreateProvisioner(_ => throw new InvalidOperationException("should not be called"));

        await Assert.ThrowsAsync<NotImplementedException>(() =>
            provisioner.ImportRealmAsync(BaseAddress, "realm.json"));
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

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string body) =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class RoutingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(respond(request));
        }
    }
}
