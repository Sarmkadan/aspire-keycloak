using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;
using Microsoft.Extensions.Time.Testing;

namespace aspire_keycloak.Tests;

public class HttpKeycloakHealthCheckWaitTests
{
    private const int MaxYieldsPerStep = 100_000;

    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task WaitUntilReadyAsync_CompletesAfterTwoPollsWhenProbeTurnsReady()
    {
        var handler = ScriptedHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var clock = new ObservableTimeProvider();
        var wait = CreateCheck(handler, clock).WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(10));

        var advances = await AdvanceUntilCompletedAsync(wait, clock, PollInterval);

        await wait;
        Assert.Equal(2, advances);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_ThrowsTimeoutWithBaseAddressWhenNeverReady()
    {
        var handler = ScriptedHandler(HttpStatusCode.ServiceUnavailable);
        var clock = new ObservableTimeProvider();
        var wait = CreateCheck(handler, clock).WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(5));

        await AdvanceUntilCompletedAsync(wait, clock, PollInterval);

        var ex = await Assert.ThrowsAsync<TimeoutException>(() => wait);
        Assert.Contains(BaseAddress.ToString(), ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task WaitUntilReadyAsync_RejectsNonPositiveTimeout(int seconds)
    {
        var handler = ScriptedHandler(HttpStatusCode.OK);
        var check = CreateCheck(handler, new ObservableTimeProvider());

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => check.WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(seconds)));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_ThrowsOperationCanceledWhenCancelledMidWait()
    {
        var handler = ScriptedHandler(HttpStatusCode.ServiceUnavailable);
        var clock = new ObservableTimeProvider();
        var check = CreateCheck(handler, clock, pollInterval: TimeSpan.FromMinutes(1));
        using var cts = new CancellationTokenSource();

        var wait = check.WaitUntilReadyAsync(BaseAddress, TimeSpan.FromMinutes(5), cts.Token);
        await YieldUntilAsync(() => wait.IsCompleted || clock.TimersCreated > 0);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }

    [Fact]
    public async Task WaitUntilReadyAsync_ReadyOnFirstProbeMakesOneRequestAndNeverDelays()
    {
        var handler = ScriptedHandler(HttpStatusCode.OK);
        var clock = new ObservableTimeProvider();

        await CreateCheck(handler, clock).WaitUntilReadyAsync(BaseAddress, TimeSpan.FromSeconds(10));

        Assert.Single(handler.Requests);
        Assert.Equal(0, clock.TimersCreated);
    }

    private static HttpKeycloakHealthCheck CreateCheck(StubHttpMessageHandler handler, TimeProvider timeProvider, TimeSpan? pollInterval = null)
    {
        return new HttpKeycloakHealthCheck(new HttpClient(handler), timeProvider) { PollInterval = pollInterval ?? PollInterval };
    }

    /// <summary>
    /// Answers each request with the next scripted status; the last status repeats once the script runs out.
    /// </summary>
    private static StubHttpMessageHandler ScriptedHandler(params HttpStatusCode[] statuses)
    {
        var next = 0;

        return new StubHttpMessageHandler(_ =>
        {
            var status = statuses[Math.Min(next, statuses.Length - 1)];
            next++;

            var body = status == HttpStatusCode.OK ? """{"status":"UP"}""" : """{"status":"DOWN"}""";
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        });
    }

    /// <summary>
    /// Advances the fake clock by <paramref name="step"/> each time a poll delay is pending, until <paramref name="wait"/> completes.
    /// Returns the number of advances made.
    /// </summary>
    private static async Task<int> AdvanceUntilCompletedAsync(Task wait, ObservableTimeProvider clock, TimeSpan step)
    {
        var advances = 0;

        while (true)
        {
            // Each poll delay creates exactly one timer; a timer not yet consumed by Advance means a delay is pending.
            await YieldUntilAsync(() => wait.IsCompleted || clock.TimersCreated > advances);
            if (wait.IsCompleted)
            {
                return advances;
            }

            clock.Advance(step);
            advances++;
        }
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
    /// <see cref="FakeTimeProvider"/> that counts the poll-delay timers created, so tests can tell when a poll delay is pending.
    /// Per-probe deadline timers (owned by a <see cref="CancellationTokenSource"/>) are not poll delays and are not counted.
    /// </summary>
    private sealed class ObservableTimeProvider : FakeTimeProvider
    {
        public int TimersCreated { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            if (state is not CancellationTokenSource)
            {
                TimersCreated++;
            }

            return base.CreateTimer(callback, state, dueTime, period);
        }
    }
}
