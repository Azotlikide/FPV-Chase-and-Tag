using FPVChaseAndTag.App.Services;
using FPVChaseAndTag.App.ViewModels;
using FPVChaseAndTag.Integration;
using FPVChaseAndTag.Networking.Protocol;
using FPVChaseAndTag.Telemetry;
using FPVChaseAndTag.Tests.Fixtures;
using System.IO;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Media.Imaging;

partial class Program
{
    static void SelectedDronePublishesToEveryNewRoom()
    {
        RunOnSta(() =>
        {
            using var viewModel = new MainViewModel(persistSettings: false, enableNetwork: false);
            viewModel.SetConnectedSessionForPreview();
            var emptyControl = GetCurrentRoomControl(viewModel);
            Equal<DroneProfileUpdateMessage?>(null, ReadRoomProfile(emptyControl, -1, out _));
            var unknown = viewModel.Participants.Single(participant => participant.IsLocal);
            Equal(false, unknown.HasDroneIdentity);
            Equal(false, unknown.HasDroneImage);
            Equal(LocalizationService.Get("DroneProfileWaiting"), unknown.DroneDisplayText);
            viewModel.SetConnectionFailureForPreview("connection-failed");

            var frame = CreateDroneIdentityFrame(
                "drone-v1-0123456789abcdef01234567",
                "Air 75 II Racing");
            var artwork = DroneThumbnailExtractor.TryNormalizeJpeg(SavedDroneThumbnailFixture.Create())
                ?? throw new InvalidOperationException("The saved drone fixture did not produce artwork.");
            Equal(true, viewModel.ApplyDroneProfileForPreview(
                frame, artwork.PngBytes, artwork.Sha256, artwork.PreviewPngBytes, artwork.PreviewSha256));
            Equal(true, viewModel.Participants.Single(participant => participant.IsLocal).HasDroneImage);

            viewModel.SetConnectedSessionForPreview();
            var firstRoom = GetCurrentRoomControl(viewModel);
            AssertInitialRoomProfile(firstRoom, frame, artwork);

            viewModel.SetConnectionFailureForPreview("connection-failed", wasConnected: true);
            viewModel.SetConnectedSessionForPreview();
            var nextRoom = GetCurrentRoomControl(viewModel);
            Equal(false, ReferenceEquals(firstRoom, nextRoom));
            AssertInitialRoomProfile(nextRoom, frame, artwork);
        });
    }

    private static void AssertInitialRoomProfile(
        PrivateMatchSessionControl control,
        TelemetryFrame frame,
        DroneThumbnailCaptureResult artwork)
    {
        var profile = ReadRoomProfile(control, -1, out var revision)
            ?? throw new InvalidOperationException("The room did not receive the previously selected drone.");
        Equal(PrivateMatchOptions.HostParticipantId, profile.ParticipantId);
        Equal(frame.DroneId, profile.DroneId);
        Equal(frame.DroneDisplayName, profile.DisplayName);
        Equal(1u, profile.ProfileGeneration);
        Equal(artwork.Sha256, profile.ThumbnailSha256);
        Equal(true, artwork.PngBytes.AsSpan().SequenceEqual(profile.ThumbnailPng));
        Equal<DroneProfileUpdateMessage?>(null, ReadRoomProfile(control, revision, out var unchangedRevision));
        Equal(revision, unchangedRevision);
    }

    private static PrivateMatchSessionControl GetCurrentRoomControl(MainViewModel viewModel) =>
        typeof(MainViewModel).GetField("_sessionControl", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.GetValue(viewModel) as PrivateMatchSessionControl
            ?? throw new InvalidOperationException("The app did not initialize a room control.");

    private static DroneProfileUpdateMessage? ReadRoomProfile(
        PrivateMatchSessionControl control,
        long priorRevision,
        out long revision)
    {
        var read = typeof(PrivateMatchSessionControl).GetMethod(
            "TryGetLocalDroneProfileUpdate", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("The room control does not provide a wire profile.");
        object?[] arguments = [priorRevision, "11111111111111111111111111111111", PrivateMatchOptions.HostParticipantId, 0L, null];
        var available = read.Invoke(control, arguments) is true;
        revision = (long)arguments[3]!;
        return available ? (DroneProfileUpdateMessage)arguments[4]! : null;
    }

    static void SavedDroneSelectionHasPriorityOverFreshIpc()
    {
        var clock = new AppManualClock();
        var source = new LocalDroneProfileSource(clock, processId: 0);
        var first = CreateDroneIdentityFrame("drone-v1-0123456789abcdef01234567", "Air 75 II Racing") with
        {
            SessionEpoch = 1,
            Sequence = uint.MaxValue,
        };
        Equal<LocalDroneObservation?>(null, source.Observe(null, () => first));
        Equal<LocalDroneObservation?>(null, source.Observe(null, () => first));
        var second = first with { Sequence = 0 };
        var fallback = source.Observe(null, () => second);
        Equal(first.DroneId, fallback?.DroneId);
        Equal(true, fallback?.AllowsNameOnlyImageReuse);
        Equal<byte[]?>(null, fallback?.ThumbnailJpeg);
        var replacementEpoch = first with { SessionEpoch = 2, Sequence = 6 };
        Equal<LocalDroneObservation?>(null, source.Observe(null, () => replacementEpoch));
        Equal<LocalDroneObservation?>(null, source.Observe(null, () => replacementEpoch with { Sequence = 5 }));
        Equal(first.DroneId, source.Observe(null, () => replacementEpoch with { Sequence = 7 })?.DroneId);
        clock.Advance(TimeSpan.FromMilliseconds(1001));
        Equal<LocalDroneObservation?>(null, source.Observe(null, () => replacementEpoch with { Sequence = 7 }));

        byte[] savedJpeg = [1, 2, 3];
        var saved = new UncrashedSelectedDroneObservation(
            "drone-v1-89abcdef0123456789abcdef", "Air 65 II Champion", savedJpeg);
        var candidate = source.Observe(saved, UnexpectedTelemetryRead);
        Equal(saved.DroneId, candidate?.DroneId);
        Equal(true, ReferenceEquals(savedJpeg, candidate?.ThumbnailJpeg));
        Equal(false, candidate?.AllowsNameOnlyImageReuse);
        Equal<LocalDroneObservation?>(null, source.Observe(null, UnexpectedTelemetryRead));
        Equal(saved.DroneId, source.Observe(saved with { ThumbnailJpeg = null }, UnexpectedTelemetryRead)?.DroneId);

        static TelemetryFrame? UnexpectedTelemetryRead() =>
            throw new InvalidOperationException("A confirmed saved selection must not poll the legacy IPC profile.");
    }

    static void SavedDroneCacheUsesExactAndUnambiguousNames()
    {
        var root = Path.Combine(Path.GetTempPath(), $"fpv-saved-drone-{Guid.NewGuid():N}");
        try
        {
            var oldId = "drone-v1-0123456789abcdef01234567";
            var selectedId = "drone-v1-89abcdef0123456789abcdef";
            var conflictingId = "drone-v1-00abcdef0123456789abcdef";
            var cache = new DroneThumbnailCache(root);
            var jpeg = RunOnStaWithResult(() =>
            {
                var bitmap = BitmapSource.Create(
                    80, 64, 96, 96, PixelFormats.Bgr24, null, new byte[80 * 64 * 3], 80 * 3);
                var encoder = new JpegBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                return stream.ToArray();
            });
            var capture = Task.Run(() => DroneThumbnailExtractor.TryNormalizeJpeg(jpeg)).GetAwaiter().GetResult();
            Equal(true, capture is { Succeeded: true, HasLocalPreview: true });
            Equal<DroneThumbnailCaptureResult?>(null, DroneThumbnailExtractor.TryNormalizeJpeg(jpeg[..^1]));
            var malformed = jpeg.ToArray();
            var startOfFrame = Enumerable.Range(1, malformed.Length - 7)
                .First(index => malformed[index - 1] == 0xff && malformed[index] == 0xc0);
            Equal(true, startOfFrame > 0);
            malformed[startOfFrame + 6] = 0x7f;
            Equal<DroneThumbnailCaptureResult?>(null, DroneThumbnailExtractor.TryNormalizeJpeg(malformed));

            Equal(true, cache.TryStore(oldId, "Air 75 II Racing", capture!));
            Equal<DroneThumbnailCacheEntry?>(null, cache.LoadImageForCurrentDrone(
                selectedId, "AIR 75  II RACING", allowsNameOnlyImageReuse: false));
            var records = Directory.EnumerateFiles(root).Select(path => JsonNode.Parse(File.ReadAllText(path))!).ToArray();
            Equal(2, records.Length);
            var nameOnly = records.Single(record => record["DroneId"]!.GetValue<string>() == selectedId);
            Equal(DroneThumbnailCache.CurrentSchema, nameOnly["Schema"]!.GetValue<int>());
            Equal<JsonNode?>(null, nameOnly["ImageBase64"]);
            Equal(false, cache.TryLoad(selectedId, "AIR 75  II RACING", out _));
            Equal(oldId, cache.LoadImageForCurrentDrone(
                selectedId, "AIR 75  II RACING", allowsNameOnlyImageReuse: true)?.DroneId);

            cache.RememberIdentity(conflictingId, "Air 75 II Racing");
            Equal<DroneThumbnailCacheEntry?>(null, cache.LoadImageForCurrentDrone(
                selectedId, "AIR 75  II RACING", allowsNameOnlyImageReuse: true));
            Equal(true, cache.TryStore(selectedId, "AIR 75  II RACING", capture!));
            cache.RememberIdentity(selectedId, "AIR 75  II RACING");
            Equal(true, cache.TryLoad(selectedId, "AIR 75  II RACING", out var exact));
            Equal(capture!.Sha256, exact?.Sha256);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static T RunOnStaWithResult<T>(Func<T> action)
    {
        T result = default!;
        RunOnSta(() => result = action());
        return result;
    }
}
