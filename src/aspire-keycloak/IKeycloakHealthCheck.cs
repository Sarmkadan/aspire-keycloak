namespace Aspire.Hosting.Keycloak;

/// <summary>
/// Readiness state reported by a Keycloak instance.
/// </summary>
public enum KeycloakHealthStatus
{
    /// <summary>The instance is not reachable yet.</summary>
    Unreachable,

    /// <summary>The instance responds but is still starting (e.g. database migrations).</summary>
    Starting,

    /// <summary>The instance is ready to serve requests.</summary>
    Ready,

    /// <summary>The instance reports a failed health check.</summary>
    Unhealthy,
}

/// <summary>
/// Probes the Keycloak management endpoints (<c>/health/ready</c>, <c>/health/live</c>) to determine readiness.
/// </summary>
public interface IKeycloakHealthCheck
{
    /// <summary>
    /// Checks the current health of the instance behind <paramref name="baseAddress"/>.
    /// </summary>
    /// <param name="baseAddress">Base URL of the Keycloak instance, e.g. <c>http://localhost:8080</c>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The observed health status.</returns>
    Task<KeycloakHealthStatus> CheckAsync(Uri baseAddress, CancellationToken cancellationToken = default);

    /// <summary>
    /// Polls until the instance reports <see cref="KeycloakHealthStatus.Ready"/> or <paramref name="timeout"/> elapses.
    /// </summary>
    /// <param name="baseAddress">Base URL of the Keycloak instance.</param>
    /// <param name="timeout">Maximum time to wait.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="TimeoutException">Thrown when the instance does not become ready in time.</exception>
    Task WaitUntilReadyAsync(Uri baseAddress, TimeSpan timeout, CancellationToken cancellationToken = default);
}
