using System.Text.Json;
using System.Text.Json.Nodes;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakRepresentationMapperTests
{
    [Fact]
    public void ToRealmRepresentation_IncludesDisplayNameWhenSet()
    {
        var realm = new KeycloakRealmDefinition("demo") { DisplayName = "Demo Realm" };

        var json = KeycloakRepresentationMapper.ToRealmRepresentation(realm);

        Assert.Equal("demo", json["realm"]?.GetValue<string>());
        Assert.Equal("Demo Realm", json["displayName"]?.GetValue<string>());
        Assert.True(json["enabled"]?.GetValue<bool>());
    }

    [Fact]
    public void ToRealmRepresentation_OmitsDisplayNameWhenNull()
    {
        var realm = new KeycloakRealmDefinition("demo");

        var json = KeycloakRepresentationMapper.ToRealmRepresentation(realm);

        Assert.False(json.ContainsKey("displayName"));
    }

    [Fact]
    public void ToRealmRepresentation_SerialisesDisabledRealmAsFalse()
    {
        var realm = new KeycloakRealmDefinition("demo") { Enabled = false };

        var json = KeycloakRepresentationMapper.ToRealmRepresentation(realm);

        Assert.False(json["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public void ToClientRepresentation_PublicClientHasPublicFlagAndNoSecret()
    {
        var client = new KeycloakClientDefinition("spa");

        var json = KeycloakRepresentationMapper.ToClientRepresentation(client);

        Assert.Equal("spa", json["clientId"]?.GetValue<string>());
        Assert.True(json["publicClient"]?.GetValue<bool>());
        Assert.False(json.ContainsKey("secret"));
    }

    [Fact]
    public void ToClientRepresentation_ConfidentialClientHasSecretAndNotPublic()
    {
        var client = new KeycloakClientDefinition("api") { Secret = "s3cret" };

        var json = KeycloakRepresentationMapper.ToClientRepresentation(client);

        Assert.False(json["publicClient"]?.GetValue<bool>());
        Assert.Equal("s3cret", json["secret"]?.GetValue<string>());
    }

    [Fact]
    public void ToClientRepresentation_PreservesRedirectUriOrderAndCount()
    {
        var client = new KeycloakClientDefinition("web")
        {
            RedirectUris = { "https://b.example.com/cb", "https://a.example.com/*", "https://c.example.com/cb" },
        };

        var json = KeycloakRepresentationMapper.ToClientRepresentation(client);

        var redirectUris = Assert.IsType<JsonArray>(json["redirectUris"]);
        Assert.Equal(
            ["https://b.example.com/cb", "https://a.example.com/*", "https://c.example.com/cb"],
            redirectUris.Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public void ToClientRepresentation_PreservesWebOriginOrderAndCount()
    {
        var client = new KeycloakClientDefinition("web")
        {
            WebOrigins = { "https://z.example.com", "+", "https://a.example.com" },
        };

        var json = KeycloakRepresentationMapper.ToClientRepresentation(client);

        var webOrigins = Assert.IsType<JsonArray>(json["webOrigins"]);
        Assert.Equal(
            ["https://z.example.com", "+", "https://a.example.com"],
            webOrigins.Select(node => node!.GetValue<string>()));
    }

    [Fact]
    public void ToClientRepresentation_EmptyListsSerialiseAsEmptyArrays()
    {
        var client = new KeycloakClientDefinition("api");

        var json = KeycloakRepresentationMapper.ToClientRepresentation(client);

        Assert.Empty(Assert.IsType<JsonArray>(json["redirectUris"]));
        Assert.Empty(Assert.IsType<JsonArray>(json["webOrigins"]));
    }

    [Fact]
    public void ToRealmRepresentation_NullArgumentThrows()
    {
        Assert.Throws<ArgumentNullException>(() => KeycloakRepresentationMapper.ToRealmRepresentation(null!));
    }

    [Fact]
    public void ToClientRepresentation_NullArgumentThrows()
    {
        Assert.Throws<ArgumentNullException>(() => KeycloakRepresentationMapper.ToClientRepresentation(null!));
    }

    [Fact]
    public void ToRealmRepresentation_RoundTripsThroughJsonDocument()
    {
        var realm = new KeycloakRealmDefinition("demo") { DisplayName = "Demo", Enabled = false };

        var text = KeycloakRepresentationMapper.ToRealmRepresentation(realm).ToJsonString();

        using var document = JsonDocument.Parse(text);
        Assert.Equal("demo", document.RootElement.GetProperty("realm").GetString());
    }

    [Fact]
    public void ToClientRepresentation_RoundTripsThroughJsonDocument()
    {
        var client = new KeycloakClientDefinition("web")
        {
            Secret = "s3cret",
            RedirectUris = { "https://app.example.com/callback" },
            WebOrigins = { "+" },
        };

        var text = KeycloakRepresentationMapper.ToClientRepresentation(client).ToJsonString();

        using var document = JsonDocument.Parse(text);
        Assert.Equal("web", document.RootElement.GetProperty("clientId").GetString());
        Assert.Equal("https://app.example.com/callback", document.RootElement.GetProperty("redirectUris")[0].GetString());
    }
}
