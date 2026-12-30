using System.Net;
using System.Security.Cryptography;

namespace FPVChaseAndTag.Installation;

public sealed partial class TelemetryInstallationManager
{
    private static readonly Uri ArchiveRelease = new(
        "https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v3.0.1/UE4SS_v3.0.1.zip");

    private static async Task StageUe4ssArchiveAsync(string destination, CancellationToken cancellationToken)
    {
        using var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            MaxResponseHeadersLength = 32,
        });
        await DownloadArchiveAsync(client, destination, Ue4ssArchivePayload.Length, ApprovedUe4ssArchiveSha256,
            cancellationToken).ConfigureAwait(false);
    }

    internal static async Task DownloadArchiveAsync(HttpClient client, string destination, long length,
        string sha256, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        var temporary = destination + ".partial-" + Guid.NewGuid().ToString("N");
        var created = false;
        try
        {
            using var response = await GetArchiveResponseAsync(client, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK ||
                response.Content.Headers.ContentLength is long size && size != length ||
                response.Content.Headers.ContentEncoding.Count != 0)
            {
                throw new InvalidDataException();
            }

            await using (var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
            await using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                created = true;
                var buffer = new byte[65536];
                var remaining = length;
                while (remaining > 0)
                {
                    var count = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), token)
                        .ConfigureAwait(false);
                    if (count == 0)
                    {
                        throw new EndOfStreamException();
                    }
                    await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
                    remaining -= count;
                }
                if (await input.ReadAsync(buffer.AsMemory(0, 1), token).ConfigureAwait(false) != 0)
                {
                    throw new InvalidDataException();
                }
            }

            await VerifyRegularFileAsync(temporary, new PayloadFile("UE4SS_v3.0.1.zip", length, sha256), token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
            created = false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or
                                   UnauthorizedAccessException or OperationCanceledException or CryptographicException or
                                   FormatException)
        {
            throw new InvalidOperationException("ue4ss-download-failed");
        }
        finally
        {
            if (created)
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static async Task<HttpResponseMessage> GetArchiveResponseAsync(HttpClient client, CancellationToken token)
    {
        var initial = await client.GetAsync(ArchiveRelease, HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        if (initial.StatusCode == HttpStatusCode.OK)
        {
            return initial;
        }

        Uri location;
        using (initial)
        {
            if (initial.StatusCode is not (HttpStatusCode.Found or HttpStatusCode.TemporaryRedirect) ||
                initial.Headers.Location is not { IsAbsoluteUri: true } redirect ||
                redirect.Scheme != Uri.UriSchemeHttps || !redirect.IsDefaultPort ||
                redirect.UserInfo.Length != 0 || redirect.Fragment.Length != 0 ||
                redirect.IdnHost is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
            {
                throw new InvalidDataException();
            }
            location = redirect;
        }
        return await client.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
    }
}
