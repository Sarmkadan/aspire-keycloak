namespace aspire_keycloak.Tests.Live;

public sealed class LiveKeycloakFactAttributeTests
{
    [Fact]
    public void LiveKeycloakFactAttribute_WithoutEnvironment_IsSkipped()
    {
        if (LiveKeycloakSettings.IsConfigured)
        {
            return;
        }

        var attribute = new LiveKeycloakFactAttribute();

        Assert.NotNull(attribute.Skip);
    }
}
