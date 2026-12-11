using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakOptionsValidateTests
{
    [Fact]
    public void Validate_Defaults_DoNotThrow()
    {
        var options = KeycloakOptions.CreateDefault();

        options.Validate();
    }

    [Fact]
    public void CreateDefault_ReturnsFreshInstanceEachCall()
    {
        var first = KeycloakOptions.CreateDefault();
        var second = KeycloakOptions.CreateDefault();

        Assert.NotSame(first, second);
        Assert.Equal("quay.io/keycloak/keycloak", first.Image);
        Assert.Equal("26.0", first.Tag);
        Assert.Equal(TimeSpan.FromSeconds(120), first.StartupTimeout);
    }

    [Fact]
    public void Validate_RealmWithClientsAndNoImport_DoesNotThrow()
    {
        var options = KeycloakOptions.CreateDefault();
        options.WithRealm("demo", r => r.WithClient("web", c => c.RedirectUris.Add("https://localhost/callback")));

        options.Validate();
    }

    [Fact]
    public void Validate_RealmWithImportAndNoClients_DoesNotThrow()
    {
        var options = KeycloakOptions.CreateDefault();
        var realm = new KeycloakRealmDefinition("demo") { ImportFilePath = "/tmp/demo-realm.json" };
        options.Realms.Add(realm);

        options.Validate();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankImage_ThrowsNamingImage(string? image)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Image = image!;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Image", ex.Message);
    }

    [Theory]
    [InlineData("quay.io/key cloak")]
    [InlineData("quay.io/keycloak\tkeycloak")]
    public void Validate_ImageWithWhitespace_ThrowsNamingImage(string image)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Image = image;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Image", ex.Message);
    }

    [Theory]
    [InlineData("quay.io/keycloak/keycloak:26.0")]
    public void Validate_ImageWithColon_ThrowsNamingImage(string image)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Image = image;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Image", ex.Message);
    }

    [Theory]
    [InlineData("localhost:5000/keycloak/keycloak")]
    [InlineData("registry.corp.example:8443/mirror/keycloak")]
    public void Validate_ImageWithRegistryPort_DoesNotThrow(string image)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Image = image;

        options.Validate();
    }

    [Theory]
    [InlineData("quay.io/keycloak/keycloak:26.0")]
    [InlineData("localhost:5000/keycloak:26.0")]
    [InlineData("keycloak:latest")]
    public void Validate_ImageWithTagInLastSegment_ThrowsNamingImage(string image)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Image = image;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Image", ex.Message);
    }

    [Theory]
    [InlineData("host:abc/keycloak")]
    [InlineData("quay.io/keycloak/keycloak@sha256:abc")]
    public void Validate_ImageWithNonNumericPortOrDigest_ThrowsNamingImage(string image)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Image = image;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Image", ex.Message);
    }

    [Theory]
    [InlineData("26.0 ")]
    [InlineData("26:0")]
    [InlineData("a/b")]
    [InlineData(".hidden")]
    [InlineData("-x")]
    public void Validate_InvalidTag_ThrowsNamingTag(string tag)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Tag = tag;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Tag", ex.Message);
    }

    [Fact]
    public void Validate_TagOf129Characters_ThrowsNamingTag()
    {
        var options = KeycloakOptions.CreateDefault();
        options.Tag = new string('a', 129);

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Tag", ex.Message);
    }

    [Theory]
    [InlineData("26.0")]
    [InlineData("latest")]
    [InlineData("26.0.5-0")]
    [InlineData("nightly_2026")]
    public void Validate_ValidTag_DoesNotThrow(string tag)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Tag = tag;

        options.Validate();
    }

    [Fact]
    public void Validate_TagOf128Characters_DoesNotThrow()
    {
        var options = KeycloakOptions.CreateDefault();
        options.Tag = new string('a', 128);

        options.Validate();
    }

    [Fact]
    public void Validate_NullRealmEntry_ThrowsInvalidOperationExceptionNamingRealms()
    {
        var options = KeycloakOptions.CreateDefault();
        options.Realms.Add(null!);

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Realms", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Validate_BlankTag_ThrowsNamingTag(string? tag)
    {
        var options = KeycloakOptions.CreateDefault();
        options.Tag = tag!;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Tag", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Validate_HttpPortOutOfRange_ThrowsNamingHttpPort(int port)
    {
        var options = KeycloakOptions.CreateDefault();
        options.HttpPort = port;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("HttpPort", ex.Message);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8080)]
    [InlineData(65535)]
    public void Validate_HttpPortInRange_DoesNotThrow(int port)
    {
        var options = KeycloakOptions.CreateDefault();
        options.HttpPort = port;

        options.Validate();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Validate_BlankAdminUsername_ThrowsNamingAdminUsername(string? username)
    {
        var options = KeycloakOptions.CreateDefault();
        options.AdminUsername = username!;

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("AdminUsername", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Validate_StartupTimeoutNotPositive_ThrowsNamingStartupTimeout(int seconds)
    {
        var options = KeycloakOptions.CreateDefault();
        options.StartupTimeout = TimeSpan.FromSeconds(seconds);

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("StartupTimeout", ex.Message);
    }

    [Fact]
    public void Validate_StartupTimeoutAboveThirtyMinutes_ThrowsNamingStartupTimeout()
    {
        var options = KeycloakOptions.CreateDefault();
        options.StartupTimeout = TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(1);

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("StartupTimeout", ex.Message);
    }

    [Fact]
    public void Validate_StartupTimeoutExactlyThirtyMinutes_DoesNotThrow()
    {
        var options = KeycloakOptions.CreateDefault();
        options.StartupTimeout = TimeSpan.FromMinutes(30);

        options.Validate();
    }

    [Fact]
    public void Validate_DuplicateRealmNames_ThrowsNamingRealms()
    {
        var options = KeycloakOptions.CreateDefault();
        options.Realms.Add(new KeycloakRealmDefinition("demo"));
        options.Realms.Add(new KeycloakRealmDefinition("demo"));

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("Realms", ex.Message);
        Assert.Contains("demo", ex.Message);
    }

    [Fact]
    public void Validate_RealmNamesDifferingOnlyByCase_AreNotDuplicates()
    {
        var options = KeycloakOptions.CreateDefault();
        options.Realms.Add(new KeycloakRealmDefinition("Demo"));
        options.Realms.Add(new KeycloakRealmDefinition("demo"));

        options.Validate();
    }

    [Fact]
    public void Validate_ImportFileWithClients_ThrowsNamingImportFilePath()
    {
        var options = KeycloakOptions.CreateDefault();
        var realm = new KeycloakRealmDefinition("demo") { ImportFilePath = "/tmp/demo-realm.json" };
        realm.Clients.Add(new KeycloakClientDefinition("web"));
        options.Realms.Add(realm);

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("ImportFilePath", ex.Message);
        Assert.Contains("demo", ex.Message);
    }

    [Fact]
    public void Validate_InvalidRealmClient_ThrowsFromRealmValidation()
    {
        var options = KeycloakOptions.CreateDefault();
        options.WithRealm("demo", r => r.WithClient("web", c => c.RedirectUris.Add("not a uri")));

        var ex = Assert.Throws<InvalidOperationException>(options.Validate);

        Assert.Contains("demo", ex.Message);
        Assert.Contains("redirect URI", ex.Message);
    }
}
