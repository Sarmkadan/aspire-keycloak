using System.Security.Cryptography;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Generates bootstrap admin passwords for Keycloak when none is configured.
/// </summary>
public static class KeycloakAdminPasswordGenerator
{
    /// <summary>
    /// Minimum accepted password length.
    /// </summary>
    public const int MinLength = 16;

    /// <summary>
    /// Default password length.
    /// </summary>
    public const int DefaultLength = 32;

    // URL-safe and free of shell-sensitive characters.
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    /// <summary>
    /// Generates a random password from <c>A-Za-z0-9-_</c> using a cryptographically secure random source.
    /// </summary>
    /// <param name="length">Number of characters in the password. Must be at least <see cref="MinLength"/>.</param>
    /// <returns>The generated password.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="length"/> is less than <see cref="MinLength"/>.</exception>
    public static string Generate(int length = DefaultLength)
    {
        if (length < MinLength)
        {
            throw new ArgumentOutOfRangeException(
                nameof(length),
                length,
                $"Password length must be at least {MinLength} characters.");
        }

        return new string(RandomNumberGenerator.GetItems<char>(Alphabet, length));
    }

    /// <summary>
    /// Returns the configured admin password. When <see cref="KeycloakOptions.AdminPassword"/> is empty, a random
    /// password is generated, assigned to it, and returned, so repeated calls return the same value.
    /// </summary>
    /// <param name="options">Options to resolve the admin password for. The password is written back to this instance.</param>
    /// <returns>The configured or newly generated admin password.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <c>null</c>.</exception>
    public static string Resolve(KeycloakOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.IsNullOrEmpty(options.AdminPassword))
        {
            return options.AdminPassword;
        }

        options.AdminPassword = Generate();
        return options.AdminPassword;
    }
}
