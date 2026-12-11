using System.Net;
using System.Text;
using Aspire.Hosting.Keycloak;

namespace aspire_keycloak.Tests;

public class HttpKeycloakHealthCheckBodyLimitTests
{
    private static readonly Uri BaseAddress = new("http://localhost:8080");
    private const long FiveMegabytes = 5L * 1024 * 1024;

    // Body is bounded to 64 KiB plus the one extra byte used to detect an oversized body.
    private const long MaxBytesRead = 64 * 1024 + 1;

    [Fact]
    public async Task CheckAsync_OversizedBodyWith200_ReturnsReadyAndReadsAtMostLimit()
    {
        var body = new CountingBodyStream(FiveMegabytes);
        var check = CreateCheck(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamBodyContent(body) });

        var status = await check.CheckAsync(BaseAddress);

        Assert.Equal(KeycloakHealthStatus.Ready, status);
        Assert.True(body.BytesHandedOut <= MaxBytesRead, $"Read {body.BytesHandedOut} bytes; expected at most {MaxBytesRead}.");
    }

    [Fact]
    public async Task CheckAsync_OversizedBodyWith503_ReturnsUnhealthy()
    {
        var body = new CountingBodyStream(FiveMegabytes);
        var check = CreateCheck(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StreamBodyContent(body) });

        var status = await check.CheckAsync(BaseAddress);

        Assert.Equal(KeycloakHealthStatus.Unhealthy, status);
        Assert.True(body.BytesHandedOut <= MaxBytesRead, $"Read {body.BytesHandedOut} bytes; expected at most {MaxBytesRead}.");
    }

    [Fact]
    public async Task CheckAsync_SmallDownBodyWith503_StillReturnsStarting()
    {
        var check = CreateCheck(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("""{"status":"DOWN"}""", Encoding.UTF8, "application/json"),
        });

        var status = await check.CheckAsync(BaseAddress);

        Assert.Equal(KeycloakHealthStatus.Starting, status);
    }

    [Fact]
    public async Task CheckAsync_BodyStreamThrowsIOException_ReturnsUnreachable()
    {
        var body = new CountingBodyStream(FiveMegabytes, _ => throw new IOException("connection reset"));
        var check = CreateCheck(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamBodyContent(body) });

        var status = await check.CheckAsync(BaseAddress);

        Assert.Equal(KeycloakHealthStatus.Unreachable, status);
    }

    [Fact]
    public async Task CheckAsync_CancelledWhileReadingBody_ThrowsOperationCanceledException()
    {
        var body = new CountingBodyStream(FiveMegabytes, cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken));
        var check = CreateCheck(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamBodyContent(body) });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => check.CheckAsync(BaseAddress, cts.Token));
    }

    private static HttpKeycloakHealthCheck CreateCheck(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(respond));
        return new HttpKeycloakHealthCheck(httpClient) { PollInterval = TimeSpan.FromMilliseconds(5) };
    }

    /// <summary>
    /// <see cref="HttpContent"/> that exposes the given stream directly, so the test can observe how many bytes are read.
    /// </summary>
    private sealed class StreamBodyContent(Stream body) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException("The body is only readable as a stream.");

        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken) =>
            Task.FromResult(body);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    /// <summary>
    /// Read-only stream that produces <c>totalBytes</c> of <c>'x'</c> and counts the bytes it hands out.
    /// <paramref name="beforeRead"/> runs before every read, so a test can fail or block the stream.
    /// </summary>
    private sealed class CountingBodyStream(long totalBytes, Func<CancellationToken, Task>? beforeRead = null) : Stream
    {
        public long BytesHandedOut { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (beforeRead is not null)
            {
                await beforeRead(cancellationToken).ConfigureAwait(false);
            }

            var count = (int)Math.Min(buffer.Length, totalBytes - BytesHandedOut);
            if (count <= 0)
            {
                return 0;
            }

            buffer.Span[..count].Fill((byte)'x');
            BytesHandedOut += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
