using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakResourceBuilderExtensionsTests
{
    [Fact]
    public void WithRealm_ReturnsSameOptionsInstance()
    {
        var options = new KeycloakOptions();

        var result = options.WithRealm("demo");

        Assert.Same(options, result);
    }

    [Fact]
    public void WithRealm_CalledTwice_AddsRealmsInOrder()
    {
        var options = new KeycloakOptions()
            .WithRealm("first")
            .WithRealm("second");

        Assert.Equal(2, options.Realms.Count);
        Assert.Equal("first", options.Realms[0].Name);
        Assert.Equal("second", options.Realms[1].Name);
    }

    [Fact]
    public void WithRealm_WithoutConfigure_AddsEnabledRealmWithNoClients()
    {
        var options = new KeycloakOptions().WithRealm("demo");

        var realm = Assert.Single(options.Realms);
        Assert.Equal("demo", realm.Name);
        Assert.True(realm.Enabled);
        Assert.Empty(realm.Clients);
    }

    [Fact]
    public void WithRealm_NullOptions_ThrowsArgumentNullException()
    {
        KeycloakOptions? options = null;

        Assert.Throws<ArgumentNullException>(() => options!.WithRealm("demo"));
    }

    [Fact]
    public void WithRealm_WhitespaceName_ThrowsArgumentException()
    {
        var options = new KeycloakOptions();

        Assert.Throws<ArgumentException>(() => options.WithRealm(" "));
        Assert.Empty(options.Realms);
    }

    [Fact]
    public void WithClient_ReturnsSameRealmInstance()
    {
        var realm = new KeycloakRealmDefinition("demo");

        var result = realm.WithClient("web");

        Assert.Same(realm, result);
    }

    [Fact]
    public void WithClient_ConfigureCallback_SetsSecretRedirectUrisAndWebOrigins()
    {
        var realm = new KeycloakRealmDefinition("demo")
            .WithClient("web", c =>
            {
                c.Secret = "client-secret";
                c.RedirectUris.Add("https://localhost/callback");
                c.WebOrigins.Add("https://localhost");
            });

        var client = Assert.Single(realm.Clients);
        Assert.Equal("web", client.ClientId);
        Assert.Equal("client-secret", client.Secret);
        Assert.Equal(["https://localhost/callback"], client.RedirectUris);
        Assert.Equal(["https://localhost"], client.WebOrigins);
    }

    [Fact]
    public void WithClient_EmptyClientId_ThrowsArgumentException()
    {
        var realm = new KeycloakRealmDefinition("demo");

        Assert.Throws<ArgumentException>(() => realm.WithClient(""));
        Assert.Empty(realm.Clients);
    }

    [Fact]
    public void WithClient_NullRealm_ThrowsArgumentNullException()
    {
        KeycloakRealmDefinition? realm = null;

        Assert.Throws<ArgumentNullException>(() => realm!.WithClient("web"));
    }

    [Fact]
    public void WithAdminCredentials_SetsUsernameAndPassword()
    {
        var options = new KeycloakOptions().WithAdminCredentials("root", "pw");

        Assert.Equal("root", options.AdminUsername);
        Assert.Equal("pw", options.AdminPassword);
    }

    [Fact]
    public void WithAdminCredentials_WhitespaceUsername_ThrowsArgumentException()
    {
        var options = new KeycloakOptions();

        Assert.Throws<ArgumentException>(() => options.WithAdminCredentials("   ", "pw"));
    }

    [Fact]
    public void WithAdminCredentials_WhitespacePassword_ThrowsArgumentException()
    {
        var options = new KeycloakOptions();

        Assert.Throws<ArgumentException>(() => options.WithAdminCredentials("root", "   "));
    }

    [Fact]
    public void WithAdminCredentials_NullOptions_ThrowsArgumentNullException()
    {
        KeycloakOptions? options = null;

        Assert.Throws<ArgumentNullException>(() => options!.WithAdminCredentials("root", "pw"));
    }
}
