using System.Numerics;
using FPVChaseAndTag.App;
using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Telemetry;

partial class Program
{
    static void DroneThumbnailExtractionIsBounded()
    {
        DroneThumbnailCaptureResult? first = null;
        DroneThumbnailCaptureResult? second = null;
        DroneThumbnailCaptureResult? badgeAdjacent = null;
        System.Windows.Int32Rect tinyCrop = default;
        System.Windows.Int32Rect tinyCropWithLogo = default;
        System.Windows.Int32Rect defaultCropWithLogo = default;
        System.Windows.Int32Rect largeCrop = default;
        System.Windows.Int32Rect largeCropWithLogo = default;
        System.Windows.Int32Rect badgeAdjacentCrop = default;
        RunOnSta(() =>
        {
            var frame = CreateDroneCardFrame(squareCount: 1);
            first = DroneCardThumbnailFixture.Extract(frame);
            second = DroneCardThumbnailFixture.Extract(frame);
            tinyCrop = DroneCardThumbnailFixture.SelectContentCropForTest(
                CreateDroneCardFrame(squareCount: 1, droneWidth: 12, droneHeight: 8));
            tinyCropWithLogo = DroneCardThumbnailFixture.SelectContentCropForTest(
                CreateDroneCardFrame(
                    squareCount: 1,
                    droneWidth: 12,
                    droneHeight: 8,
                    includeTopLeftLogo: true));
            defaultCropWithLogo = DroneCardThumbnailFixture.SelectContentCropForTest(
                CreateDroneCardFrame(squareCount: 1, includeTopLeftLogo: true));
            largeCrop = DroneCardThumbnailFixture.SelectContentCropForTest(
                CreateDroneCardFrame(squareCount: 1, droneWidth: 64, droneHeight: 42));
            largeCropWithLogo = DroneCardThumbnailFixture.SelectContentCropForTest(
                CreateDroneCardFrame(
                    squareCount: 1,
                    droneWidth: 64,
                    droneHeight: 42,
                    includeTopLeftLogo: true));
            badgeAdjacentCrop = DroneCardThumbnailFixture.SelectContentCropForTest(
                CreateBadgeAdjacentDroneCardFrame());
            badgeAdjacent = DroneCardThumbnailFixture.Extract(CreateBadgeAdjacentDroneCardFrame());
            var disposableFrame = CreateDroneCardFrame(squareCount: 1);
            _ = DroneCardThumbnailFixture.ExtractAndClear(disposableFrame);
            Equal(true, disposableFrame.Pixels.All(value => value == 0));
            Throws<InvalidDataException>(() => DroneCardThumbnailFixture.Extract(
                CreateDroneCardFrame(squareCount: 0)));
            Throws<InvalidDataException>(() => DroneCardThumbnailFixture.Extract(
                CreateDroneCardFrame(squareCount: 2)));
            Throws<InvalidDataException>(() => DroneCardThumbnailFixture.Extract(
                CreateDroneCardFrame(squareCount: 1, drawDrone: false)));
        });

        Equal(true, first!.Succeeded);
        Equal(true, first.PixelWidth is >= DroneProfilePayload.MinimumThumbnailPixels and
            <= DroneProfilePayload.MaximumThumbnailPixels);
        Equal(first.PixelWidth, first.PixelHeight);
        Equal(true, first.PngBytes!.Length <= DroneProfilePayload.MaximumThumbnailBytes);
        Equal(first.Sha256, second!.Sha256);
        Equal(true, first.PngBytes.AsSpan().SequenceEqual(second.PngBytes));
        Equal(true, first.HasLocalPreview);
        Equal(DroneThumbnailExtractor.MaximumLocalPreviewDimension, first.PreviewPixelWidth);
        Equal(first.PreviewPixelWidth, first.PreviewPixelHeight);
        Equal(true, first.PreviewPngBytes!.Length <=
            DroneThumbnailExtractor.MaximumLocalPreviewPngBytes);
        Equal(first.PreviewSha256, second.PreviewSha256);
        Equal(true, first.PreviewPngBytes.AsSpan().SequenceEqual(second.PreviewPngBytes));
        Equal(false, first.PreviewPngBytes.AsSpan().SequenceEqual(first.PngBytes));
        Equal(true, badgeAdjacentCrop.X >= 177 || badgeAdjacentCrop.Y >= 65);
        Equal(0, CountGoldPixels(badgeAdjacent!.PreviewPngBytes!));
        RunOnSta(() => Equal(true, DroneThumbnailCache.TryDecodeLocalPreview(
            first.PreviewPngBytes,
            first.PreviewSha256) is not null));
        Equal(true, tinyCrop.Width is >= DroneProfilePayload.MinimumThumbnailPixels and <= 48);
        Equal(tinyCrop.Width, tinyCrop.Height);
        Equal(tinyCrop.X, tinyCropWithLogo.X);
        Equal(tinyCrop.Y, tinyCropWithLogo.Y);
        Equal(tinyCrop.Width, tinyCropWithLogo.Width);
        Equal(true, tinyCrop.X <= 202 && tinyCrop.X + tinyCrop.Width >= 214);
        Equal(true, tinyCrop.Y <= 92 && tinyCrop.Y + tinyCrop.Height >= 100);
        Equal(true, largeCrop.Width is >= 64 and <= 92);
        Equal(true, largeCrop.X <= 176 && largeCrop.X + largeCrop.Width >= 240);
        Equal(true, largeCrop.Y <= 75 && largeCrop.Y + largeCrop.Height >= 117);
        Equal(true, defaultCropWithLogo.X >= 177 || defaultCropWithLogo.Y >= 65);
        Equal(true, largeCropWithLogo.X >= 177 || largeCropWithLogo.Y >= 65);
        var networkBytes = ProtocolCodec.Encode(
            new DroneProfileUpdateMessage(
                new string('a', 32),
                "CLIENT",
                "drone-v1-0123456789abcdef01234567",
                "Air 75 II Racing",
                1,
                first.PngBytes,
                first.Sha256),
            1,
            ProtocolChannel.ReliableControl);
        Equal(true, ProtocolCodec.TryDecode(networkBytes, out var envelope, out var error));
        Equal(string.Empty, error);
        Equal(typeof(DroneProfileUpdateMessage), envelope.Message.GetType());
        var decodedProfile = (DroneProfileUpdateMessage)envelope.Message;
        Equal(true, decodedProfile.ThumbnailPng!.AsSpan().SequenceEqual(first.PngBytes));
        Equal(first.Sha256, decodedProfile.ThumbnailSha256);
        Equal(false, decodedProfile.ThumbnailPng.AsSpan().SequenceEqual(first.PreviewPngBytes));
    }

    static void DroneThumbnailCacheRequiresIdentity()
    {
        DroneThumbnailCaptureResult? capture = null;
        RunOnSta(() => capture = DroneCardThumbnailFixture.Extract(CreateDroneCardFrame(squareCount: 1)));
        using var directory = new TemporaryDirectory();
        var cacheRoot = Path.Combine(directory.Path, "drone-profiles");
        var cache = new DroneThumbnailCache(cacheRoot);
        var validFrame = CreateDroneIdentityFrame("drone-v1-0123456789abcdef01234567", "Air 75 II Racing");
        var untrustedFrame = validFrame with { State = TelemetryState.None };
        var malformedIdentityFrame = validFrame with { DroneId = "drone-v1-0123456789abcdef" };
        var punctuationIdentityFrame = validFrame with { DroneDisplayName = "*" };
        var numericIdentityFrame = validFrame with
        {
            DroneId = "drone-v1-89abcdef0123456789abcdef",
            DroneDisplayName = "1",
            DroneProfileGeneration = validFrame.DroneProfileGeneration + 1,
        };

        Equal(false, cache.TryStore(untrustedFrame, capture!));
        Equal(false, cache.TryStore(malformedIdentityFrame, capture!));
        Equal(false, cache.TryStore(punctuationIdentityFrame, capture!));
        Equal(false, cache.TryLoad(punctuationIdentityFrame, out _));
        var numericCache = new DroneThumbnailCache(Path.Combine(directory.Path, "numeric-drone-profiles"));
        Equal(true, numericCache.TryStore(numericIdentityFrame, capture!));
        Equal(true, numericCache.TryLoad(numericIdentityFrame, out var loadedNumeric));
        Equal("1", loadedNumeric!.DisplayName);
        Equal(true, cache.TryStore(validFrame, capture!));
        Equal(true, cache.TryLoad(validFrame, out var loaded));
        Equal(validFrame.DroneId, loaded!.DroneId);
        Equal(validFrame.DroneDisplayName, loaded.DisplayName);
        Equal(capture!.Sha256, loaded.Sha256);
        Equal(true, capture.PngBytes!.AsSpan().SequenceEqual(loaded.PngBytes));
        Equal(true, loaded.HasLocalPreview);
        Equal(capture.PreviewPixelWidth, loaded.PreviewPixelWidth);
        Equal(capture.PreviewPixelHeight, loaded.PreviewPixelHeight);
        Equal(capture.PreviewSha256, loaded.PreviewSha256);
        Equal(true, capture.PreviewPngBytes!.AsSpan().SequenceEqual(loaded.PreviewPngBytes));
        RunOnSta(() =>
        {
            Equal(true, DroneThumbnailCache.TryDecode(loaded) is not null);
            Equal(true, DroneThumbnailCache.TryDecodeLocalPreview(loaded) is not null);
        });
        Equal(false, cache.TryStore(validFrame, capture with { PreviewSha256 = null }));

        var collidingIdentityWithDifferentName = validFrame with
        {
            DroneDisplayName = "Meteor 75 Pro II",
            DroneProfileGeneration = validFrame.DroneProfileGeneration + 1,
        };
        Equal(false, cache.TryLoad(collidingIdentityWithDifferentName, out _));
        Equal(true, cache.TryLoad(validFrame, out _));

        var storedPath = Directory.GetFiles(cacheRoot, "profile-*.json", SearchOption.TopDirectoryOnly).Single();
        var currentEnvelope = File.ReadAllText(storedPath);
        Equal(true, currentEnvelope.Contains(
            $"\"Schema\":{DroneThumbnailCache.CurrentSchema}",
            StringComparison.Ordinal));
        File.WriteAllText(storedPath, currentEnvelope.Replace(
            $"\"Schema\":{DroneThumbnailCache.CurrentSchema}",
            "\"Schema\":1",
            StringComparison.Ordinal));
        Equal(false, cache.TryLoad(validFrame, out _));

        File.WriteAllText(storedPath, currentEnvelope.Replace(
            $"\"Schema\":{DroneThumbnailCache.CurrentSchema}",
            "\"Schema\":2",
            StringComparison.Ordinal));
        Equal(true, cache.TryLoad(validFrame, out var migrated));
        Equal(false, migrated!.HasLocalPreview);
        Equal(capture.Sha256, migrated.Sha256);

        var corruptPreviewHash = new string('0', 64);
        File.WriteAllText(storedPath, currentEnvelope.Replace(
            $"\"PreviewSha256\":\"{capture.PreviewSha256}\"",
            $"\"PreviewSha256\":\"{corruptPreviewHash}\"",
            StringComparison.Ordinal));
        Equal(true, cache.TryLoad(validFrame, out var corruptPreviewFallback));
        Equal(false, corruptPreviewFallback!.HasLocalPreview);
        Equal(capture.Sha256, corruptPreviewFallback.Sha256);
        Equal(true, cache.TryStore(validFrame, capture));

        var indexedFrames = Enumerable
            .Range(0, DroneThumbnailCache.MaximumEntries - 1)
            .Select(index => CreateDroneIdentityFrame(
                $"drone-v1-{index:x24}",
                $"Drone {index}"))
            .ToArray();
        foreach (var frame in indexedFrames)
        {
            Equal(true, cache.TryStore(frame, capture));
        }
        Equal(128, DroneThumbnailCache.MaximumEntries);
        Equal(32L * 1024 * 1024, DroneThumbnailCache.MaximumTotalBytes);
        Equal(DroneThumbnailCache.MaximumEntries,
            Directory.GetFiles(cacheRoot, "profile-*.json", SearchOption.TopDirectoryOnly).Length);

        var entryPaths = Directory.GetFiles(cacheRoot, "profile-*.json", SearchOption.TopDirectoryOnly);
        var oldestPath = entryPaths.Single(path => File.ReadAllText(path).Contains(
            $"\"DroneId\":\"{indexedFrames[0].DroneId}\"",
            StringComparison.Ordinal));
        var nextOldestPath = entryPaths.Single(path => File.ReadAllText(path).Contains(
            $"\"DroneId\":\"{indexedFrames[1].DroneId}\"",
            StringComparison.Ordinal));
        var oldTimestamp = DateTime.UtcNow.AddDays(-2);
        foreach (var path in entryPaths)
        {
            File.SetLastWriteTimeUtc(path, oldTimestamp.AddMinutes(2));
        }
        File.SetLastWriteTimeUtc(oldestPath, oldTimestamp);
        File.SetLastWriteTimeUtc(nextOldestPath, oldTimestamp.AddSeconds(1));
        Equal(true, cache.TryLoad(indexedFrames[0], out _));

        var overflowFrame = CreateDroneIdentityFrame(
            $"drone-v1-{DroneThumbnailCache.MaximumEntries:x24}",
            "Overflow Drone");
        Equal(true, cache.TryStore(overflowFrame, capture));
        Equal(DroneThumbnailCache.MaximumEntries,
            Directory.GetFiles(cacheRoot, "profile-*.json", SearchOption.TopDirectoryOnly).Length);
        Equal(true, cache.TryLoad(indexedFrames[0], out _));
        Equal(false, cache.TryLoad(indexedFrames[1], out _));
        Equal(true, Directory
            .GetFiles(cacheRoot, "profile-*.json", SearchOption.TopDirectoryOnly)
            .Select(path => new FileInfo(path).Length)
            .Sum() <= DroneThumbnailCache.MaximumTotalBytes);

        const int paddedEnvelopeBytes = 384 * 1024;
        var budgetRoot = Path.Combine(directory.Path, "budget-drone-profiles");
        Directory.CreateDirectory(budgetRoot);
        for (var index = 0; index < 90; index++)
        {
            var path = Path.Combine(budgetRoot, $"profile-{index:X64}.json");
            using (var stream = File.Create(path))
            {
                stream.SetLength(paddedEnvelopeBytes);
            }
            File.SetLastWriteTimeUtc(path, oldTimestamp.AddSeconds(index));
        }
        var budgetCache = new DroneThumbnailCache(budgetRoot);
        Equal(true, budgetCache.TryStore(validFrame, capture));
        var budgetFiles = Directory.GetFiles(
            budgetRoot,
            "profile-*.json",
            SearchOption.TopDirectoryOnly);
        Equal(true, budgetFiles.Length < 91);
        Equal(true, budgetFiles
            .Select(path => new FileInfo(path).Length)
            .Sum() <= DroneThumbnailCache.MaximumTotalBytes);
        VerifyHostileDroneCacheBounds(directory.Path, validFrame, capture);
    }

    static void DroneThumbnailCacheRecoversAndUpgrades()
    {
        DroneThumbnailCaptureResult? captured = null;
        RunOnSta(() => captured = DroneCardThumbnailFixture.Extract(CreateDroneCardFrame(squareCount: 1)));
        using var directory = new TemporaryDirectory();
        var frame = CreateDroneIdentityFrame("drone-v1-0123456789abcdef01234567", "Air 75 II Racing");
        VerifyCollidingIdentityImageIsReplaced(directory.Path, captured!);

        var legacyRoot = Path.Combine(directory.Path, "legacy-wire-only-drone-profiles");
        var legacyCache = new DroneThumbnailCache(legacyRoot);
        Equal(true, legacyCache.TryStore(frame, captured!));
        var legacyPath = Directory.GetFiles(legacyRoot, "profile-*.json").Single();
        File.WriteAllText(legacyPath, File.ReadAllText(legacyPath).Replace(
            $"\"Schema\":{DroneThumbnailCache.CurrentSchema}",
            "\"Schema\":2",
            StringComparison.Ordinal));
        Equal(true, legacyCache.TryLoad(frame, out var legacyWireOnly));
        Equal(false, legacyWireOnly!.HasLocalPreview);
        Equal(true, legacyCache.TryStore(frame, captured!));
        Equal(true, legacyCache.TryLoad(frame, out var upgraded));
        Equal(true, upgraded!.HasLocalPreview);

        VerifyRecoverableDroneCacheStorage(directory.Path, frame, captured!);
    }

    static void ParticipantDroneProfileUsesBoundedPayload()
    {
        RunOnSta(() =>
        {
            var capture = DroneCardThumbnailFixture.Extract(CreateDroneCardFrame(squareCount: 1));
            var participant = new ParticipantViewModel(
                "Pilot",
                isLocal: false,
                isHost: false,
                isReady: true,
                participantId: "CLIENT");
            participant.ApplyDroneProfile(
                "drone-v1-0123456789abcdef01234567",
                "Air 75 II Racing",
                1,
                capture.PngBytes,
                capture.Sha256);
            Equal(true, participant.HasDroneIdentity);
            Equal(true, participant.HasDroneImage);
            Equal(true, participant.HasPreviewImage);
            Equal(true, ReferenceEquals(participant.DroneImageSource, participant.PreviewImageSource));
            Equal("Air 75 II Racing", participant.DroneDisplayText);

            participant.ApplyDronePreview(capture.PreviewPngBytes, capture.PreviewSha256);
            Equal(true, participant.HasPreviewImage);
            Equal(false, ReferenceEquals(participant.DroneImageSource, participant.PreviewImageSource));
            Equal(DroneThumbnailExtractor.MaximumLocalPreviewDimension,
                ((System.Windows.Media.Imaging.BitmapSource)participant.PreviewImageSource!).PixelWidth);

            participant.ApplyDroneProfile(
                "drone-v1-0123456789abcdef01234567",
                "Air 75 II Racing",
                2,
                thumbnailPng: null,
                thumbnailSha256: null);
            Equal(true, participant.HasDroneIdentity);
            Equal(false, participant.HasDroneImage);
            Equal(false, participant.HasPreviewImage);
            participant.ClearDroneProfile();
            Equal(false, participant.HasDroneIdentity);
        });
    }

    static void RemoteActorDiagnosticsAreBounded()
    {
        var actors = new TelemetryActorSet(
            new TelemetryActorObservation(
                0x2A,
                TelemetryActorState.PlayerControlled | TelemetryActorState.PositionValid |
                TelemetryActorState.OrientationValid,
                new Vector3(100, -250, 350),
                new Vector3(10, -20, 30)),
            new TelemetryActorObservation(
                0x2B,
                TelemetryActorState.PlayerControlled,
                Vector3.Zero,
                Vector3.Zero));
        var lines = TelemetryWindow.FormatRemoteActorLines(actors);
        Equal(2, lines.Count);
        Equal("Token 0000002A  ·  XYZ 1.00 / -2.50 / 3.50 m  ·  P/Y/R 10.0° / -20.0° / 30.0°", lines[0]);
        Equal("Token 0000002B  ·  XYZ —  ·  P/Y/R —", lines[1]);
        Equal(0, TelemetryWindow.FormatRemoteActorLines(null).Count);
        Equal(true, lines.All(line => !line.Contains("0x", StringComparison.OrdinalIgnoreCase) &&
            !line.Contains("Player", StringComparison.OrdinalIgnoreCase) &&
            !line.Contains("Address", StringComparison.OrdinalIgnoreCase)));
    }

    private static TelemetryFrame CreateDroneIdentityFrame(string droneId, string displayName) => new(
        ProtocolVersion: TelemetryFrameCodec.CurrentProtocolVersion,
        Sequence: 1,
        State: TelemetryState.DroneIdentityKnown,
        SessionEpoch: 1,
        SpawnGeneration: 1,
        SourceTimestampMicroseconds: 1,
        PositionCentimeters: Vector3.Zero,
        VelocityCentimetersPerSecond: Vector3.Zero,
        MapId: null,
        DroneId: droneId,
        DroneDisplayName: displayName,
        DroneProfileGeneration: 1);

    private static DroneThumbnailFrame CreateDroneCardFrame(
        int squareCount,
        int droneWidth = 46,
        int droneHeight = 50,
        bool includeTopLeftLogo = false,
        bool drawDrone = true)
    {
        const int width = 1280;
        const int height = 720;
        const int stride = width * 4;
        var pixels = new byte[stride * height];
        FillRectangle(pixels, stride, 0, 0, width, height, 24, 24, 27);
        for (var index = 0; index < squareCount; index++)
        {
            var left = 160 + index * 260;
            const int top = 48;
            const int size = 96;
            FillRectangle(pixels, stride, left, top, size, size, 31, 34, 40);
            DrawBorder(pixels, stride, left, top, size, 2, 250, 250, 250);
            if (includeTopLeftLogo)
            {
                FillRectangle(pixels, stride, left + 8, top + 8, 9, 9, 238, 181, 35);
            }
            if (drawDrone)
            {
                var droneLeft = left + (size - droneWidth) / 2;
                var droneTop = top + (size - droneHeight) / 2;
                FillRectangle(
                    pixels,
                    stride,
                    droneLeft,
                    top + size / 2 - Math.Max(2, droneHeight / 10),
                    droneWidth,
                    Math.Max(4, droneHeight / 5),
                    176,
                    72,
                    220);
                FillRectangle(
                    pixels,
                    stride,
                    left + size / 2 - Math.Max(2, droneWidth / 10),
                    droneTop,
                    Math.Max(4, droneWidth / 5),
                    droneHeight,
                    74,
                    190,
                    224);
            }
        }
        return new(width, height, stride, pixels);
    }

    private static void DrawBorder(
        byte[] pixels,
        int stride,
        int left,
        int top,
        int size,
        int thickness,
        byte red,
        byte green,
        byte blue)
    {
        FillRectangle(pixels, stride, left, top, size, thickness, red, green, blue);
        FillRectangle(pixels, stride, left, top + size - thickness, size, thickness, red, green, blue);
        FillRectangle(pixels, stride, left, top, thickness, size, red, green, blue);
        FillRectangle(pixels, stride, left + size - thickness, top, thickness, size, red, green, blue);
    }

    private static void FillRectangle(
        byte[] pixels,
        int stride,
        int left,
        int top,
        int width,
        int height,
        byte red,
        byte green,
        byte blue)
    {
        for (var y = top; y < top + height; y++)
        {
            for (var x = left; x < left + width; x++)
            {
                var offset = y * stride + x * 4;
                pixels[offset] = blue;
                pixels[offset + 1] = green;
                pixels[offset + 2] = red;
                pixels[offset + 3] = 255;
            }
        }
    }
}
