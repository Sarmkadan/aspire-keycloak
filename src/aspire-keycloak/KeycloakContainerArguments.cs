namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Translates <see cref="KeycloakOptions"/> into container image, command and environment settings.
/// All members are pure: they perform no I/O and do not depend on Aspire.Hosting.
/// </summary>
public static class KeycloakContainerArguments
{
    private const int ContainerHttpPort = 8080;

    /// <summary>
    /// Returns the full image reference (<c>image:tag</c>) for the Keycloak container.
    /// </summary>
    /// <param name="options">Keycloak configuration.</param>
    /// <returns>Image reference in the form <c>{Image}:{Tag}</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static string GetImageReference(KeycloakOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return $"{options.Image}:{options.Tag}";
    }

    /// <summary>
    /// Returns the Keycloak command-line arguments: <c>start-dev</c> in development mode, otherwise <c>start</c>.
    /// </summary>
    /// <param name="options">Keycloak configuration.</param>
    /// <returns>Command arguments passed to the container entrypoint.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<string> GetCommandArguments(KeycloakOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.DevelopmentMode ? ["start-dev"] : ["start"];
    }

    /// <summary>
    /// Returns the environment variables for the Keycloak container.
    /// </summary>
    /// <param name="options">Keycloak configuration.</param>
    /// <param name="adminPassword">
    /// Resolved bootstrap admin password. Passed separately because <see cref="KeycloakOptions.AdminPassword"/>
    /// may be <see langword="null"/> when the password is generated later.
    /// </param>
    /// <returns>Environment variables keyed by name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="adminPassword"/> is <see langword="null"/>, empty or white space.</exception>
    public static IReadOnlyDictionary<string, string> GetEnvironmentVariables(KeycloakOptions options, string adminPassword)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(adminPassword);

        var variables = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["KC_BOOTSTRAP_ADMIN_USERNAME"] = options.AdminUsername,
            ["KC_BOOTSTRAP_ADMIN_PASSWORD"] = adminPassword,
            ["KC_HEALTH_ENABLED"] = "true",
            ["KC_METRICS_ENABLED"] = "true",
            ["KC_HTTP_PORT"] = ContainerHttpPort.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };

        if (options.HttpPort is int hostPort)
        {
            variables["KC_HOSTNAME_PORT"] = hostPort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (!options.DevelopmentMode)
        {
            variables["KC_HTTP_ENABLED"] = "true";
            variables["KC_HOSTNAME_STRICT"] = "false";
        }

        return variables;
    }
}
