using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakResourceTests
{
    [Fact]
    public async Task GetConnectionStringAsync_IncludesClientId()
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var connectionString = await resource.GetConnectionStringAsync("shop", "shop-api");

        Assert.Equal("Endpoint=http://localhost:8080;Realm=shop;ClientId=shop-api", connectionString);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetConnectionStringAsync_OmitsClientIdWhenBlank(string? clientId)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var connectionString = await resource.GetConnectionStringAsync("shop", clientId);

        Assert.Equal("Endpoint=http://localhost:8080;Realm=shop", connectionString);
    }

    [Fact]
    public async Task GetConnectionStringAsync_KeepsPathPrefixWithoutTrailingSlash()
    {
        var resource = CreateResource(new Uri("http://localhost:8080/auth/"));

        var connectionString = await resource.GetConnectionStringAsync("shop");

        Assert.Equal("Endpoint=http://localhost:8080/auth;Realm=shop", connectionString);
    }

    [Fact]
    public async Task GetConnectionStringAsync_RejectsEmptyRealm()
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        await Assert.ThrowsAsync<ArgumentException>(() => resource.GetConnectionStringAsync(" "));
    }

    [Fact]
    public async Task GetConnectionStringAsync_ThrowsBeforeBaseAddressIsSet()
    {
        var resource = CreateResource(baseAddress: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => resource.GetConnectionStringAsync("shop"));
    }

    private static KeycloakResource CreateResource(Uri? baseAddress)
    {
        var resource = new KeycloakResource("keycloak", new KeycloakOptions(), new NoOpHealthCheck(), new NoOpProvisioner());
        if (baseAddress is not null)
        {
            resource.SetBaseAddress(baseAddress);
        }

        return resource;
    }

    private sealed class NoOpHealthCheck : IKeycloakHealthCheck
    {
        public Task<KeycloakHealthStatus> CheckAsync(Uri baseAddress, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task WaitUntilReadyAsync(Uri baseAddress, TimeSpan timeout, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private sealed class NoOpProvisioner : IKeycloakRealmProvisioner
    {
        public Task EnsureRealmAsync(Uri baseAddress, KeycloakRealmDefinition realm, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task ImportRealmAsync(Uri baseAddress, string exportFilePath, bool overwrite = false, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> ListRealmsAsync(Uri baseAddress, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
