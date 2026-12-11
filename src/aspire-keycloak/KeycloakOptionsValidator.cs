using Microsoft.Extensions.Options;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Reports the <see cref="KeycloakOptions.Validate"/> message as the options failure, so the
/// <see cref="OptionsValidationException"/> names the offending property or realm.
/// </summary>
internal sealed class KeycloakOptionsValidator : IValidateOptions<KeycloakOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, KeycloakOptions options)
    {
        try
        {
            options.Validate();
            return ValidateOptionsResult.Success;
        }
        catch (InvalidOperationException ex)
        {
            return ValidateOptionsResult.Fail($"Invalid KeycloakOptions: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return ValidateOptionsResult.Fail($"Invalid KeycloakOptions: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
