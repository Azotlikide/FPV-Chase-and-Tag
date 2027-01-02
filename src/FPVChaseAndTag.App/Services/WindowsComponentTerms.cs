using System.IO;
using System.Security.Cryptography;
using System.Text;
using FPVChaseAndTag.Persistence;

namespace FPVChaseAndTag.App.Services;

internal static class WindowsComponentTerms
{
    private const int ReceiptLimit = 128;
    internal static string Text { get; } = ReadTerms();

    // Remember this text for this Windows profile, independently of app
    // versions, folders and gameplay settings. Never transmit the receipt.
    internal static bool Confirm(string path, Func<bool> ask)
    {
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Text)));
        var receipt = Encoding.UTF8.GetBytes($"{{\"accepted\":\"{digest}\"}}");
        var saved = BoundedJsonFile.Read(path, ReceiptLimit, maximumDepth: 2, quarantineInvalid: false);
        if (saved.Status == BoundedJsonFileStatus.Loaded && receipt.AsSpan().SequenceEqual(saved.Utf8Json))
        {
            return true;
        }
        if (!ask())
        {
            return false;
        }
        try
        {
            AtomicFile.WriteAllBytes(path, receipt, ReceiptLimit);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Approval is valid for this session. Ask again on the next launch.
        }
        return true;
    }

    private static string ReadTerms()
    {
        using var stream = typeof(WindowsComponentTerms).Assembly.GetManifestResourceStream("WindowsComponentTerms.txt")
            ?? throw new InvalidOperationException("Missing Windows component terms.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var text = reader.ReadToEnd().ReplaceLineEndings("\n").Trim();
        return text.Length > 0 ? text : throw new InvalidOperationException("Empty Windows component terms.");
    }
}
