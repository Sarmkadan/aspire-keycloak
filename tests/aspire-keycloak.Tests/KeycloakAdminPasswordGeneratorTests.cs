using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakAdminPasswordGeneratorTests
{
    private const string AllowedCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    [Fact]
    public void Generate_DefaultLength_ReturnsUrlSafePassword()
    {
        var password = KeycloakAdminPasswordGenerator.Generate();

        Assert.Equal(32, password.Length);
        Assert.All(password, c => Assert.Contains(c, AllowedCharacters));
    }

    [Fact]
    public void Generate_ReturnsDifferentValues()
    {
        Assert.NotEqual(KeycloakAdminPasswordGenerator.Generate(), KeycloakAdminPasswordGenerator.Generate());
    }

    [Fact]
    public void Generate_BelowMinimumLength_Throws()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => KeycloakAdminPasswordGenerator.Generate(15));
        Assert.Equal("length", ex.ParamName);
    }

    [Fact]
    public void Generate_AtMinimumLength_ReturnsPassword()
    {
        Assert.Equal(16, KeycloakAdminPasswordGenerator.Generate(16).Length);
    }

    [Fact]
    public void Resolve_ExistingPassword_ReturnsItUnchanged()
    {
        var options = new KeycloakOptions { AdminPassword = "configured-secret" };

        Assert.Equal("configured-secret", KeycloakAdminPasswordGenerator.Resolve(options));
        Assert.Equal("configured-secret", options.AdminPassword);
    }

    [Fact]
    public void Resolve_MissingPassword_GeneratesAndAssignsIt()
    {
        var options = new KeycloakOptions();

        var password = KeycloakAdminPasswordGenerator.Resolve(options);

        Assert.Equal(password, options.AdminPassword);
        Assert.Equal(KeycloakAdminPasswordGenerator.DefaultLength, password.Length);
        Assert.Equal(password, KeycloakAdminPasswordGenerator.Resolve(options));
    }

    [Fact]
    public void Resolve_NullOptions_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => KeycloakAdminPasswordGenerator.Resolve(null!));
    }
}
