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

    /// <summary>
    /// Creates a new options instance initialized with the default values.
    /// </summary>
    /// <returns>A fresh <see cref="KeycloakOptions"/> that is not shared with any other caller.</returns>
    public static KeycloakOptions CreateDefault() => new();

    /// <summary>
    /// Checks the options for values that would produce an unusable Keycloak resource, and validates every realm.
    /// </summary>
    /// <remarks>
    /// This method performs no I/O and does not log. Each realm is validated through
    /// <see cref="KeycloakRealmDefinition.Validate"/>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// An option is invalid. The message names the offending property.
    /// </exception>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Image))
        {
            throw new InvalidOperationException($"{nameof(Image)} must not be null or whitespace.");
        }

        if (Image.Any(char.IsWhiteSpace))
        {
            throw new InvalidOperationException($"{nameof(Image)} must not contain whitespace.");
        }

        if (Image.Contains(':', StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{nameof(Image)} must not contain ':'. Put the image tag in {nameof(Tag)} instead.");
        }

        if (string.IsNullOrWhiteSpace(Tag))
        {
            throw new InvalidOperationException($"{nameof(Tag)} must not be null or whitespace.");
        }

        if (HttpPort is int port && (port < 1 || port > 65535))
        {
            throw new InvalidOperationException($"{nameof(HttpPort)} must be between 1 and 65535 when set, but was {port}.");
        }

        if (string.IsNullOrWhiteSpace(AdminUsername))
        {
            throw new InvalidOperationException($"{nameof(AdminUsername)} must not be null or whitespace.");
        }

        if (StartupTimeout <= TimeSpan.Zero || StartupTimeout > TimeSpan.FromMinutes(30))
        {
            throw new InvalidOperationException(
                $"{nameof(StartupTimeout)} must be greater than zero and at most 30 minutes, but was {StartupTimeout}.");
        }

        var realmNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var realm in Realms)
        {
            if (!realmNames.Add(realm.Name))
            {
                throw new InvalidOperationException($"{nameof(Realms)} contains realm '{realm.Name}' more than once. Realm names must be unique.");
            }

            if (!string.IsNullOrEmpty(realm.ImportFilePath) && realm.Clients.Count > 0)
            {
                throw new InvalidOperationException(
                    $"{nameof(Realms)}: realm '{realm.Name}' sets {nameof(KeycloakRealmDefinition.ImportFilePath)} and also declares clients. Use one or the other.");
            }

            realm.Validate();
        }
    }
}
