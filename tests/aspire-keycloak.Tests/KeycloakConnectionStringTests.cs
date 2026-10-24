using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakConnectionStringTests
{
    [Fact]
    public void Parse_ReadsAllSegments()
    {
        var result = KeycloakConnectionString.Parse("Endpoint=http://localhost:8080;Realm=shop;ClientId=shop-api");

        Assert.Equal(new Uri("http://localhost:8080"), result.Endpoint);
        Assert.Equal("shop", result.Realm);
        Assert.Equal("shop-api", result.ClientId);
    }

    [Fact]
    public void Parse_KeysAreCaseInsensitiveAndWhitespaceIsTrimmed()
    {
        var result = KeycloakConnectionString.Parse("  endpoint = http://localhost:8080 ;; REALM=shop ; clientid= web ;");

        Assert.Equal(new Uri("http://localhost:8080"), result.Endpoint);
        Assert.Equal("shop", result.Realm);
        Assert.Equal("web", result.ClientId);
    }

    [Fact]
    public void Parse_WithoutClientId_LeavesItNull()
    {
        var result = KeycloakConnectionString.Parse("Endpoint=http://localhost:8080;Realm=shop");

        Assert.Null(result.ClientId);
    }

    [Fact]
    public void Parse_ThrowsWhenEndpointMissing()
    {
        Assert.Throws<FormatException>(() => KeycloakConnectionString.Parse("Realm=shop"));
    }

    [Fact]
    public void Parse_ThrowsWhenRealmMissing()
    {
        Assert.Throws<FormatException>(() => KeycloakConnectionString.Parse("Endpoint=http://localhost:8080"));
    }

    [Fact]
    public void Parse_ThrowsWhenEndpointIsRelative()
    {
        Assert.Throws<FormatException>(() => KeycloakConnectionString.Parse("Endpoint=/auth;Realm=shop"));
    }

    [Fact]
    public void TryParse_ReturnsFalseForInvalidInput()
    {
        Assert.False(KeycloakConnectionString.TryParse(null, out var fromNull));
        Assert.Null(fromNull);

        Assert.False(KeycloakConnectionString.TryParse("Endpoint=/auth;Realm=shop", out var relative));
        Assert.Null(relative);
    }

    [Fact]
    public void TryParse_ReturnsTrueForValidInput()
    {
        var ok = KeycloakConnectionString.TryParse("Endpoint=http://localhost:8080;Realm=shop", out var result);

        Assert.True(ok);
        Assert.NotNull(result);
        Assert.Equal("shop", result.Realm);
    }

    [Fact]
    public void ToString_OmitsClientIdWhenEmpty()
    {
        var value = new KeycloakConnectionString(new Uri("http://localhost:8080/"), "shop", null);

        Assert.Equal("Endpoint=http://localhost:8080;Realm=shop", value.ToString());
    }

    [Fact]
    public void ToString_AppendsClientIdWhenSet()
    {
        var value = new KeycloakConnectionString(new Uri("http://localhost:8080"), "shop", "shop-api");

        Assert.Equal("Endpoint=http://localhost:8080;Realm=shop;ClientId=shop-api", value.ToString());
    }

    [Fact]
    public void ToString_RoundTripsThroughParse()
    {
        var original = KeycloakConnectionString.Parse("Endpoint=http://localhost:8080/;Realm=shop;ClientId=shop-api");

        var reparsed = KeycloakConnectionString.Parse(original.ToString());

        Assert.Equal(original, reparsed);
    }

    [Fact]
    public void Authority_AppendsRealmPathWithoutDoubleSlash()
    {
        var value = new KeycloakConnectionString(new Uri("http://localhost:8080/"), "shop", null);

        Assert.Equal(new Uri("http://localhost:8080/realms/shop"), value.Authority);
    }
}
