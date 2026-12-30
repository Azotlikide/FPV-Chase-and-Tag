namespace FPVChaseAndTag.Telemetry;

public static class UncrashedTelemetryFileReader
{
    public static bool TryReadLatest(
        string path,
        out TelemetryFrame? frame,
        out TelemetryReadError error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        frame = null;
        error = TelemetryReadError.None;
        byte[] buffer;
        int frameSize;

        try
        {
            // A provider caches its resolved pathname across polls. Recheck it
            // even when the manifest was safe at subscription time.
            var fullPath = Path.GetFullPath(path);
            if (Path.GetDirectoryName(fullPath) is not { } directory || !TelemetryPaths.IsSafeDirectoryPath(directory) ||
                (File.GetAttributes(fullPath) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            {
                error = TelemetryReadError.AccessDenied;
                return false;
            }
            using var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                bufferSize: TelemetryFrameCodec.FileSize,
                FileOptions.SequentialScan);

            var fileName = Path.GetFileName(fullPath);
            (buffer, frameSize) = stream.Length switch
            {
                TelemetryFrameCodec.FileSize when !string.Equals(fileName, TelemetryPaths.LegacyTelemetryFileName, StringComparison.OrdinalIgnoreCase) =>
                    (new byte[TelemetryFrameCodec.FileSize], TelemetryFrameCodec.FrameSize),
                TelemetryFrameCodec.LegacyFileSize when !string.Equals(fileName, TelemetryPaths.TelemetryFileName, StringComparison.OrdinalIgnoreCase) =>
                    (new byte[TelemetryFrameCodec.LegacyFileSize], TelemetryFrameCodec.LegacyFrameSize),
                _ => ([], 0),
            };
            if (frameSize == 0)
            {
                error = TelemetryReadError.TruncatedFile;
                return false;
            }

            var total = 0;
            while (total < buffer.Length)
            {
                var read = stream.Read(buffer, total, buffer.Length - total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            if (total != buffer.Length || stream.Length != buffer.Length)
            {
                error = TelemetryReadError.TruncatedFile;
                return false;
            }
        }
        catch (FileNotFoundException)
        {
            error = TelemetryReadError.FileMissing;
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            error = TelemetryReadError.FileMissing;
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            error = TelemetryReadError.AccessDenied;
            return false;
        }
        catch (IOException)
        {
            error = TelemetryReadError.IoFailure;
            return false;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            error = TelemetryReadError.AccessDenied;
            return false;
        }

        var firstValid = TelemetryFrameCodec.TryDecode(
            buffer.AsSpan(0, frameSize), out var first, out _);
        var secondValid = TelemetryFrameCodec.TryDecode(
            buffer.AsSpan(frameSize, frameSize), out var second, out _);

        if (!firstValid && !secondValid)
        {
            error = TelemetryReadError.NoValidFrame;
            return false;
        }

        if (!firstValid)
        {
            frame = second;
            return true;
        }

        if (!secondValid)
        {
            frame = first;
            return true;
        }

        // A restart can leave one intact slot from the previous process. The
        // two counters have no common ordering until both slots are replaced.
        var difference = unchecked(second!.Sequence - first!.Sequence);
        if (first.SessionEpoch != second.SessionEpoch || difference == 0x8000_0000u ||
            difference == 0 && !buffer.AsSpan(0, frameSize).SequenceEqual(buffer.AsSpan(frameSize)))
        {
            error = TelemetryReadError.NoValidFrame;
            return false;
        }

        frame = IsSequenceNewer(second.Sequence, first.Sequence) ? second : first;
        return true;
    }

    internal static bool IsSequenceNewer(uint candidate, uint baseline) =>
        candidate != baseline && unchecked((int)(candidate - baseline)) > 0;
}
