using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FPVChaseAndTag.Updates;

public static class InstallerAuthenticodeVerifier
{
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
    private const uint WtdRevokeWholeChain = 1;
    private const uint WtdRevocationCheckChainExcludeRoot = 0x00000080;
    private const uint WtdSaferFlag = 0x00000100;

    public static bool IsTrusted(string? filePath)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(filePath);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        return File.Exists(fullPath) && IsTrustedWindows(fullPath);
    }

    public static bool IsTrusted(string? filePath, string? expectedSignerCertificateSha256)
    {
        if (!TryNormalizeCertificateSha256(expectedSignerCertificateSha256, out var expectedHash) ||
            !IsTrusted(filePath))
        {
            return false;
        }

        try
        {
#pragma warning disable SYSLIB0057 // No X509CertificateLoader API extracts the embedded Authenticode signer from a PE file. WinVerifyTrust validates it first.
            using var signer = X509Certificate.CreateFromSignedFile(Path.GetFullPath(filePath!));
#pragma warning restore SYSLIB0057
            var actualHash = SHA256.HashData(signer.GetRawCertData());
            return CryptographicOperations.FixedTimeEquals(actualHash, Convert.FromHexString(expectedHash));
        }
        catch (Exception exception) when (exception is CryptographicException or
                                           ArgumentException or
                                           NotSupportedException or
                                           PathTooLongException)
        {
            return false;
        }
    }

    public static bool TryNormalizeCertificateSha256(string? value, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var candidate = value.Trim();
        if (candidate.Length != 64 || !candidate.All(Uri.IsHexDigit))
        {
            return false;
        }

        normalized = candidate.ToUpperInvariant();
        return true;
    }

    internal static (uint RevocationChecks, uint ProviderFlags) GetWinTrustPolicyForTest() =>
        (WtdRevokeWholeChain, WtdRevocationCheckChainExcludeRoot | WtdSaferFlag);

    [SupportedOSPlatform("windows")]
    private static bool IsTrustedWindows(string fullPath)
    {
        var actionPointer = IntPtr.Zero;
        var filePathPointer = IntPtr.Zero;
        var fileInfoPointer = IntPtr.Zero;
        var trustDataPointer = IntPtr.Zero;
        try
        {
            actionPointer = Marshal.AllocHGlobal(Marshal.SizeOf<Guid>());
            Marshal.StructureToPtr(GenericVerifyV2, actionPointer, fDeleteOld: false);
            filePathPointer = Marshal.StringToCoTaskMemUni(fullPath);

            var fileInfo = new WinTrustFileInfo
            {
                StructSize = checked((uint)Marshal.SizeOf<WinTrustFileInfo>()),
                FilePath = filePathPointer,
            };
            fileInfoPointer = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
            Marshal.StructureToPtr(fileInfo, fileInfoPointer, fDeleteOld: false);

            var trustData = new WinTrustData
            {
                StructSize = checked((uint)Marshal.SizeOf<WinTrustData>()),
                UiChoice = 2, // WTD_UI_NONE
                RevocationChecks = WtdRevokeWholeChain,
                UnionChoice = 1, // WTD_CHOICE_FILE
                FileInfo = fileInfoPointer,
                StateAction = 1, // WTD_STATEACTION_VERIFY
                ProviderFlags = WtdRevocationCheckChainExcludeRoot | WtdSaferFlag,
                UiContext = 0, // WTD_UICONTEXT_EXECUTE
            };
            trustDataPointer = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustData>());
            Marshal.StructureToPtr(trustData, trustDataPointer, fDeleteOld: false);

            var status = WinVerifyTrust(new IntPtr(-1), actionPointer, trustDataPointer);

            trustData = Marshal.PtrToStructure<WinTrustData>(trustDataPointer);
            trustData.StateAction = 2; // WTD_STATEACTION_CLOSE
            Marshal.StructureToPtr(trustData, trustDataPointer, fDeleteOld: true);
            _ = WinVerifyTrust(new IntPtr(-1), actionPointer, trustDataPointer);
            return status == 0;
        }
        catch (Exception exception) when (exception is SEHException or TypeLoadException)
        {
            return false;
        }
        finally
        {
            if (trustDataPointer != IntPtr.Zero) Marshal.FreeHGlobal(trustDataPointer);
            if (fileInfoPointer != IntPtr.Zero) Marshal.FreeHGlobal(fileInfoPointer);
            if (filePathPointer != IntPtr.Zero) Marshal.FreeCoTaskMem(filePathPointer);
            if (actionPointer != IntPtr.Zero) Marshal.FreeHGlobal(actionPointer);
        }
    }

    [DllImport("wintrust.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int WinVerifyTrust(IntPtr windowHandle, IntPtr actionId, IntPtr trustData);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustFileInfo
    {
        public uint StructSize;
        public IntPtr FilePath;
        public IntPtr FileHandle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint StructSize;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr FileInfo;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }
}
