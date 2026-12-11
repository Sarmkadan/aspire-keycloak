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

    [Theory]
    [InlineData("a/../master", "/realms/a%2F..%2Fmaster")]
    [InlineData("shop#x", "/realms/shop%23x")]
    [InlineData("shop?x=1", "/realms/shop%3Fx%3D1")]
    [InlineData("my realm", "/realms/my%20realm")]
    public void Authority_EscapesRealm(string realm, string expectedSuffix)
    {
        var value = new KeycloakConnectionString(new Uri("http://localhost:8080"), realm, null);

        Assert.EndsWith(expectedSuffix, value.Authority.AbsoluteUri);
    }

    [Fact]
    public void Authority_EscapedDotSegmentRealm_StaysInRequestedRealm()
    {
        var value = new KeycloakConnectionString(new Uri("http://localhost:8080"), "a/../master", null);

        Assert.Equal("http://localhost:8080/realms/a%2F..%2Fmaster", value.Authority.AbsoluteUri);
    }

    [Fact]
    public void Authority_EndpointWithQuery_IgnoresQuery()
    {
        var value = new KeycloakConnectionString(new Uri("http://host/auth?x=1"), "shop", null);

        Assert.Equal(new Uri("http://host/auth/realms/shop"), value.Authority);
    }

    [Fact]
    public void Authority_KeepsPathPrefix()
    {
        var value = new KeycloakConnectionString(new Uri("https://kc.example.com/auth/"), "shop", null);

        Assert.Equal(new Uri("https://kc.example.com/auth/realms/shop"), value.Authority);
    }

    [Fact]
    public void Authority_RelativeEndpoint_ThrowsInvalidOperationException()
    {
        var value = new KeycloakConnectionString(new Uri("/x", UriKind.Relative), "shop", null);

        Assert.Throws<InvalidOperationException>(() => value.Authority);
    }

    [Theory]
    [InlineData("Endpoint=http://a;Realm=shop;realm=master", "Realm")]
    [InlineData("Endpoint=http://a;ENDPOINT=http://b;Realm=x", "Endpoint")]
    [InlineData("Endpoint=http://a;Realm=x;ClientId=a;ClientId=b", "ClientId")]
    public void Parse_DuplicateKey_ThrowsFormatExceptionNamingKey(string value, string key)
    {
        var ex = Assert.Throws<FormatException>(() => KeycloakConnectionString.Parse(value));

        Assert.Contains(key, ex.Message);
    }

    [Theory]
    [InlineData("Endpoint=ftp://host;Realm=shop")]
    [InlineData("Endpoint=mailto:a@b.c;Realm=shop")]
    [InlineData("Endpoint=ws://host;Realm=shop")]
    public void Parse_NonHttpScheme_ThrowsFormatException(string value)
    {
        Assert.Throws<FormatException>(() => KeycloakConnectionString.Parse(value));
    }

    [Fact]
    public void Parse_EndpointWithUserInfo_ThrowsWithoutEchoingPassword()
    {
        var ex = Assert.Throws<FormatException>(() => KeycloakConnectionString.Parse("Endpoint=http://u:s3cret@host;Realm=shop"));

        Assert.DoesNotContain("s3cret", ex.Message);
    }

    [Theory]
    [InlineData("Endpoint=http://a;Realm=shop;realm=master")]
    [InlineData("Endpoint=http://a;ENDPOINT=http://b;Realm=x")]
    [InlineData("Endpoint=http://a;Realm=x;ClientId=a;ClientId=b")]
    [InlineData("Endpoint=ftp://host;Realm=shop")]
    [InlineData("Endpoint=mailto:a@b.c;Realm=shop")]
    [InlineData("Endpoint=ws://host;Realm=shop")]
    [InlineData("Endpoint=http://u:s3cret@host;Realm=shop")]
    public void TryParse_SameInputs_ReturnFalse(string value)
    {
        Assert.False(KeycloakConnectionString.TryParse(value, out var result));
        Assert.Null(result);
    }

    [Fact]
    public void Parse_UnknownKeysAndEmptySegments_StillIgnored()
    {
        var result = KeycloakConnectionString.Parse(";;Endpoint=https://kc;Foo=bar;Realm=shop;");

        Assert.Equal(new Uri("https://kc"), result.Endpoint);
        Assert.Equal("shop", result.Realm);
        Assert.Null(result.ClientId);
    }
}
