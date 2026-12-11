using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakAdminTokenClientEdgeTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private const string TestPassword = "test-only-password";

    [Fact]
    public async Task GetAccessTokenAsync_RelativeBaseAddress_ThrowsArgumentExceptionWithoutRequest()
    {
        var handler = new CountingHandler(_ => TokenResponse("token-1", 300));
        var client = CreateClient(handler, new KeycloakOptions { AdminPassword = TestPassword });

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => client.GetAccessTokenAsync(new Uri("/kc", UriKind.Relative)));

        Assert.Equal("baseAddress", exception.ParamName);
        Assert.Equal(0, handler.Count);
    }

    [Fact]
    public async Task GetAccessTokenAsync_NullBaseAddress_ThrowsArgumentNullException()
    {
        var client = CreateClient(new CountingHandler(_ => TokenResponse("token-1", 300)), new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<ArgumentNullException>(() => client.GetAccessTokenAsync(null!));
    }

    [Fact]
    public async Task GetAccessTokenAsync_FailureIsNotCached()
    {
        var handler = new CountingHandler(call => call == 1
            ? Json(HttpStatusCode.InternalServerError, "{}")
            : TokenResponse("token-2", 300));
        var client = CreateClient(handler, new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAccessTokenAsync(BaseAddress));
        var token = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-2", token);
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task GetAccessTokenAsync_MissingExpiresIn_ThrowsInvalidOperationExceptionAndDoesNotCache()
    {
        var handler = new CountingHandler(call => call == 1
            ? Json(HttpStatusCode.OK, """{"access_token":"t"}""")
            : TokenResponse("token-2", 300));
        var client = CreateClient(handler, new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAccessTokenAsync(BaseAddress));
        var token = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-2", token);
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task GetAccessTokenAsync_AlreadyCancelledToken_ThrowsOperationCanceledWithoutRequest()
    {
        var handler = new CountingHandler(_ => TokenResponse("token-1", 300));
        var client = CreateClient(handler, new KeycloakOptions { AdminPassword = TestPassword });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAccessTokenAsync(BaseAddress, cts.Token));

        Assert.Equal(0, handler.Count);
    }

    [Fact]
    public async Task GetAccessTokenAsync_SwitchingBackToFirstBaseAddress_RequestsAgain()
    {
        var handler = new CountingHandler(call => TokenResponse($"token-{call}", 300));
        var client = CreateClient(handler, new KeycloakOptions { AdminPassword = TestPassword });
        var first = new Uri("http://localhost:8080");
        var second = new Uri("http://localhost:9090");

        await client.GetAccessTokenAsync(first);
        await client.GetAccessTokenAsync(second);
        var third = await client.GetAccessTokenAsync(first);

        // The cache holds a single entry, so returning to the first base address evicts nothing it can reuse.
        Assert.Equal("token-3", third);
        Assert.Equal(3, handler.Count);
    }

    [Fact]
    public async Task GetAccessTokenAsync_LifetimeShorterThanRefreshMargin_RequestsEveryCall()
    {
        var handler = new CountingHandler(call => TokenResponse($"token-{call}", 20));
        var client = CreateClient(handler, new KeycloakOptions { AdminPassword = TestPassword });

        var first = await client.GetAccessTokenAsync(BaseAddress);
        var second = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-1", first);
        Assert.Equal("token-2", second);
        Assert.Equal(2, handler.Count);
    }

    [Fact]
    public async Task GetAccessTokenAsync_GateIsReleasedAfterFailure()
    {
        var handler = new CountingHandler(call => call == 1
            ? Json(HttpStatusCode.InternalServerError, "{}")
            : TokenResponse("token-2", 300));
        var client = CreateClient(handler, new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAccessTokenAsync(BaseAddress));
        var token = await client.GetAccessTokenAsync(BaseAddress).WaitAsync(TimeSpan.FromSeconds(1));

        Assert.Equal("token-2", token);
    }

    [Fact]
    public async Task GetAccessTokenAsync_UsesAdminUsernameFromOptions()
    {
        var handler = new CountingHandler(_ => TokenResponse("token-1", 300));
        var client = CreateClient(handler, new KeycloakOptions { AdminUsername = "root", AdminPassword = TestPassword });

        await client.GetAccessTokenAsync(BaseAddress);

        Assert.Single(handler.Bodies);
        Assert.Contains("username=root", handler.Bodies[0]);
    }

    private static KeycloakAdminTokenClient CreateClient(CountingHandler handler, KeycloakOptions options)
    {
        var httpClient = new HttpClient(handler);
        return new KeycloakAdminTokenClient(httpClient, options, new FixedTimeProvider(DateTimeOffset.UtcNow));
    }

    private static HttpResponseMessage TokenResponse(string token, int expiresIn) =>
        Json(HttpStatusCode.OK, $$"""{"access_token":"{{token}}","expires_in":{{expiresIn}}}""");

    private static HttpResponseMessage Json(HttpStatusCode statusCode, string body) =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CountingHandler(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Count { get; private set; }

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            Bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            return respond(Count);
        }
    }
}
