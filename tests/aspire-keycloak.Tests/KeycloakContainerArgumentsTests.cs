using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakContainerArgumentsTests
{
    [Fact]
    public void GetImageReference_CombinesImageAndTag()
    {
        var options = new KeycloakOptions { Image = "example.com/kc", Tag = "99.1" };

        Assert.Equal("example.com/kc:99.1", KeycloakContainerArguments.GetImageReference(options));
    }

    [Fact]
    public void GetImageReference_DefaultOptions_UsesKeycloak26()
    {
        var options = new KeycloakOptions();

        Assert.Equal("quay.io/keycloak/keycloak:26.0", KeycloakContainerArguments.GetImageReference(options));
    }

    [Fact]
    public void GetCommandArguments_DevelopmentMode_UsesStartDev()
    {
        var options = new KeycloakOptions { DevelopmentMode = true };

        Assert.Equal(["start-dev"], KeycloakContainerArguments.GetCommandArguments(options));
    }

    [Fact]
    public void GetCommandArguments_ProductionMode_UsesStart()
    {
        var options = new KeycloakOptions { DevelopmentMode = false };

        Assert.Equal(["start"], KeycloakContainerArguments.GetCommandArguments(options));
    }

    [Fact]
    public void GetEnvironmentVariables_DevelopmentMode_HasBaseSettingsOnly()
    {
        var options = new KeycloakOptions { AdminUsername = "root", DevelopmentMode = true };

        var env = KeycloakContainerArguments.GetEnvironmentVariables(options, "pw-test");

        Assert.Equal("root", env["KC_BOOTSTRAP_ADMIN_USERNAME"]);
        Assert.Equal("pw-test", env["KC_BOOTSTRAP_ADMIN_PASSWORD"]);
        Assert.Equal("true", env["KC_HEALTH_ENABLED"]);
        Assert.Equal("true", env["KC_METRICS_ENABLED"]);
        Assert.Equal("8080", env["KC_HTTP_PORT"]);
        Assert.False(env.ContainsKey("KC_HOSTNAME_PORT"));
        Assert.False(env.ContainsKey("KC_HTTP_ENABLED"));
        Assert.False(env.ContainsKey("KC_HOSTNAME_STRICT"));
    }

    [Fact]
    public void GetEnvironmentVariables_HealthEnabled_InBothModes()
    {
        var devEnv = KeycloakContainerArguments.GetEnvironmentVariables(new KeycloakOptions { DevelopmentMode = true }, "pw-test");
        var prodEnv = KeycloakContainerArguments.GetEnvironmentVariables(new KeycloakOptions { DevelopmentMode = false }, "pw-test");

        Assert.Equal("true", devEnv["KC_HEALTH_ENABLED"]);
        Assert.Equal("true", prodEnv["KC_HEALTH_ENABLED"]);
    }

    [Fact]
    public void GetEnvironmentVariables_UsesAdminUsernameFromOptions_InProductionMode()
    {
        var options = new KeycloakOptions { AdminUsername = "root", DevelopmentMode = false };

        var env = KeycloakContainerArguments.GetEnvironmentVariables(options, "pw-test");

        Assert.Equal("root", env["KC_BOOTSTRAP_ADMIN_USERNAME"]);
    }

    [Fact]
    public void GetEnvironmentVariables_UsesPasswordArgument_NotOptionsAdminPassword()
    {
        var options = new KeycloakOptions { AdminPassword = "configured-pw" };

        var env = KeycloakContainerArguments.GetEnvironmentVariables(options, "resolved-pw");

        Assert.Equal("resolved-pw", env["KC_BOOTSTRAP_ADMIN_PASSWORD"]);
    }

    [Fact]
    public void GetEnvironmentVariables_WithHttpPort_AddsHostnamePort()
    {
        var options = new KeycloakOptions { HttpPort = 18080 };

        var env = KeycloakContainerArguments.GetEnvironmentVariables(options, "pw-test");

        Assert.Equal("18080", env["KC_HOSTNAME_PORT"]);
    }

    [Fact]
    public void GetEnvironmentVariables_ProductionMode_AddsHttpAndHostnameStrictSettings()
    {
        var options = new KeycloakOptions { DevelopmentMode = false };

        var env = KeycloakContainerArguments.GetEnvironmentVariables(options, "pw-test");

        Assert.Equal("true", env["KC_HTTP_ENABLED"]);
        Assert.Equal("false", env["KC_HOSTNAME_STRICT"]);
    }

    [Fact]
    public void GetEnvironmentVariables_WhitespaceAdminPassword_Throws()
    {
        var options = new KeycloakOptions();

        Assert.Throws<ArgumentException>(() => KeycloakContainerArguments.GetEnvironmentVariables(options, " "));
    }

    [Fact]
    public void GetEnvironmentVariables_NullAdminPassword_Throws()
    {
        var options = new KeycloakOptions();

        Assert.Throws<ArgumentNullException>(() => KeycloakContainerArguments.GetEnvironmentVariables(options, null!));
    }

    [Fact]
    public void Methods_NullOptions_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => KeycloakContainerArguments.GetImageReference(null!));
        Assert.Throws<ArgumentNullException>(() => KeycloakContainerArguments.GetCommandArguments(null!));
        Assert.Throws<ArgumentNullException>(() => KeycloakContainerArguments.GetEnvironmentVariables(null!, "pw-test"));
    }
}
