using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;
using Microsoft.Extensions.Time.Testing;

namespace aspire_keycloak.Tests;

public class HttpKeycloakHealthCheckProbeDeadlineTests
{
    private const int MaxYieldsPerStep = 100_000;

    private static readonly Uri BaseAddress = new("http://localhost:8080");

    [Fact]
    public async Task WaitUntilReadyAsync_HangingProbe_ThrowsTimeoutAfterDeadline()
    {
        var handler = new HangingHandler();
        var clock = new FakeTimeProvider();
        var wait = CreateCheck(handler, clock).WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(5));

        await YieldUntilAsync(() => handler.Requests == 1);
        clock.Advance(TimeSpan.FromSeconds(5));
        await YieldUntilAsync(() => wait.IsCompleted);

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => wait);
        Assert.Contains(BaseAddress.ToString(), ex.Message);
        Assert.Equal(1, handler.Requests);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_HangingProbe_CallerCancellation_ThrowsOperationCanceled()
    {
        var handler = new HangingHandler();
        var clock = new FakeTimeProvider();
        using var cts = new CancellationTokenSource();
        var wait = CreateCheck(handler, clock).WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(5), cts.Token);

        await YieldUntilAsync(() => handler.Requests == 1);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_SlowThenReady_DoesNotTimeOut()
    {
        var clock = new FakeTimeProvider();
        var handler = new SlowReadyHandler(clock, TimeSpan.FromSeconds(1));
        var wait = CreateCheck(handler, clock).WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(5));

        await YieldUntilAsync(() => handler.Requests == 1);
        clock.Advance(TimeSpan.FromSeconds(1));
        await YieldUntilAsync(() => wait.IsCompleted);

        await wait;
        Assert.Equal(1, handler.Requests);
    }

    private static HttpKeycloakHealthCheck CreateCheck(HttpMessageHandler handler, TimeProvider timeProvider)
    {
        return new HttpKeycloakHealthCheck(new HttpClient(handler), timeProvider);
    }

    private static async Task YieldUntilAsync(Func<bool> condition)
    {
        for (var yields = 0; !condition(); yields++)
        {
            Assert.True(yields < MaxYieldsPerStep, "Condition was not reached while yielding.");
            await Task.Yield();
        }
    }

    /// <summary>
    /// Handler that records each request and never answers it; it only returns once the request is cancelled.
    /// </summary>
    private sealed class HangingHandler : CountingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RecordRequest();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    /// <summary>
    /// Handler that takes <see cref="_delay"/> of fake time to answer the first request with a ready status.
    /// </summary>
    private sealed class SlowReadyHandler(TimeProvider clock, TimeSpan delay) : CountingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var answered = Task.Delay(delay, clock, cancellationToken);
            RecordRequest();
            await answered.ConfigureAwait(false);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"status":"UP"}""", Encoding.UTF8, "application/json"),
            };
        }
    }

    private abstract class CountingHandler : HttpMessageHandler
    {
        private int _requests;

        /// <summary>The number of requests this handler has received so far.</summary>
        public int Requests => Volatile.Read(ref _requests);

        protected void RecordRequest()
        {
            Interlocked.Increment(ref _requests);
        }
    }
}
