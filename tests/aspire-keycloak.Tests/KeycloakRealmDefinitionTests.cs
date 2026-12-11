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

    [Fact]
    public void ClientValidate_NullRedirectUriOrWebOrigin_ThrowsInvalidOperationExceptionNamingClient()
    {
        var withNullRedirect = new KeycloakClientDefinition("web");
        withNullRedirect.RedirectUris.Add(null!);

        var redirectEx = Assert.Throws<InvalidOperationException>(withNullRedirect.Validate);
        Assert.Contains("'web'", redirectEx.Message);

        var withNullOrigin = new KeycloakClientDefinition("web");
        withNullOrigin.WebOrigins.Add(null!);

        var originEx = Assert.Throws<InvalidOperationException>(withNullOrigin.Validate);
        Assert.Contains("'web'", originEx.Message);
    }

    [Theory]
    [InlineData("https://app.example.com/")]
    [InlineData("https://app.example.com/callback")]
    [InlineData("https://app.example.com?x=1")]
    [InlineData("https://app.example.com#f")]
    public void ClientValidate_WebOriginWithPathSlashOrQuery_Throws(string webOrigin)
    {
        var client = new KeycloakClientDefinition("web") { WebOrigins = { webOrigin } };

        var ex = Assert.Throws<InvalidOperationException>(client.Validate);

        Assert.Contains("'web'", ex.Message);
        Assert.Contains("https://app.example.com'", ex.Message);
    }

    [Theory]
    [InlineData("https://app.example.com")]
    [InlineData("http://localhost:7001")]
    [InlineData("HTTPS://App.Example.com")]
    [InlineData("+")]
    [InlineData("*")]
    public void ClientValidate_WebOriginPlainOrigins_Accepted(string webOrigin)
    {
        var client = new KeycloakClientDefinition("web") { WebOrigins = { webOrigin } };

        client.Validate();
    }

    [Theory]
    [InlineData("*", true)]
    [InlineData("https://app.example.com/*", true)]
    [InlineData("/app/*", true)]
    [InlineData("myapp://callback/*", true)]
    [InlineData("foo*", false)]
    [InlineData("https://a b/*", false)]
    public void ClientValidate_WildcardRedirect_Rules(string redirectUri, bool accepted)
    {
        var client = new KeycloakClientDefinition("web") { RedirectUris = { redirectUri } };

        if (accepted)
        {
            client.Validate();
        }
        else
        {
            Assert.Throws<InvalidOperationException>(client.Validate);
        }
    }

    [Fact]
    public void ClientValidate_DuplicateRedirectUri_Throws()
    {
        var client = new KeycloakClientDefinition("web")
        {
            RedirectUris = { "https://app.example.com/callback", "https://app.example.com/callback" },
        };

        var ex = Assert.Throws<InvalidOperationException>(client.Validate);

        Assert.Contains("'web'", ex.Message);
    }
}
