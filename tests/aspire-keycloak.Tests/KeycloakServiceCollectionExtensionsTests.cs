using Aspire.Hosting.Keycloak;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace aspire_keycloak.Tests;

public class KeycloakServiceCollectionExtensionsTests
{
    [Fact]
    public void AddKeycloakServices_Generic_ResolvesHealthCheckAsGenericType()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(_ => { });
        using var provider = services.BuildServiceProvider();

        Assert.IsType<FakeHealthCheck>(provider.GetRequiredService<IKeycloakHealthCheck>());
    }

    [Fact]
    public void AddKeycloakServices_Generic_ResolvesProvisionerAsGenericType()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(_ => { });
        using var provider = services.BuildServiceProvider();

        Assert.IsType<FakeProvisioner>(provider.GetRequiredService<IKeycloakRealmProvisioner>());
    }

    [Fact]
    public void AddKeycloakServices_Generic_ResolvesKeycloakOptionsWithConfiguredRealm()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(o => o.Realms.Add(new KeycloakRealmDefinition("demo")));
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<KeycloakOptions>();

        Assert.Single(options.Realms);
        Assert.Equal("demo", options.Realms[0].Name);
    }

    [Fact]
    public void AddKeycloakServices_Generic_KeepsPreRegisteredHealthCheck()
    {
        var preRegistered = new FakeHealthCheck();
        var services = new ServiceCollection();
        services.AddSingleton<IKeycloakHealthCheck>(preRegistered);

        services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(_ => { });
        using var provider = services.BuildServiceProvider();

        Assert.Same(preRegistered, provider.GetRequiredService<IKeycloakHealthCheck>());
    }

    [Fact]
    public void AddKeycloakServices_Generic_KeepsPreRegisteredProvisioner()
    {
        var preRegistered = new FakeProvisioner();
        var services = new ServiceCollection();
        services.AddSingleton<IKeycloakRealmProvisioner>(preRegistered);

        services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(_ => { });
        using var provider = services.BuildServiceProvider();

        Assert.Same(preRegistered, provider.GetRequiredService<IKeycloakRealmProvisioner>());
    }

    [Fact]
    public void AddKeycloakServices_Generic_InvalidOptions_ThrowsOptionsValidationExceptionOnValueAccess()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(o => o.StartupTimeout = TimeSpan.Zero);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<KeycloakOptions>>().Value);
    }

    [Fact]
    public void AddKeycloakServices_Generic_InvalidOptions_ThrowsWhenKeycloakOptionsResolved()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(o => o.StartupTimeout = TimeSpan.Zero);
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<KeycloakOptions>());
    }

    [Fact]
    public void AddKeycloakServices_NonGeneric_RegistersOptionsWithoutImplementations()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices(o => o.Realms.Add(new KeycloakRealmDefinition("demo")));
        using var provider = services.BuildServiceProvider();

        Assert.Equal("demo", provider.GetRequiredService<KeycloakOptions>().Realms[0].Name);
        Assert.Null(provider.GetService<IKeycloakHealthCheck>());
        Assert.Null(provider.GetService<IKeycloakRealmProvisioner>());
    }

    [Fact]
    public void AddKeycloakServices_NonGeneric_RegistersNamedKeycloakHttpClient()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices(_ => { });
        using var provider = services.BuildServiceProvider();

        var factory = provider.GetRequiredService<IHttpClientFactory>();

        Assert.NotNull(factory.CreateClient("keycloak"));
    }

    [Fact]
    public void AddKeycloakServices_NonGeneric_NullServices_ThrowsArgumentNullException()
    {
        IServiceCollection services = null!;

        Assert.Throws<ArgumentNullException>(() => services.AddKeycloakServices(_ => { }));
    }

    [Fact]
    public void AddKeycloakServices_NonGeneric_NullConfigure_ThrowsArgumentNullException()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(() => services.AddKeycloakServices(null!));
    }

    [Fact]
    public void AddKeycloakServices_Generic_NullServices_ThrowsArgumentNullException()
    {
        IServiceCollection services = null!;

        Assert.Throws<ArgumentNullException>(() => services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(_ => { }));
    }

    [Fact]
    public void AddKeycloakServices_Generic_NullConfigure_ThrowsArgumentNullException()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(() => services.AddKeycloakServices<FakeHealthCheck, FakeProvisioner>(null!));
    }

    [Fact]
    public void AddKeycloakServices_InvalidHttpPort_FailureNamesPropertyAndValue()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices(o => o.HttpPort = 70000);
        using var provider = services.BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<KeycloakOptions>());

        var failure = Assert.Single(ex.Failures);
        Assert.StartsWith("Invalid KeycloakOptions", failure, StringComparison.Ordinal);
        Assert.Contains("HttpPort", failure, StringComparison.Ordinal);
        Assert.Contains("70000", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void AddKeycloakServices_DuplicateClient_FailureNamesRealmAndClient()
    {
        var realm = new KeycloakRealmDefinition("shop");
        realm.Clients.Add(new KeycloakClientDefinition("web"));
        realm.Clients.Add(new KeycloakClientDefinition("web"));
        var services = new ServiceCollection();
        services.AddKeycloakServices(o => o.Realms.Add(realm));
        using var provider = services.BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<KeycloakOptions>());

        var failure = Assert.Single(ex.Failures);
        Assert.Contains("shop", failure, StringComparison.Ordinal);
        Assert.Contains("web", failure, StringComparison.Ordinal);
    }

    [Fact]
    public void AddKeycloakServices_ValidOptions_ResolveWithoutException()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices(o => o.Realms.Add(new KeycloakRealmDefinition("demo")));
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<KeycloakOptions>();

        Assert.Equal("demo", options.Realms[0].Name);
    }

    [Fact]
    public void AddKeycloakServices_CalledTwice_RegistersSingleValidator()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices(_ => { });
        services.AddKeycloakServices(_ => { });

        Assert.Equal(1, services.Count(d => d.ServiceType == typeof(IValidateOptions<KeycloakOptions>)));
    }

    [Fact]
    public void AddKeycloakServices_NullRealmEntry_SurfacesAsOptionsValidationException()
    {
        var services = new ServiceCollection();
        services.AddKeycloakServices(o => o.Realms.Add(null!));
        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<KeycloakOptions>());
    }
}
