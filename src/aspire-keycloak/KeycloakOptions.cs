namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Configuration for a Keycloak resource hosted by .NET Aspire.
/// </summary>
public sealed class KeycloakOptions
{
    /// <summary>
    /// Container image used to run Keycloak. Defaults to the official Quay.io image.
    /// </summary>
    public string Image { get; set; } = "quay.io/keycloak/keycloak";

    /// <summary>
    /// Image tag (Keycloak version) to run.
    /// </summary>
    public string Tag { get; set; } = "26.0";

    /// <summary>
    /// Host port exposed for the Keycloak HTTP endpoint. <c>null</c> lets Aspire pick a free port.
    /// </summary>
    public int? HttpPort { get; set; }

    /// <summary>
    /// Bootstrap admin user name.
    /// </summary>
    public string AdminUsername { get; set; } = "admin";

    /// <summary>
    /// Bootstrap admin password. When <c>null</c> a random password is generated and stored as an Aspire parameter.
    /// </summary>
    public string? AdminPassword { get; set; }

    /// <summary>
    /// Run Keycloak in development mode (<c>start-dev</c>) instead of production mode.
    /// </summary>
    public bool DevelopmentMode { get; set; } = true;

    /// <summary>
    /// Realm definitions that are created or updated automatically once the container reports healthy.
    /// </summary>
    public IList<KeycloakRealmDefinition> Realms { get; } = [];

    /// <summary>
    /// Maximum time the health check waits for Keycloak to become ready before failing the resource.
    /// </summary>
    public TimeSpan StartupTimeout { get; set; } = TimeSpan.FromSeconds(120);
}
