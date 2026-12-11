using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;
using Microsoft.Extensions.Time.Testing;

namespace aspire_keycloak.Tests;

public class KeycloakAdminTokenClientResponseTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private const string TestPassword = "test-only-password";

    [Fact]
    public async Task GetAccessTokenAsync_401WithErrorBody_MessageContainsErrorDescriptionAndUserButNotPassword()
    {
        var client = CreateClient(
            _ => JsonResponse(HttpStatusCode.Unauthorized, """{"error":"invalid_grant","error_description":"Invalid user credentials"}"""),
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAccessTokenAsync(BaseAddress));

        Assert.Contains("invalid_grant", exception.Message);
        Assert.Contains("Invalid user credentials", exception.Message);
        Assert.Contains("admin", exception.Message);
        Assert.Equal(HttpStatusCode.Unauthorized, exception.StatusCode);
        Assert.DoesNotContain(TestPassword, exception.Message);
    }

    [Fact]
    public async Task GetAccessTokenAsync_ErrorWithHtmlBody_StillThrowsHttpRequestException()
    {
        var client = CreateClient(
            _ => JsonResponse(HttpStatusCode.BadGateway, "<html><body>Bad gateway</body></html>", "text/html"),
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAccessTokenAsync(BaseAddress));

        Assert.Equal(HttpStatusCode.BadGateway, exception.StatusCode);
        Assert.DoesNotContain(TestPassword, exception.Message);
    }

    [Fact]
    public async Task GetAccessTokenAsync_ExpiresInAsString_ThrowsInvalidOperationExceptionMentioningExpiresIn()
    {
        var client = CreateClient(
            _ => JsonResponse(HttpStatusCode.OK, """{"access_token":"token-1","expires_in":"300"}"""),
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAccessTokenAsync(BaseAddress));

        Assert.Contains("expires_in", exception.Message);
    }

    [Fact]
    public async Task GetAccessTokenAsync_HugeExpiresIn_ReturnsTokenAndCaches()
    {
        var requests = 0;
        var client = CreateClient(
            _ =>
            {
                requests++;
                return JsonResponse(HttpStatusCode.OK, """{"access_token":"token-1","expires_in":9223372036854775807}""");
            },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        var first = await client.GetAccessTokenAsync(BaseAddress);
        var second = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-1", first);
        Assert.Equal("token-1", second);
        Assert.Equal(1, requests);
    }

    [Fact]
    public async Task GetAccessTokenAsync_NegativeExpiresIn_ReturnsTokenWithoutCaching()
    {
        var requests = 0;
        var client = CreateClient(
            _ =>
            {
                requests++;
                return JsonResponse(HttpStatusCode.OK, $$"""{"access_token":"token-{{requests}}","expires_in":-1}""");
            },
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        var first = await client.GetAccessTokenAsync(BaseAddress);
        var second = await client.GetAccessTokenAsync(BaseAddress);

        Assert.Equal("token-1", first);
        Assert.Equal("token-2", second);
        Assert.Equal(2, requests);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("not json")]
    public async Task GetAccessTokenAsync_ArrayOrNonJsonBody_ThrowsInvalidOperationException(string body)
    {
        var client = CreateClient(
            _ => JsonResponse(HttpStatusCode.OK, body),
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAccessTokenAsync(BaseAddress));
    }

    [Fact]
    public async Task GetAccessTokenAsync_EmptyAccessToken_ThrowsInvalidOperationException()
    {
        var client = CreateClient(
            _ => JsonResponse(HttpStatusCode.OK, """{"access_token":"","expires_in":300}"""),
            out _,
            new KeycloakOptions { AdminPassword = TestPassword });

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.GetAccessTokenAsync(BaseAddress));
    }

    private static KeycloakAdminTokenClient CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> respond,
        out FakeTimeProvider clock,
        KeycloakOptions options)
    {
        clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var httpClient = new HttpClient(new StubHttpMessageHandler(respond));
        return new KeycloakAdminTokenClient(httpClient, options, clock);
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string body, string mediaType = "application/json") =>
        new(statusCode) { Content = new StringContent(body, Encoding.UTF8, mediaType) };
}
