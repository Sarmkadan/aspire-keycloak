namespace aspire_keycloak.Tests.Live;

/// <summary>
/// A <see cref="FactAttribute"/> that is skipped unless <c>KEYCLOAK_TEST_URL</c> and <c>KEYCLOAK_TEST_ADMIN_PASSWORD</c>
/// are both set. xunit 2.9 cannot skip dynamically, so the decision is made when the attribute is constructed.
/// </summary>
public sealed class LiveKeycloakFactAttribute : FactAttribute
{
    /// <summary>
    /// Creates the attribute and sets <see cref="FactAttribute.Skip"/> when the live environment is not configured.
    /// </summary>
    public LiveKeycloakFactAttribute()
    {
        if (!LiveKeycloakSettings.IsConfigured)
        {
            Skip = "Set KEYCLOAK_TEST_URL and KEYCLOAK_TEST_ADMIN_PASSWORD to run live Keycloak tests.";
        }
    }
}
