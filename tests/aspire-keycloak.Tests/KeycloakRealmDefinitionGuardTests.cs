using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakRealmDefinitionGuardTests
{
    [Theory]
    [InlineData("a/b")]
    [InlineData("a b")]
    [InlineData("a?b")]
    [InlineData("a#b")]
    [InlineData("a\\b")]
    [InlineData("a\tb")]
    [InlineData("a\nb")]
    public void Constructor_RealmNameWithForbiddenCharacter_ThrowsArgumentException(string name)
    {
        var ex = Assert.Throws<ArgumentException>(() => new KeycloakRealmDefinition(name));

        Assert.Equal("name", ex.ParamName);
    }

    [Theory]
    [InlineData("a;b")]
    [InlineData("a\u0001b")]
    [InlineData("a\u007fb")]
    public void Constructor_NameWithSemicolonOrControlChar_ThrowsArgumentException(string name)
    {
        var ex = Assert.Throws<ArgumentException>(() => new KeycloakRealmDefinition(name));

        Assert.Equal("name", ex.ParamName);
    }

    [Theory]
    [InlineData(".")]
    [InlineData("..")]
    public void Constructor_DotSegmentName_ThrowsArgumentException(string name)
    {
        var ex = Assert.Throws<ArgumentException>(() => new KeycloakRealmDefinition(name));

        Assert.Equal("name", ex.ParamName);
    }

    [Theory]
    [InlineData("my.realm")]
    [InlineData("...")]
    [InlineData("a..b")]
    public void Constructor_NameContainingDots_Accepted(string name)
    {
        var realm = new KeycloakRealmDefinition(name);

        Assert.Equal(name, realm.Name);
    }

    [Fact]
    public void Constructor_RealmNameLongerThan255Characters_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new KeycloakRealmDefinition(new string('r', 256)));

        Assert.Equal("name", ex.ParamName);
    }

    [Fact]
    public void Constructor_RealmNameOf255Characters_Accepted()
    {
        var realm = new KeycloakRealmDefinition(new string('r', 255));

        Assert.Equal(255, realm.Name.Length);
    }

    [Theory]
    [InlineData("shop")]
    [InlineData("my-realm_1")]
    public void Constructor_ValidRealmName_Accepted(string name)
    {
        var realm = new KeycloakRealmDefinition(name);

        Assert.Equal(name, realm.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void Constructor_BlankRealmName_ThrowsArgumentException(string name)
    {
        Assert.Throws<ArgumentException>(() => new KeycloakRealmDefinition(name));
    }

    [Fact]
    public void Constructor_NullRealmName_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => new KeycloakRealmDefinition(null!));
    }

    [Theory]
    [InlineData("web client")]
    [InlineData("web\tclient")]
    [InlineData("web\nclient")]
    public void ClientConstructor_ClientIdWithWhitespace_ThrowsArgumentException(string clientId)
    {
        var ex = Assert.Throws<ArgumentException>(() => new KeycloakClientDefinition(clientId));

        Assert.Equal("clientId", ex.ParamName);
    }

    [Fact]
    public void ClientConstructor_ClientIdLongerThan255Characters_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() => new KeycloakClientDefinition(new string('c', 256)));

        Assert.Equal("clientId", ex.ParamName);
    }

    [Theory]
    [InlineData("web")]
    [InlineData("my-client_1.app")]
    public void ClientConstructor_ValidClientId_Accepted(string clientId)
    {
        var client = new KeycloakClientDefinition(clientId);

        Assert.Equal(clientId, client.ClientId);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ClientConstructor_BlankClientId_ThrowsArgumentException(string clientId)
    {
        Assert.Throws<ArgumentException>(() => new KeycloakClientDefinition(clientId));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    public void ImportFilePath_EmptyOrWhitespace_ThrowsArgumentException(string path)
    {
        var realm = new KeycloakRealmDefinition("demo");

        var ex = Assert.Throws<ArgumentException>(() => realm.ImportFilePath = path);

        Assert.Equal("value", ex.ParamName);
        Assert.Null(realm.ImportFilePath);
    }

    [Fact]
    public void ImportFilePath_Null_MeansNoImport()
    {
        var realm = new KeycloakRealmDefinition("demo") { ImportFilePath = "realm.json" };

        realm.ImportFilePath = null;

        Assert.Null(realm.ImportFilePath);
        realm.Validate();
    }

    [Fact]
    public void ImportFilePath_ValidPath_Stored()
    {
        var realm = new KeycloakRealmDefinition("demo") { ImportFilePath = "exports/demo.json" };

        Assert.Equal("exports/demo.json", realm.ImportFilePath);
    }
}
