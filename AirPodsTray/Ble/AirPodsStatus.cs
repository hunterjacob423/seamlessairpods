namespace AirPodsTray.Ble;

/// <summary>Snapshot decoded from one AirPods "proximity pairing" BLE advertisement.</summary>
public sealed record AirPodsStatus(
    string Model,
    ushort ModelId,
    int? LeftBattery,   // percent, null = unknown
    int? RightBattery,
    int? CaseBattery,
    bool LeftCharging,
    bool RightCharging,
    bool CaseCharging,
    bool LeftInEar,
    bool RightInEar,
    bool LidOpen,
    short Rssi,
    DateTimeOffset Timestamp,
    string RawHex)
{
    public bool AnyInEar => LeftInEar || RightInEar;
}
