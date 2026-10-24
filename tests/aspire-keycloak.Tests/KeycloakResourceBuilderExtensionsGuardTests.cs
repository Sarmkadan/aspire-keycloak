using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakResourceBuilderExtensionsGuardTests
{
    [Fact]
    public void WithRealm_DuplicateName_ThrowsArgumentExceptionWithParamName()
    {
        var options = new KeycloakOptions().WithRealm("demo");

        var ex = Assert.Throws<ArgumentException>(() => options.WithRealm("demo"));

        Assert.Equal("realmName", ex.ParamName);
        Assert.Single(options.Realms);
    }

    [Fact]
    public void WithRealm_DuplicateName_DoesNotInvokeConfigure()
    {
        var options = new KeycloakOptions().WithRealm("demo");
        var configured = false;

        Assert.Throws<ArgumentException>(() => options.WithRealm("demo", _ => configured = true));

        Assert.False(configured);
    }

    [Fact]
    public void WithRealm_NameDifferingOnlyInCase_IsNotDuplicate()
    {
        var options = new KeycloakOptions()
            .WithRealm("Demo")
            .WithRealm("demo");

        Assert.Equal(["Demo", "demo"], options.Realms.Select(r => r.Name));
    }

    [Fact]
    public void WithRealm_UniqueNameWithConfigure_AddsConfiguredRealm()
    {
        var options = new KeycloakOptions()
            .WithRealm("first")
            .WithRealm("second", r =>
            {
                r.DisplayName = "Second";
                r.WithClient("web");
            });

        Assert.Equal(2, options.Realms.Count);
        var second = options.Realms[1];
        Assert.Equal("second", second.Name);
        Assert.Equal("Second", second.DisplayName);
        Assert.Equal("web", Assert.Single(second.Clients).ClientId);
    }

    [Fact]
    public void WithClient_DuplicateClientId_ThrowsArgumentExceptionWithParamName()
    {
        var realm = new KeycloakRealmDefinition("demo").WithClient("web");

        var ex = Assert.Throws<ArgumentException>(() => realm.WithClient("web"));

        Assert.Equal("clientId", ex.ParamName);
        Assert.Single(realm.Clients);
    }

    [Fact]
    public void WithClient_DuplicateClientId_DoesNotInvokeConfigure()
    {
        var realm = new KeycloakRealmDefinition("demo").WithClient("web");
        var configured = false;

        Assert.Throws<ArgumentException>(() => realm.WithClient("web", _ => configured = true));

        Assert.False(configured);
    }

    [Fact]
    public void WithClient_UniqueClientIds_AddsBothInOrder()
    {
        var realm = new KeycloakRealmDefinition("demo")
            .WithClient("web")
            .WithClient("api");

        Assert.Equal(["web", "api"], realm.Clients.Select(c => c.ClientId));
    }

    [Fact]
    public void WithClient_WhitespaceClientId_ThrowsArgumentExceptionWithParamName()
    {
        var realm = new KeycloakRealmDefinition("demo");

        var ex = Assert.Throws<ArgumentException>(() => realm.WithClient("   "));

        Assert.Equal("clientId", ex.ParamName);
        Assert.Empty(realm.Clients);
    }

    [Fact]
    public void WithAdminCredentials_UsernameContainingSpace_ThrowsArgumentExceptionWithParamName()
    {
        var options = new KeycloakOptions();

        var ex = Assert.Throws<ArgumentException>(() => options.WithAdminCredentials("root admin", "pw"));

        Assert.Equal("username", ex.ParamName);
        Assert.Equal("admin", options.AdminUsername);
        Assert.Null(options.AdminPassword);
    }

    [Theory]
    [InlineData("root\tadmin")]
    [InlineData("root\nadmin")]
    [InlineData(" root")]
    [InlineData("root ")]
    public void WithAdminCredentials_UsernameWithAnyWhitespace_ThrowsArgumentException(string username)
    {
        var options = new KeycloakOptions();

        var ex = Assert.Throws<ArgumentException>(() => options.WithAdminCredentials(username, "pw"));

        Assert.Equal("username", ex.ParamName);
    }

    [Fact]
    public void WithAdminCredentials_ValidUsername_StillSetsCredentials()
    {
        var options = new KeycloakOptions().WithAdminCredentials("root-admin_1", "pw");

        Assert.Equal("root-admin_1", options.AdminUsername);
        Assert.Equal("pw", options.AdminPassword);
    }
}
