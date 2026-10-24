using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class HttpKeycloakHealthCheckTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"status":"UP","checks":[]}""", KeycloakHealthStatus.Ready)]
    [InlineData(HttpStatusCode.OK, """{"status":"DOWN"}""", KeycloakHealthStatus.Unhealthy)]
    [InlineData(HttpStatusCode.OK, "", KeycloakHealthStatus.Ready)]
    [InlineData(HttpStatusCode.OK, "not json", KeycloakHealthStatus.Ready)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"status":"DOWN"}""", KeycloakHealthStatus.Starting)]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", KeycloakHealthStatus.Unhealthy)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"status":"UP"}""", KeycloakHealthStatus.Unhealthy)]
    [InlineData(HttpStatusCode.InternalServerError, "", KeycloakHealthStatus.Unhealthy)]
    [InlineData(HttpStatusCode.NotFound, "", KeycloakHealthStatus.Unhealthy)]
    public async Task CheckAsync_MapsResponseToStatus(HttpStatusCode statusCode, string body, KeycloakHealthStatus expected)
    {
        var check = CreateCheck(_ => new HttpResponseMessage(statusCode) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

        var status = await check.CheckAsync(BaseAddress);

        Assert.Equal(expected, status);
    }

    [Fact]
    public async Task CheckAsync_ReturnsUnreachableWhenConnectionFails()
    {
        var check = CreateCheck(_ => throw new HttpRequestException("connection refused"));

        var status = await check.CheckAsync(BaseAddress);

        Assert.Equal(KeycloakHealthStatus.Unreachable, status);
    }

    [Fact]
    public async Task CheckAsync_ReturnsUnreachableWhenHttpClientTimesOut()
    {
        var check = CreateCheck(_ => throw new TaskCanceledException("timeout", new TimeoutException()));

        var status = await check.CheckAsync(BaseAddress);

        Assert.Equal(KeycloakHealthStatus.Unreachable, status);
    }

    [Fact]
    public async Task CheckAsync_PropagatesCallerCancellation()
    {
        var check = CreateCheck(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.CheckAsync(BaseAddress, cts.Token));
    }

    [Fact]
    public async Task CheckAsync_RequestsReadyEndpointUnderPathPrefix()
    {
        Uri? requested = null;
        var check = CreateCheck(request =>
        {
            requested = request.RequestUri;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        await check.CheckAsync(new Uri("http://localhost:8080/auth"));

        Assert.Equal(new Uri("http://localhost:8080/auth/health/ready"), requested);
    }

    [Fact]
    public async Task CheckAsync_RejectsRelativeBaseAddress()
    {
        var check = CreateCheck(_ => new HttpResponseMessage(HttpStatusCode.OK));

        await Assert.ThrowsAsync<ArgumentException>(() => check.CheckAsync(new Uri("/relative", UriKind.Relative)));
    }

    [Fact]
    public void Constructor_RejectsNullHttpClient()
    {
        Assert.Throws<ArgumentNullException>(() => new HttpKeycloakHealthCheck(null!));
    }

    [Fact]
    public async Task WaitUntilReadyAsync_ReturnsOnceReady()
    {
        var keycloak = new ScriptedKeycloak(KeycloakHealthStatus.Unreachable, KeycloakHealthStatus.Starting, KeycloakHealthStatus.Ready);

        await keycloak.CreateCheck().WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(10));

        Assert.Equal(3, keycloak.Requests);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_FailsAfterThreeConsecutiveUnhealthyObservations()
    {
        var keycloak = new ScriptedKeycloak(KeycloakHealthStatus.Unhealthy, KeycloakHealthStatus.Unhealthy, KeycloakHealthStatus.Unhealthy, KeycloakHealthStatus.Ready);

        await Assert.ThrowsAsync<InvalidOperationException>(() => keycloak.CreateCheck().WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(10)));

        Assert.Equal(3, keycloak.Requests);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_ResetsUnhealthyCountOnOtherStatus()
    {
        var keycloak = new ScriptedKeycloak(
            KeycloakHealthStatus.Unhealthy,
            KeycloakHealthStatus.Unhealthy,
            KeycloakHealthStatus.Starting,
            KeycloakHealthStatus.Unhealthy,
            KeycloakHealthStatus.Unhealthy,
            KeycloakHealthStatus.Ready);

        await keycloak.CreateCheck().WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(10));

        Assert.Equal(6, keycloak.Requests);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_TimesOutWithAddressAndLastStatus()
    {
        var keycloak = new ScriptedKeycloak(KeycloakHealthStatus.Starting);

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => keycloak.CreateCheck().WaitUntilReadyAsync(BaseAddress, TimeSpan.FromMilliseconds(100)));

        Assert.Contains(BaseAddress.ToString(), ex.Message);
        Assert.Contains("Starting", ex.Message);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_PropagatesCancellation()
    {
        var keycloak = new ScriptedKeycloak(KeycloakHealthStatus.Starting);
        var check = keycloak.CreateCheck(pollInterval: TimeSpan.FromMinutes(1));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.WaitUntilReadyAsync(BaseAddress, TimeSpan.FromMinutes(5), cts.Token));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task WaitUntilReadyAsync_RejectsNonPositiveTimeout(int seconds)
    {
        var keycloak = new ScriptedKeycloak(KeycloakHealthStatus.Ready);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => keycloak.CreateCheck().WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(seconds)));
    }

    private static HttpKeycloakHealthCheck CreateCheck(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(respond));
        return new HttpKeycloakHealthCheck(httpClient) { PollInterval = TimeSpan.FromMilliseconds(5) };
    }

    /// <summary>
    /// Answers each probe with the next scripted status; the last status repeats once the script runs out.
    /// </summary>
    private sealed class ScriptedKeycloak(params KeycloakHealthStatus[] statuses)
    {
        public int Requests { get; private set; }

        public HttpKeycloakHealthCheck CreateCheck(TimeSpan? pollInterval = null)
        {
            var httpClient = new HttpClient(new StubHttpMessageHandler(_ => Respond()));
            return new HttpKeycloakHealthCheck(httpClient) { PollInterval = pollInterval ?? TimeSpan.FromMilliseconds(5) };
        }

        private HttpResponseMessage Respond()
        {
            var status = statuses[Math.Min(Requests, statuses.Length - 1)];
            Requests++;

            return status switch
            {
                KeycloakHealthStatus.Ready => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"status":"UP"}""", Encoding.UTF8, "application/json") },
                KeycloakHealthStatus.Starting => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("""{"status":"DOWN"}""", Encoding.UTF8, "application/json") },
                KeycloakHealthStatus.Unhealthy => new HttpResponseMessage(HttpStatusCode.InternalServerError),
                _ => throw new HttpRequestException("connection refused"),
            };
        }
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(respond(request));
        }
    }
}
