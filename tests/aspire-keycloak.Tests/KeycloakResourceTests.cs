using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakResourceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_RejectsNullOrWhitespaceName(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            new KeycloakResource(name!, new KeycloakOptions(), new FakeHealthCheck(), new FakeProvisioner()));
    }

    [Fact]
    public void Constructor_RejectsNullOptions()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new KeycloakResource("keycloak", null!, new FakeHealthCheck(), new FakeProvisioner()));
    }

    [Fact]
    public void Constructor_RejectsNullHealthCheck()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new KeycloakResource("keycloak", new KeycloakOptions(), null!, new FakeProvisioner()));
    }

    [Fact]
    public void Constructor_RejectsNullProvisioner()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new KeycloakResource("keycloak", new KeycloakOptions(), new FakeHealthCheck(), null!));
    }

    [Fact]
    public void Name_And_Options_RoundTripConstructorArguments()
    {
        var options = new KeycloakOptions();

        var resource = new KeycloakResource("keycloak", options, new FakeHealthCheck(), new FakeProvisioner());

        Assert.Equal("keycloak", resource.Name);
        Assert.Same(options, resource.Options);
    }

    [Fact]
    public async Task GetBaseAddressAsync_ThrowsBeforeBaseAddressIsSet()
    {
        var resource = CreateResource(baseAddress: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => resource.GetBaseAddressAsync());
    }

    [Theory]
    [InlineData("http://localhost:8080")]
    [InlineData("http://localhost:8080/")]
    public async Task GetAuthorityAsync_AppendsRealmPath(string baseAddress)
    {
        var resource = CreateResource(new Uri(baseAddress));

        var authority = await resource.GetAuthorityAsync("shop");

        Assert.Equal(new Uri("http://localhost:8080/realms/shop"), authority);
    }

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
        var resource = new KeycloakResource("keycloak", new KeycloakOptions(), new FakeHealthCheck(), new FakeProvisioner());
        if (baseAddress is not null)
        {
            resource.SetBaseAddress(baseAddress);
        }

        return resource;
    }
}
