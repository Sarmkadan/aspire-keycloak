using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakAdminTokenClientTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private const string TestPassword = "test-only-password";

    [Fact]
    public async Task GetAccessTokenAsync_PostsPasswordGrantAsForm()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;
        var client = CreateClient(
            request =>
            {
                captured = request;
                capturedBody = request.Content!.ReadAsStringAsync().Result;
                return TokenResponse("token-1", 300);
            },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        var token = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-1", token);
        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Post, captured!.Method);
        Assert.Equal("http://localhost:8080/realms/master/protocol/openid-connect/token", captured.RequestUri!.ToString());
        Assert.Equal("application/x-www-form-urlencoded", captured.Content!.Headers.ContentType!.MediaType);
        Assert.Contains("grant_type=password", capturedBody);
        Assert.Contains("client_id=admin-cli", capturedBody);
        Assert.Contains("username=admin", capturedBody);
        Assert.Contains($"password={TestPassword}", capturedBody);
    }

    [Fact]
    public async Task GetAccessTokenAsync_KeepsPathPrefixOfBaseAddress()
    {
        Uri? requested = null;
        var client = CreateClient(
            request =>
            {
                requested = request.RequestUri;
                return TokenResponse("token-1", 300);
            },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        await client.GetAccessTokenAsync(new Uri("http://localhost:8080/auth"));

        Assert.Equal("http://localhost:8080/auth/realms/master/protocol/openid-connect/token", requested!.ToString());
    }

    [Fact]
    public async Task GetAccessTokenAsync_ReturnsCachedTokenUntilThirtySecondsBeforeExpiry()
    {
        var requests = 0;
        var client = CreateClient(
            _ =>
            {
                requests++;
                return TokenResponse($"token-{requests}", 300);
            },
            out var clock,
            new KeycloakOptions { AdminPassword = TestPassword });

        var first = await client.GetAccessTokenAsync(BaseAddress);
        clock.Advance(TimeSpan.FromSeconds(269));
        var second = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-1", first);
        Assert.Equal("token-1", second);
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task GetAccessTokenAsync_RefreshesWithinThirtySecondsOfExpiry()
    {
        var requests = 0;
        var client = CreateClient(
            _ =>
            {
                requests++;
                return TokenResponse($"token-{requests}", 300);
            },
            out var clock,
            new KeycloakOptions { AdminPassword = TestPassword });

        await client.GetAccessTokenAsync(BaseAddress);
        clock.Advance(TimeSpan.FromSeconds(270));
        var refreshed = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-2", refreshed);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task GetAccessTokenAsync_DoesNotShareCacheAcrossBaseAddresses()
    {
        var requests = 0;
        var client = CreateClient(
            _ =>
            {
                requests++;
                return TokenResponse($"token-{requests}", 300);
            },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        await client.GetAccessTokenAsync(new Uri("http://localhost:8080"));
        var other = await client.GetAccessTokenAsync(new Uri("http://localhost:9090"));

        Assert.Equal("token-2", other);
        Assert.Equal(2, requests);
    }

    [Fact]
    public async Task GetAccessTokenAsync_ThrowsWhenPasswordIsNullWithoutSendingRequest()
    {
        var requests = 0;
        var client = CreateClient(
            _ =>
            {
                requests++;
                return TokenResponse("token-1", 300);
            },
            out _,
            new KeycloakOptions { AdminPassword = null });

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAccessTokenAsync(BaseAddress));
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task GetAccessTokenAsync_ThrowsHttpRequestExceptionOnErrorStatus()
    {
        var client = CreateClient(
            _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{}", Encoding.UTF8, "application/json") },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAccessTokenAsync(BaseAddress));
    }

    [Fact]
    public async Task GetAccessTokenAsync_ThrowsWhenResponseLacksAccessToken()
    {
        var client = CreateClient(
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"expires_in":300}""", Encoding.UTF8, "application/json") },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAccessTokenAsync(BaseAddress));
    }

    [Fact]
    public async Task GetAccessTokenAsync_IssuesOneRequestForConcurrentCallers()
    {
        var requests = 0;
        var client = CreateClient(
            _ =>
            {
                Interlocked.Increment(ref requests);
                Thread.Sleep(20);
                return TokenResponse("token-1", 300);
            },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        var tokens = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => client.GetAccessTokenAsync(BaseAddress)));

        Assert.All(tokens, token => Assert.Equal("token-1", token));
        Assert.Equal(1, requests);
    }

    private static KeycloakAdminTokenClient CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> respond,
        out ManualClock clock,
        KeycloakOptions options)
    {
        clock = new ManualClock(DateTimeOffset.UtcNow);
        var httpClient = new HttpClient(new StubHttpMessageHandler(respond));
        return new KeycloakAdminTokenClient(httpClient, options, clock);
    }

    private static HttpResponseMessage TokenResponse(string token, int expiresIn) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent($$"""{"access_token":"{{token}}","expires_in":{{expiresIn}}}""", Encoding.UTF8, "application/json"),
        };

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(respond(request));
        }
    }
}
