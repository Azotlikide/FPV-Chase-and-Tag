using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using FPVChaseAndTag.Networking.Security;
using Valve.Sockets;
using Address = Valve.Sockets.Address;

namespace FPVChaseAndTag.Networking.Transport;

internal static class NativeDiagnosticClassifier
{
    public static string Classify(DebugType type, string message)
    {
        var category = message.Contains("bind", StringComparison.OrdinalIgnoreCase) ? "bind" :
            message.Contains("certificate", StringComparison.OrdinalIgnoreCase) ? "certificate" :
            message.Contains("identity", StringComparison.OrdinalIgnoreCase) ? "identity" :
            message.Contains("connect", StringComparison.OrdinalIgnoreCase) ? "connection" :
            "other";
        return $"{type.ToString().ToLowerInvariant()}-{category}";
    }

    public static string ClassifyEnd(string message) =>
        message.Contains("certificate", StringComparison.OrdinalIgnoreCase) ? "certificate-rejected" :
        message.Contains("identity", StringComparison.OrdinalIgnoreCase) ? "identity-rejected" :
        message.Contains("timeout", StringComparison.OrdinalIgnoreCase) ? "connection-timeout" :
        message.Contains("route", StringComparison.OrdinalIgnoreCase) ? "route-failed" :
        "connection-failed";
}
