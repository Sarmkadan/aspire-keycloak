namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Shared realm name rules. Realm names are embedded in URL paths, authority URLs and
/// <c>;</c>-separated connection strings, so the rules reject anything that could change that structure.
/// </summary>
internal static class KeycloakRealmName
{
    internal const int MaxLength = 255;

    /// <summary>
    /// Returns a description of why <paramref name="name"/> is not a valid realm name, or <c>null</c> when it is valid.
    /// </summary>
    /// <param name="name">Non-null realm name to check.</param>
    internal static string? GetError(string name)
    {
        if (name.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '/' or '\\' or '?' or '#' or ';'))
        {
            return "Realm name must not contain '/', '\\', '?', '#', ';', whitespace or control characters.";
        }

        if (name is "." or "..")
        {
            return "Realm name must not be '.' or '..'.";
        }

        if (name.Length > MaxLength)
        {
            return $"Realm name must not exceed {MaxLength} characters.";
        }

        return null;
    }
}
