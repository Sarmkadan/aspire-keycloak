using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class KeycloakResourceInitializeTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");

    [Fact]
    public async Task InitializeAsync_WaitsForHealthBeforeAnyProvisioning()
    {
        var log = new List<string>();
        var resource = CreateResource(log, realms: ["shop"]);

        await resource.InitializeAsync();

        Assert.Equal("wait", log[0]);
        Assert.Equal(["wait", "ensure:shop"], log);
    }

    [Fact]
    public async Task InitializeAsync_PassesStartupTimeoutToHealthCheck()
    {
        var log = new List<string>();
        var health = new RecordingHealthCheck(log);
        var options = new KeycloakOptions { StartupTimeout = TimeSpan.FromSeconds(45) };
        var resource = new KeycloakResource("keycloak", options, health, new RecordingProvisioner(log));
        resource.SetBaseAddress(BaseAddress);

        await resource.InitializeAsync();

        var call = Assert.Single(health.WaitCalls);
        Assert.Equal(BaseAddress, call.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(45), call.Timeout);
    }

    [Fact]
    public async Task InitializeAsync_ProvisionsRealmsInDeclarationOrder()
    {
        var log = new List<string>();
        var resource = CreateResource(log, realms: ["shop", "billing"]);

        await resource.InitializeAsync();

        Assert.Equal(["wait", "ensure:shop", "ensure:billing"], log);
    }

    [Fact]
    public async Task InitializeAsync_ImportsRealmWithImportFileInsteadOfEnsuring()
    {
        var log = new List<string>();
        var options = new KeycloakOptions();
        options.WithRealm("legacy", realm => realm.ImportFilePath = "exports/legacy.json");
        var provisioner = new RecordingProvisioner(log);
        var resource = new KeycloakResource("keycloak", options, new RecordingHealthCheck(log), provisioner);
        resource.SetBaseAddress(BaseAddress);

        await resource.InitializeAsync();

        Assert.Equal(["wait", "import:exports/legacy.json"], log);
        var call = Assert.Single(provisioner.ImportCalls);
        Assert.Equal(BaseAddress, call.BaseAddress);
        Assert.Equal("exports/legacy.json", call.ExportFilePath);
        Assert.True(call.Overwrite);
        Assert.Empty(provisioner.EnsureCalls);
    }

    [Fact]
    public async Task InitializeAsync_WhenHealthCheckTimesOut_SkipsProvisioningAndPropagates()
    {
        var log = new List<string>();
        var health = new RecordingHealthCheck(log) { ExceptionToThrow = new TimeoutException("not ready") };
        var provisioner = new RecordingProvisioner(log);
        var options = new KeycloakOptions();
        options.WithRealm("shop");
        var resource = new KeycloakResource("keycloak", options, health, provisioner);
        resource.SetBaseAddress(BaseAddress);

        await Assert.ThrowsAsync<TimeoutException>(() => resource.InitializeAsync());

        Assert.Equal(["wait"], log);
        Assert.Empty(provisioner.EnsureCalls);
        Assert.Empty(provisioner.ImportCalls);
    }

    [Fact]
    public async Task InitializeAsync_CalledTwice_ProvisionsOnlyOnce()
    {
        var log = new List<string>();
        var resource = CreateResource(log, realms: ["shop"]);

        await resource.InitializeAsync();
        await resource.InitializeAsync();

        Assert.Equal(["wait", "ensure:shop"], log);
    }

    [Fact]
    public async Task InitializeAsync_AlreadyCancelledToken_ThrowsBeforeAnyCall()
    {
        var log = new List<string>();
        var resource = CreateResource(log, realms: ["shop"]);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => resource.InitializeAsync(cts.Token));

        Assert.Empty(log);
    }

    [Fact]
    public async Task InitializeAsync_CancelledDuringHealthWait_PropagatesOperationCanceledException()
    {
        var log = new List<string>();
        using var cts = new CancellationTokenSource();
        var health = new RecordingHealthCheck(log) { CancelDuringWait = cts };
        var provisioner = new RecordingProvisioner(log);
        var options = new KeycloakOptions();
        options.WithRealm("shop");
        var resource = new KeycloakResource("keycloak", options, health, provisioner);
        resource.SetBaseAddress(BaseAddress);

        await Assert.ThrowsAsync<OperationCanceledException>(() => resource.InitializeAsync(cts.Token));

        Assert.Equal(["wait"], log);
        Assert.Empty(provisioner.EnsureCalls);
    }

    [Fact]
    public async Task InitializeAsync_WithoutBaseAddress_Throws()
    {
        var log = new List<string>();
        var resource = new KeycloakResource("keycloak", new KeycloakOptions(), new RecordingHealthCheck(log), new RecordingProvisioner(log));

        await Assert.ThrowsAsync<InvalidOperationException>(() => resource.InitializeAsync());

        Assert.Empty(log);
    }

    private static KeycloakResource CreateResource(List<string> log, string[] realms)
    {
        var options = new KeycloakOptions();
        foreach (var realm in realms)
        {
            options.WithRealm(realm);
        }

        var resource = new KeycloakResource("keycloak", options, new RecordingHealthCheck(log), new RecordingProvisioner(log));
        resource.SetBaseAddress(BaseAddress);
        return resource;
    }
}

/// <summary>
/// Health probe that appends <c>wait</c> to a shared log so ordering against provisioning can be asserted.
/// </summary>
internal sealed class RecordingHealthCheck(List<string> log) : IKeycloakHealthCheck
{
    public List<(Uri BaseAddress, TimeSpan Timeout)> WaitCalls { get; } = [];

    /// <summary>When set, <see cref="WaitUntilReadyAsync"/> throws this instead of completing.</summary>
    public Exception? ExceptionToThrow { get; init; }

    /// <summary>When set, this source is cancelled while the wait is in progress.</summary>
    public CancellationTokenSource? CancelDuringWait { get; init; }

    public Task<KeycloakHealthStatus> CheckAsync(Uri baseAddress, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(KeycloakHealthStatus.Ready);
    }

    public Task WaitUntilReadyAsync(Uri baseAddress, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        log.Add("wait");
        WaitCalls.Add((baseAddress, timeout));
        CancelDuringWait?.Cancel();
        cancellationToken.ThrowIfCancellationRequested();

        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Realm provisioner that appends <c>ensure:&lt;realm&gt;</c> or <c>import:&lt;path&gt;</c> to a shared log.
/// </summary>
internal sealed class RecordingProvisioner(List<string> log) : IKeycloakRealmProvisioner
{
    public List<(Uri BaseAddress, KeycloakRealmDefinition Realm)> EnsureCalls { get; } = [];

    public List<(Uri BaseAddress, string ExportFilePath, bool Overwrite)> ImportCalls { get; } = [];

    public Task EnsureRealmAsync(Uri baseAddress, KeycloakRealmDefinition realm, CancellationToken cancellationToken = default)
    {
        log.Add($"ensure:{realm.Name}");
        EnsureCalls.Add((baseAddress, realm));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task ImportRealmAsync(Uri baseAddress, string exportFilePath, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        log.Add($"import:{exportFilePath}");
        ImportCalls.Add((baseAddress, exportFilePath, overwrite));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ListRealmsAsync(Uri baseAddress, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyList<string>>([]);
    }
}
