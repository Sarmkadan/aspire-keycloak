namespace aspire_keycloak.Tests.Live;

/// <summary>
/// Connection settings for the opt-in live Keycloak tests, read from environment variables.
/// </summary>
internal sealed class LiveKeycloakSettings
{
    public const string UrlVariable = "KEYCLOAK_TEST_URL";
    public const string ManagementUrlVariable = "KEYCLOAK_TEST_MANAGEMENT_URL";
    public const string AdminUserVariable = "KEYCLOAK_TEST_ADMIN_USER";
    public const string AdminPasswordVariable = "KEYCLOAK_TEST_ADMIN_PASSWORD";

    private const string DefaultAdminUser = "admin";

    private LiveKeycloakSettings(Uri baseAddress, Uri managementAddress, string adminUsername, string adminPassword)
    {
        BaseAddress = baseAddress;
        ManagementAddress = managementAddress;
        AdminUsername = adminUsername;
        AdminPassword = adminPassword;
    }

    /// <summary>
    /// Gets a value indicating whether the URL and admin password variables are both set, so live tests can run.
    /// </summary>
    public static bool IsConfigured =>
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(UrlVariable))
        && !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(AdminPasswordVariable));

    /// <summary>
    /// Main HTTP endpoint of the running Keycloak instance.
    /// </summary>
    public Uri BaseAddress { get; }

    /// <summary>
    /// Endpoint that serves <c>/health/ready</c>. Equals <see cref="BaseAddress"/> unless <c>KEYCLOAK_TEST_MANAGEMENT_URL</c> is set.
    /// </summary>
    public Uri ManagementAddress { get; }

    /// <summary>
    /// Admin user name, from <c>KEYCLOAK_TEST_ADMIN_USER</c> or <c>admin</c>.
    /// </summary>
    public string AdminUsername { get; }

    /// <summary>
    /// Admin password. Never logged or included in assertion messages.
    /// </summary>
    public string AdminPassword { get; }

    /// <summary>
    /// Reads the settings from the environment.
    /// </summary>
    /// <returns>The parsed settings.</returns>
    /// <exception cref="InvalidOperationException">A required variable is missing or a URL is not an absolute http or https URI.</exception>
    public static LiveKeycloakSettings Load()
    {
        var baseAddress = ReadUri(UrlVariable, required: true)!;
        var managementAddress = ReadUri(ManagementUrlVariable, required: false) ?? baseAddress;

        var password = Environment.GetEnvironmentVariable(AdminPasswordVariable);
        if (string.IsNullOrEmpty(password))
        {
            throw new InvalidOperationException($"{AdminPasswordVariable} must be set to run live Keycloak tests.");
        }

        var user = Environment.GetEnvironmentVariable(AdminUserVariable);
        return new LiveKeycloakSettings(
            baseAddress,
            managementAddress,
            string.IsNullOrEmpty(user) ? DefaultAdminUser : user,
            password);
    }

    private static Uri? ReadUri(string variable, bool required)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value))
        {
            if (required)
            {
                throw new InvalidOperationException($"{variable} must be set to run live Keycloak tests.");
            }

            return null;
        }

        // The value is not echoed back: it may contain credentials or internal host names.
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException($"{variable} must be an absolute http or https URI.");
        }

        return uri;
    }
}
