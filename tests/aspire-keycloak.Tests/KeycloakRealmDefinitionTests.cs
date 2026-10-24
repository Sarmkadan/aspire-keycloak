using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakRealmDefinitionTests
{
    [Fact]
    public void Validate_AcceptsWellFormedRealm()
    {
        var realm = new KeycloakRealmDefinition("demo");
        realm.Clients.Add(new KeycloakClientDefinition("web")
        {
            RedirectUris = { "https://localhost:7001/*", "https://app.example.com/callback", "*" },
            WebOrigins = { "+", "*", "https://app.example.com" },
        });
        realm.Clients.Add(new KeycloakClientDefinition("api"));

        realm.Validate();
    }

    [Fact]
    public void Validate_RejectsDuplicateClientIds()
    {
        var realm = new KeycloakRealmDefinition("demo");
        realm.Clients.Add(new KeycloakClientDefinition("web"));
        realm.Clients.Add(new KeycloakClientDefinition("web"));

        var ex = Assert.Throws<InvalidOperationException>(realm.Validate);

        Assert.Contains("demo", ex.Message);
        Assert.Contains("'web'", ex.Message);
    }

    [Fact]
    public void Validate_TreatsClientIdsOrdinally()
    {
        var realm = new KeycloakRealmDefinition("demo");
        realm.Clients.Add(new KeycloakClientDefinition("web"));
        realm.Clients.Add(new KeycloakClientDefinition("Web"));

        realm.Validate();
    }

    [Fact]
    public void Validate_RejectsImportFileCombinedWithClients()
    {
        var realm = new KeycloakRealmDefinition("demo") { ImportFilePath = "realm.json" };
        realm.Clients.Add(new KeycloakClientDefinition("web"));

        var ex = Assert.Throws<InvalidOperationException>(realm.Validate);

        Assert.Contains("demo", ex.Message);
    }

    [Fact]
    public void Validate_AcceptsImportFileWithoutClients()
    {
        var realm = new KeycloakRealmDefinition("demo") { ImportFilePath = "realm.json" };

        realm.Validate();
    }

    [Theory]
    [InlineData("file:///callback")]
    [InlineData("/callback")]
    [InlineData("")]
    [InlineData("https://")]
    public void Validate_RejectsMalformedRedirectUri(string redirectUri)
    {
        var realm = new KeycloakRealmDefinition("demo");
        realm.Clients.Add(new KeycloakClientDefinition("web") { RedirectUris = { redirectUri } });

        var ex = Assert.Throws<InvalidOperationException>(realm.Validate);

        Assert.Contains("demo", ex.Message);
        Assert.Contains("web", ex.Message);
    }

    [Theory]
    [InlineData("/app")]
    [InlineData("app.example.com")]
    [InlineData("")]
    public void Validate_RejectsMalformedWebOrigin(string webOrigin)
    {
        var realm = new KeycloakRealmDefinition("demo");
        realm.Clients.Add(new KeycloakClientDefinition("web") { WebOrigins = { webOrigin } });

        var ex = Assert.Throws<InvalidOperationException>(realm.Validate);

        Assert.Contains("demo", ex.Message);
        Assert.Contains("web", ex.Message);
    }

    [Fact]
    public void ClientValidate_RejectsWildcardWebOrigin()
    {
        var client = new KeycloakClientDefinition("web") { WebOrigins = { "https://*.example.com" } };

        Assert.Throws<InvalidOperationException>(client.Validate);
    }
}
