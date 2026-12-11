using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakResourceGuardTests
{
    [Theory]
    [InlineData("shop/admin")]
    [InlineData("/shop")]
    [InlineData("shop/")]
    [InlineData("shop?x=1")]
    [InlineData("shop#frag")]
    [InlineData("my realm")]
    [InlineData("shop\t")]
    [InlineData("shop\nadmin")]
    public async Task GetAuthorityAsync_InvalidRealmName_ThrowsArgumentException(string realmName)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => resource.GetAuthorityAsync(realmName));

        Assert.Equal("realmName", ex.ParamName);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a\\b")]
    [InlineData("a;b")]
    public async Task GetAuthorityAsync_DotSegmentOrBackslash_ThrowsArgumentException(string realmName)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => resource.GetAuthorityAsync(realmName));

        Assert.Equal("realmName", ex.ParamName);
    }

    [Theory]
    [InlineData("shop/admin")]
    [InlineData("shop?x=1")]
    [InlineData("shop#frag")]
    [InlineData("my realm")]
    public async Task GetConnectionStringAsync_InvalidRealmName_ThrowsArgumentException(string realmName)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => resource.GetConnectionStringAsync(realmName, "web"));

        Assert.Equal("realmName", ex.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public async Task GetAuthorityAsync_BlankRealmName_ThrowsArgumentException(string realmName)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        await Assert.ThrowsAsync<ArgumentException>(() => resource.GetAuthorityAsync(realmName));
    }

    [Fact]
    public async Task GetAuthorityAsync_NullRealmName_ThrowsArgumentNullException()
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        await Assert.ThrowsAsync<ArgumentNullException>(() => resource.GetAuthorityAsync(null!));
    }

    [Fact]
    public async Task GetConnectionStringAsync_NullRealmName_ThrowsArgumentNullException()
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        await Assert.ThrowsAsync<ArgumentNullException>(() => resource.GetConnectionStringAsync(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\n")]
    public async Task GetConnectionStringAsync_WhitespaceClientId_ThrowsArgumentException(string clientId)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => resource.GetConnectionStringAsync("shop", clientId));

        Assert.Equal("clientId", ex.ParamName);
    }

    [Theory]
    [InlineData("api;Realm=master")]
    [InlineData(";")]
    [InlineData("a;")]
    public async Task GetConnectionStringAsync_ClientIdWithSemicolon_ThrowsArgumentException(string clientId)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => resource.GetConnectionStringAsync("shop", clientId));

        Assert.Equal("clientId", ex.ParamName);
    }

    [Theory]
    [InlineData(" api")]
    [InlineData("api ")]
    public async Task GetConnectionStringAsync_ClientIdWithOuterWhitespace_ThrowsArgumentException(string clientId)
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => resource.GetConnectionStringAsync("shop", clientId));

        Assert.Equal("clientId", ex.ParamName);
    }

    [Fact]
    public async Task GetConnectionStringAsync_ClientIdWithEqualsSign_RoundTripsThroughParse()
    {
        var resource = CreateResource(new Uri("http://localhost:8080"));

        var connectionString = await resource.GetConnectionStringAsync("shop", "a=b");
        var parsed = KeycloakConnectionString.Parse(connectionString);

        Assert.Equal("a=b", parsed.ClientId);
        Assert.Equal("shop", parsed.Realm);
    }

    [Fact]
    public async Task GetConnectionStringAsync_ClientIdGuard_FiresBeforeBaseAddressCheck()
    {
        var resource = CreateResource(baseAddress: null);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => resource.GetConnectionStringAsync("shop", "a;b"));

        Assert.Equal("clientId", ex.ParamName);
    }

    [Fact]
    public async Task GetAuthorityAsync_InvalidRealmName_ThrowsBeforeBaseAddressCheck()
    {
        var resource = CreateResource(baseAddress: null);

        await Assert.ThrowsAsync<ArgumentException>(() => resource.GetAuthorityAsync("a/b"));
    }

    [Theory]
    [InlineData("http://localhost:8080")]
    [InlineData("https://keycloak.local/auth/")]
    public async Task SetBaseAddress_HttpOrHttps_Accepted(string address)
    {
        var resource = CreateResource(baseAddress: null);

        resource.SetBaseAddress(new Uri(address));

        Assert.Equal(new Uri(address), await resource.GetBaseAddressAsync());
    }

    [Fact]
    public void SetBaseAddress_NullUri_ThrowsArgumentNullException()
    {
        var resource = CreateResource(baseAddress: null);

        Assert.Throws<ArgumentNullException>(() => resource.SetBaseAddress(null!));
    }

    [Theory]
    [InlineData("/relative/path")]
    [InlineData("keycloak/auth")]
    public void SetBaseAddress_RelativeUri_ThrowsArgumentException(string address)
    {
        var resource = CreateResource(baseAddress: null);

        var ex = Assert.Throws<ArgumentException>(() => resource.SetBaseAddress(new Uri(address, UriKind.Relative)));

        Assert.Equal("baseAddress", ex.ParamName);
    }

    [Theory]
    [InlineData("ftp://keycloak.local/")]
    [InlineData("file:///var/keycloak")]
    [InlineData("tcp://localhost:8080")]
    public void SetBaseAddress_NonHttpScheme_ThrowsArgumentException(string address)
    {
        var resource = CreateResource(baseAddress: null);

        var ex = Assert.Throws<ArgumentException>(() => resource.SetBaseAddress(new Uri(address)));

        Assert.Equal("baseAddress", ex.ParamName);
    }

    [Fact]
    public void SetBaseAddress_WithUserInfo_ThrowsWithoutEchoingCredentials()
    {
        var resource = CreateResource(baseAddress: null);

        var ex = Assert.Throws<ArgumentException>(() => resource.SetBaseAddress(new Uri("http://admin:s3cret@localhost:8080")));

        Assert.Equal("baseAddress", ex.ParamName);
        Assert.DoesNotContain("s3cret", ex.Message);
    }

    [Theory]
    [InlineData("http://localhost:8080/?x=1")]
    [InlineData("http://localhost:8080/#top")]
    [InlineData("http://localhost:8080/auth?x=1")]
    public void SetBaseAddress_WithQueryOrFragment_ThrowsArgumentException(string address)
    {
        var resource = CreateResource(baseAddress: null);

        var ex = Assert.Throws<ArgumentException>(() => resource.SetBaseAddress(new Uri(address)));

        Assert.Equal("baseAddress", ex.ParamName);
    }

    [Theory]
    [InlineData("http://localhost:8080/auth")]
    [InlineData("https://kc.example.com/auth/")]
    public async Task SetBaseAddress_PathPrefix_StillAccepted(string address)
    {
        var resource = CreateResource(baseAddress: null);

        resource.SetBaseAddress(new Uri(address));

        Assert.Equal(new Uri(address), await resource.GetBaseAddressAsync());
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
