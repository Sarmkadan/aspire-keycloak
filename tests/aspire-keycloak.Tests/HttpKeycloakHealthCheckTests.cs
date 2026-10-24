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

    private static HttpKeycloakHealthCheck CreateCheck(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(respond));
        return new HttpKeycloakHealthCheck(httpClient);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(respond(request));
        }
    }
}
