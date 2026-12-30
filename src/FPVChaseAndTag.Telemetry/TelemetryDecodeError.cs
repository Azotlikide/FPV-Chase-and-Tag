namespace FPVChaseAndTag.Telemetry;

public enum TelemetryDecodeError
{
    None = 0,
    WrongLength,
    WrongMagic,
    UnsupportedProtocol,
    InvalidDeclaredSize,
    SequenceMismatch,
    ChecksumMismatch,
    InvalidMapLength,
    InvalidMapEncoding,
    InvalidState,
    NonZeroReservedData,
    NonFiniteNumber,
    ImplausiblePosition,
    ImplausibleVelocity,
    ImplausibleOrientation,
    InvalidDroneIdentity,
    InvalidRemoteActor,
}
