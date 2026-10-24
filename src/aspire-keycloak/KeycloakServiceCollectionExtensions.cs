using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Registers Keycloak services in an application's <see cref="IServiceCollection"/>.
/// These methods do not reference Aspire.Hosting, so they can be used from any host.
/// </summary>
public static class KeycloakServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="KeycloakOptions"/>, the <c>keycloak</c> named <see cref="System.Net.Http.HttpClient"/>,
    /// and the default implementations of <see cref="IKeycloakHealthCheck"/> and <see cref="IKeycloakRealmProvisioner"/>.
    /// </summary>
    /// <typeparam name="THealthCheck">Implementation of <see cref="IKeycloakHealthCheck"/> to register as a singleton.</typeparam>
    /// <typeparam name="TProvisioner">Implementation of <see cref="IKeycloakRealmProvisioner"/> to register as a singleton.</typeparam>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configure">Configures the <see cref="KeycloakOptions"/>. Options are validated on host start.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    /// <remarks>
    /// Services that are already registered for <see cref="IKeycloakHealthCheck"/> or <see cref="IKeycloakRealmProvisioner"/>
    /// are kept; the generic implementations are only added when no registration exists.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="services"/> or <paramref name="configure"/> is <c>null</c>.
    /// </exception>
    public static IServiceCollection AddKeycloakServices<THealthCheck, TProvisioner>(
        this IServiceCollection services,
        Action<KeycloakOptions> configure)
        where THealthCheck : class, IKeycloakHealthCheck
        where TProvisioner : class, IKeycloakRealmProvisioner
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.AddKeycloakServices(configure);
        services.TryAddSingleton<IKeycloakHealthCheck, THealthCheck>();
        services.TryAddSingleton<IKeycloakRealmProvisioner, TProvisioner>();

        return services;
    }

    /// <summary>
    /// Registers <see cref="KeycloakOptions"/> and the <c>keycloak</c> named <see cref="System.Net.Http.HttpClient"/>
    /// without any Keycloak service implementations. Use this when supplying your own
    /// <see cref="IKeycloakHealthCheck"/> and <see cref="IKeycloakRealmProvisioner"/>.
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <param name="configure">Configures the <see cref="KeycloakOptions"/>. Options are validated on host start.</param>
    /// <returns>The same <paramref name="services"/> instance, for chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="services"/> or <paramref name="configure"/> is <c>null</c>.
    /// </exception>
    /// <exception cref="OptionsValidationException">
    /// Thrown when <see cref="IOptions{TOptions}.Value"/> is read and the configured options are invalid.
    /// </exception>
    public static IServiceCollection AddKeycloakServices(this IServiceCollection services, Action<KeycloakOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        services.AddOptions<KeycloakOptions>()
            .Configure(configure)
            .Validate(
                o =>
                {
                    try
                    {
                        o.Validate();
                        return true;
                    }
                    catch (InvalidOperationException)
                    {
                        return false;
                    }
                },
                "Invalid KeycloakOptions")
            .ValidateOnStart();

        services.AddHttpClient("keycloak");

        services.AddSingleton(sp => sp.GetRequiredService<IOptions<KeycloakOptions>>().Value);

        return services;
    }
}
