using System.Buffers;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Aspire.Hosting.Keycloak;

/// <summary>
/// <see cref="IKeycloakHealthCheck"/> implementation that probes <c>{baseAddress}/health/ready</c> over HTTP.
/// </summary>
public sealed class HttpKeycloakHealthCheck : IKeycloakHealthCheck
{
    private const string ReadyPath = "health/ready";
    private const string DownStatus = "DOWN";
    private const int UnhealthyThreshold = 3;
    private const int MaxBodyBytes = 64 * 1024;

    private readonly HttpClient _httpClient;
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// Delay between consecutive health probes while <see cref="WaitUntilReadyAsync"/> is polling.
    /// Defaults to one second.
    /// </summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Creates an HTTP-based health check.
    /// </summary>
    /// <param name="httpClient">Client used to call the Keycloak management endpoints.</param>
    /// <param name="timeProvider">Clock used when polling; defaults to <see cref="TimeProvider.System"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="httpClient"/> is <see langword="null"/>.</exception>
    public HttpKeycloakHealthCheck(HttpClient httpClient, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        _httpClient = httpClient;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Maps the response of <c>/health/ready</c> as follows: a transport failure or client-side timeout is
    /// <see cref="KeycloakHealthStatus.Unreachable"/>; a success is <see cref="KeycloakHealthStatus.Ready"/>
    /// unless the body reports <c>"status":"DOWN"</c>; a 503 reporting <c>DOWN</c> is <see cref="KeycloakHealthStatus.Starting"/>;
    /// anything else is <see cref="KeycloakHealthStatus.Unhealthy"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> is not an absolute URI.</exception>
    /// <exception cref="OperationCanceledException">The caller's <paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<KeycloakHealthStatus> CheckAsync(Uri baseAddress, CancellationToken cancellationToken = default)
    {
        var requestUri = BuildReadyUri(baseAddress);

        try
        {
            using var response = await _httpClient.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            var body = await ReadBoundedBodyAsync(response.Content, cancellationToken).ConfigureAwait(false);
            var reportsDown = ReportsDown(body);

            if (response.IsSuccessStatusCode)
            {
                return reportsDown ? KeycloakHealthStatus.Unhealthy : KeycloakHealthStatus.Ready;
            }

            if (response.StatusCode == HttpStatusCode.ServiceUnavailable && reportsDown)
            {
                return KeycloakHealthStatus.Starting;
            }

            return KeycloakHealthStatus.Unhealthy;
        }
        catch (HttpRequestException)
        {
            return KeycloakHealthStatus.Unreachable;
        }
        catch (IOException)
        {
            // The connection dropped while the body was being read.
            return KeycloakHealthStatus.Unreachable;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient raises TaskCanceledException on its own timeout; only the caller's token should propagate.
            return KeycloakHealthStatus.Unreachable;
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Probes with <see cref="CheckAsync"/> every <see cref="PollInterval"/> and returns as soon as the instance is
    /// <see cref="KeycloakHealthStatus.Ready"/>. The wait fails early when <see cref="KeycloakHealthStatus.Unhealthy"/>
    /// is observed three times in a row; any other status resets that count.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="baseAddress"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseAddress"/> is not an absolute URI.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="timeout"/> or <see cref="PollInterval"/> is not greater than <see cref="TimeSpan.Zero"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The instance reported <see cref="KeycloakHealthStatus.Unhealthy"/> three times in a row.</exception>
    /// <exception cref="TimeoutException"><paramref name="timeout"/> elapsed before the instance became ready.</exception>
    /// <exception cref="OperationCanceledException">The caller's <paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task WaitUntilReadyAsync(Uri baseAddress, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(timeout, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(PollInterval, TimeSpan.Zero);

        var started = _timeProvider.GetTimestamp();
        var consecutiveUnhealthy = 0;
        var lastStatus = KeycloakHealthStatus.Unreachable;

        while (true)
        {
            var budget = timeout - _timeProvider.GetElapsedTime(started);
            if (budget <= TimeSpan.Zero)
            {
                throw CreateTimeoutException(baseAddress, timeout, lastStatus);
            }

            KeycloakHealthStatus status;
            try
            {
                status = await CheckWithinAsync(baseAddress, budget, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Only the per-probe deadline can cancel here, because the caller's token is still live.
                throw CreateTimeoutException(baseAddress, timeout, lastStatus);
            }

            lastStatus = status;

            if (status == KeycloakHealthStatus.Ready)
            {
                return;
            }

            consecutiveUnhealthy = status == KeycloakHealthStatus.Unhealthy ? consecutiveUnhealthy + 1 : 0;
            if (consecutiveUnhealthy >= UnhealthyThreshold)
            {
                throw new InvalidOperationException(
                    $"Keycloak at '{baseAddress}' reported unhealthy {UnhealthyThreshold} times in a row.");
            }

            var remaining = timeout - _timeProvider.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                throw CreateTimeoutException(baseAddress, timeout, status);
            }

            // Never sleep past the deadline, so the timeout is enforced close to its nominal value.
            await Task.Delay(remaining < PollInterval ? remaining : PollInterval, _timeProvider, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Runs one <see cref="CheckAsync"/> that is cancelled once <paramref name="budget"/> has elapsed on the injected clock.
    /// </summary>
    private async Task<KeycloakHealthStatus> CheckWithinAsync(Uri baseAddress, TimeSpan budget, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(budget, _timeProvider);
        using var probe = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

        return await CheckAsync(baseAddress, probe.Token).ConfigureAwait(false);
    }

    private static TimeoutException CreateTimeoutException(Uri baseAddress, TimeSpan timeout, KeycloakHealthStatus lastStatus)
    {
        return new TimeoutException(
            $"Keycloak at '{baseAddress}' did not become ready within {timeout}. Last observed status: {lastStatus}.");
    }

    /// <summary>
    /// Reads at most <see cref="MaxBodyBytes"/> of the body as UTF-8. A body longer than that is not read further
    /// and yields an empty string, so it carries no status and the HTTP status code alone decides the outcome.
    /// </summary>
    private static async Task<string> ReadBoundedBodyAsync(HttpContent content, CancellationToken cancellationToken)
    {
        // One byte past the limit is enough to tell "exactly at the limit" from "over it".
        const int readLimit = MaxBodyBytes + 1;

        var buffer = ArrayPool<byte>.Shared.Rent(readLimit);
        try
        {
            await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);

            var total = 0;
            while (total < readLimit)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(total, readLimit - total), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return total > MaxBodyBytes ? string.Empty : Encoding.UTF8.GetString(buffer, 0, total);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static Uri BuildReadyUri(Uri baseAddress)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        if (!baseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("Base address must be an absolute URI.", nameof(baseAddress));
        }

        // Keep a path prefix (e.g. /auth): without a trailing slash, Uri would replace the last segment.
        var root = baseAddress.AbsolutePath.EndsWith('/')
            ? baseAddress
            : new UriBuilder(baseAddress) { Path = baseAddress.AbsolutePath + "/" }.Uri;

        return new Uri(root, ReadyPath);
    }

    private static bool ReportsDown(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("status", out var status)
                && status.ValueKind == JsonValueKind.String
                && status.GetString() == DownStatus;
        }
        catch (JsonException)
        {
            // A non-JSON body carries no status; the HTTP status code alone decides the outcome.
            return false;
        }
    }
}
