using System.Diagnostics;
using System.IO;

namespace FPVChaseAndTag.App.Services;

internal static class NetworkRuntime
{
    // Microsoft publishes this stable x64 permalink. Never use room data or configuration here.
    internal const string DownloadUrl = "https://aka.ms/vc14/vc_redist.x64.exe";

    internal static bool IsPresent() => HasRuntimeFiles(Environment.SystemDirectory, File.Exists);

    // The network libraries import the system CRT. WPF's private vcruntime140_cor3.dll
    // is a different filename. Do not load a DLL or search a writable directory to probe it.
    internal static bool HasRuntimeFiles(string systemDirectory, Func<string, bool> exists) =>
        Path.IsPathFullyQualified(systemDirectory) &&
        exists(Path.Combine(systemDirectory, "MSVCP140.dll")) &&
        exists(Path.Combine(systemDirectory, "VCRUNTIME140.dll")) &&
        exists(Path.Combine(systemDirectory, "VCRUNTIME140_1.dll"));

    internal static bool OpenDownload()
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(DownloadUrl) { UseShellExecute = true });
            return true;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or
                                           InvalidOperationException or NotSupportedException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
