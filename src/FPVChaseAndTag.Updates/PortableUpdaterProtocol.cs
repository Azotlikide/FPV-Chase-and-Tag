namespace FPVChaseAndTag.Updates;

/// <summary>Stable process contract shared by the application and the portable updater.</summary>
public static class PortableUpdaterProtocol
{
    public const string ApplyCommand = "--apply-portable-update";
    public const string ReadyMessage = "FPVCT_UPDATER_READY_V1";
    public const int ArgumentCount = 7;
}
