using System.Reflection;

namespace FPVChaseAndTag.Networking.Transport;

public enum ConnectionPath
{
    DirectLocal,
    DirectLan,
    DirectInternet,
    Relay,
    Failed,
}

public sealed record TransportCapabilities(
    string BindingVersion,
    bool AuthenticatedDirectIp,
    bool NativeIce,
    bool CustomSignalingBinding,
    bool SelfHostableSignalingService,
    bool Relay)
{
    public bool AssistedInternetReady =>
        NativeIce && CustomSignalingBinding && SelfHostableSignalingService;

    public string InternetDiagnosticCode => (NativeIce, CustomSignalingBinding, SelfHostableSignalingService) switch
    {
        (false, _, _) => "gns-native-ice-disabled",
        (true, false, _) => "gns-custom-signaling-binding-missing",
        (true, true, false) => "signaling-service-missing",
        _ => "ready",
    };
}

/// <summary>
/// Capabilities of the exact GameNetworkingSockets.Net package locked by this
/// repository. Keep this deliberately conservative: UI and invitations must
/// never claim an Internet or relay path merely because similarly named APIs
/// exist in a different native build.
/// </summary>
public static class GnsTransportCapabilities
{
    public static TransportCapabilities Current { get; } = new(
        BindingVersion: "0.3.1",
        AuthenticatedDirectIp: true,
        NativeIce: ReadBooleanAssemblyMetadata("FPVCT.GnsNativeIce"),
        CustomSignalingBinding: true,
        SelfHostableSignalingService: true,
        Relay: false);

    public static ConnectionPath ClassifyEstablishedPath(
        bool isLan,
        bool isRelayed,
        bool isLoopback = false)
    {
        if (isRelayed && !Current.Relay)
        {
            return ConnectionPath.Failed;
        }

        return isLoopback
            ? ConnectionPath.DirectLocal
            : isRelayed
            ? ConnectionPath.Relay
            : isLan ? ConnectionPath.DirectLan : ConnectionPath.DirectInternet;
    }

    private static bool ReadBooleanAssemblyMetadata(string key)
    {
        var value = typeof(GnsTransportCapabilities).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(attribute => string.Equals(attribute.Key, key, StringComparison.Ordinal))
            ?.Value;
        return string.Equals(value, bool.TrueString, StringComparison.OrdinalIgnoreCase);
    }
}
