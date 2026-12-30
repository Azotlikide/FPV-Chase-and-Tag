using System.Net;
using System.Security.Cryptography;
using FPVChaseAndTag.Installation;

partial class Program
{
    static void TelemetryArchiveDownloadIsBounded()
    {
        using var scope = new TelemetryStatusScope();
        var destination = Path.Combine(scope.StateRoot, "dependency.zip");
        var expected = "fixture bytes"u8.ToArray();
        var digest = Convert.ToHexString(SHA256.HashData(expected));
        const string release = "https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v3.0.1/UE4SS_v3.0.1.zip";
        const string asset = "https://release-assets.githubusercontent.com/fixture?value=opaque";
        var previous = "preserve existing data";
        File.WriteAllText(destination, previous);

        static HttpResponseMessage Body(byte[] bytes, bool chunked = false)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            if (chunked)
            {
                response.Content.Headers.ContentLength = null;
            }
            return response;
        }

        static HttpResponseMessage Redirect(string url) =>
            new(HttpStatusCode.Found) { Headers = { Location = new Uri(url, UriKind.RelativeOrAbsolute) } };

        void Run(Func<Uri, HttpResponseMessage> respond, CancellationToken token = default)
        {
            using var client = new HttpClient(new ArchiveFixtureHandler(respond));
            TelemetryInstallationManager.DownloadArchiveAsync(client, destination, expected.Length, digest, token)
                .GetAwaiter().GetResult();
        }

        void Reject(Func<Uri, HttpResponseMessage> respond)
        {
            try
            {
                Run(respond);
                throw new InvalidOperationException("Invalid archive accepted.");
            }
            catch (InvalidOperationException ex)
            {
                Equal("ue4ss-download-failed", ex.Message);
                Equal(null, ex.InnerException);
            }
            Equal(previous, File.ReadAllText(destination));
            Equal(false, Directory.EnumerateFiles(scope.StateRoot, "*.partial-*").Any());
        }

        foreach (var target in new[]
        {
            "/relative", "http://release-assets.githubusercontent.com/archive",
            "https://release-assets.githubusercontent.com:8080/fixture",
            "https://example.invalid/archive", "https://name@objects.githubusercontent.com/archive",
            "https://release-assets.githubusercontent.com.example.invalid/fixture", asset + "#fragment",
        })
        {
            Reject(uri =>
            {
                Equal(release, uri.AbsoluteUri);
                return Redirect(target);
            });
        }
        Reject(_ => Redirect(asset));
        Reject(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        Reject(_ => throw new HttpRequestException("private diagnostic"));
        Reject(_ => throw new TaskCanceledException("request timeout"));
        Reject(_ => Body(new byte[expected.Length]));
        Reject(_ => Body(new byte[expected.Length + 1]));
        Reject(_ => Body(expected[..^1], chunked: true));
        Reject(_ => Body([.. expected, 0], chunked: true));
        Reject(_ =>
        {
            var encoded = Body(expected);
            encoded.Content.Headers.ContentEncoding.Add("gzip");
            return encoded;
        });
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Throws<OperationCanceledException>(() => Run(_ => Body(expected), cancellation.Token));
        Equal(previous, File.ReadAllText(destination));
        using var interrupted = new CancellationTokenSource();
        using var stream = new InterruptedArchiveStream(expected, interrupted);
        Throws<OperationCanceledException>(() => Run(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(stream),
        }, interrupted.Token));
        Equal(true, interrupted.IsCancellationRequested);
        Equal(previous, File.ReadAllText(destination));
        Equal(false, Directory.EnumerateFiles(scope.StateRoot, "*.partial-*").Any());

        var requests = new List<string>();
        Run(uri =>
        {
            requests.Add(uri.AbsoluteUri);
            return uri.AbsoluteUri == release ? Redirect(asset) : Body(expected, chunked: true);
        });
        Equal(true, requests.SequenceEqual([release, asset]));
        Equal(true, File.ReadAllBytes(destination).SequenceEqual(expected));
        Run(_ => Body(expected));
        Equal(true, File.ReadAllBytes(destination).SequenceEqual(expected));
        Equal(false, Directory.EnumerateFiles(scope.StateRoot, "*.partial-*").Any());
    }

    private sealed class InterruptedArchiveStream(byte[] bytes, CancellationTokenSource interrupt) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position > 0)
            {
                interrupt.Cancel();
            }
            return base.ReadAsync(buffer[..1], cancellationToken);
        }
    }

    private sealed class ArchiveFixtureHandler(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Equal(HttpMethod.Get, request.Method);
            Equal(null, request.Headers.Authorization);
            return Task.FromResult(respond(request.RequestUri!));
        }
    }
}
