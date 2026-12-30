using FPVChaseAndTag.App.Services;

partial class Program
{
    private static void VerifyCollidingIdentityImageIsReplaced(
        string directoryPath,
        DroneThumbnailCaptureResult priorCapture)
    {
        DroneThumbnailCaptureResult? meteorCapture = null;
        RunOnSta(() => meteorCapture = DroneCardThumbnailFixture.Extract(CreateDroneCardFrame(
            squareCount: 1,
            droneWidth: 64,
            droneHeight: 42)));

        var collisionRoot = Path.Combine(directoryPath, "colliding-identity-drone-profiles");
        var collisionCache = new DroneThumbnailCache(collisionRoot);
        var priorModel = CreateDroneIdentityFrame(
            "drone-v1-999999999999999999999999",
            "Air 75 II Racing");
        Equal(true, collisionCache.TryStore(priorModel, priorCapture));
        var selectedModel = priorModel with
        {
            DroneDisplayName = "Meteor 75 Pro II",
            DroneProfileGeneration = priorModel.DroneProfileGeneration + 1,
        };
        Equal(false, collisionCache.TryLoad(selectedModel, out _));
        Equal(true, collisionCache.TryStore(selectedModel, meteorCapture!));
        Equal(false, collisionCache.TryLoad(priorModel, out _));
        Equal(true, collisionCache.TryLoad(selectedModel, out var correctedCacheEntry));
        Equal("Meteor 75 Pro II", correctedCacheEntry!.DisplayName);
        Equal(meteorCapture!.Sha256, correctedCacheEntry!.Sha256);
    }
}
