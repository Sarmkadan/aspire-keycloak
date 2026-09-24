using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakOptionsTests
{
    [Fact]
    public void WithRealm_AddsRealmWithClients()
    {
        var options = new KeycloakOptions()
            .WithRealm("demo", r => r.WithClient("web", c => c.RedirectUris.Add("https://localhost/callback")));

        var realm = Assert.Single(options.Realms);
        Assert.Equal("demo", realm.Name);
        var client = Assert.Single(realm.Clients);
        Assert.Equal("web", client.ClientId);
        Assert.Null(client.Secret);
    }

    [Fact]
    public void RealmDefinition_RejectsEmptyName()
    {
        Assert.Throws<ArgumentException>(() => new KeycloakRealmDefinition(" "));
    }
}
