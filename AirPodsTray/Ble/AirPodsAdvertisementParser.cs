namespace AirPodsTray.Ble;

/// <summary>
/// Decodes Apple's "proximity pairing" (type 0x07) manufacturer data that AirPods broadcast.
///
/// Layout of the payload that follows the 2-byte company id (0x004C), as reverse-engineered by
/// community projects such as OpenPods and AirPodsDesktop:
///
///   [0]    0x07          message type (proximity pairing)
///   [1]    length        normally 0x19 (25)
///   [2]    0x01          prefix
///   [3..4] model id      big-endian, e.g. 0x2014 = AirPods Pro 2
///   [5]    status        bit 0x20 = which bud is broadcasting, 0x02/0x08 = in-ear flags
///   [6]    battery       two nibbles (left/right, order depends on bit 0x20 of status)
///   [7]    charge|case   high nibble = charging flags, low nibble = case battery
///   [8]    lid           lid state / open counter
///   [9..]  encrypted     not decoded here
///
/// Battery nibbles are 0-10 (x10 %), 15 = unknown. These offsets are unofficial: if values look
/// wrong on your hardware, use "Copy last raw packet" in the tray menu and compare.
/// </summary>
public static class AirPodsAdvertisementParser
{
    public const ushort AppleCompanyId = 0x004C;
    private const byte ProximityPairingType = 0x07;

    private static readonly Dictionary<ushort, string> Models = new()
    {
        [0x2002] = "AirPods (1st gen)",
        [0x200F] = "AirPods (2nd gen)",
        [0x2013] = "AirPods (3rd gen)",
        [0x2019] = "AirPods 4",
        [0x201B] = "AirPods 4 (ANC)",
        [0x200E] = "AirPods Pro",
        [0x2014] = "AirPods Pro 2",
        [0x2024] = "AirPods Pro 2 (USB-C)",
        [0x200A] = "AirPods Max",
        [0x201F] = "AirPods Max (USB-C)",
    };

    public static AirPodsStatus? TryParse(ReadOnlySpan<byte> d, short rssi, DateTimeOffset timestamp)
    {
        if (d.Length < 9 || d[0] != ProximityPairingType)
            return null;

        // Other Apple accessories (Beats etc.) use the same message; we keep them, the model just shows as unknown.
        ushort modelId = (ushort)((d[3] << 8) | d[4]);
        byte status = d[5];
        byte battery = d[6];
        byte chargeCase = d[7];
        byte lid = d[8];

        // When bit 0x20 is clear the nibble order is flipped (the other bud is the one broadcasting).
        bool flipped = (status & 0x20) == 0;

        int leftNibble = flipped ? battery >> 4 : battery & 0x0F;
        int rightNibble = flipped ? battery & 0x0F : battery >> 4;
        int caseNibble = chargeCase & 0x0F;
        int chargeFlags = chargeCase >> 4;

        bool leftCharging = (chargeFlags & (flipped ? 0b010 : 0b001)) != 0;
        bool rightCharging = (chargeFlags & (flipped ? 0b001 : 0b010)) != 0;
        bool caseCharging = (chargeFlags & 0b100) != 0;

        // 0x02 = broadcasting bud in ear, 0x08 = other bud in ear.
        bool broadcasterInEar = (status & 0x02) != 0;
        bool otherInEar = (status & 0x08) != 0;
        bool leftInEar = flipped ? otherInEar : broadcasterInEar;
        bool rightInEar = flipped ? broadcasterInEar : otherInEar;

        // Unverified across models: bit 3 of the lid byte clear = lid open.
        bool lidOpen = (lid & 0x08) == 0;

        return new AirPodsStatus(
            Model: Models.TryGetValue(modelId, out var name) ? name : $"Unknown Apple device (0x{modelId:X4})",
            ModelId: modelId,
            LeftBattery: ToPercent(leftNibble),
            RightBattery: ToPercent(rightNibble),
            CaseBattery: ToPercent(caseNibble),
            LeftCharging: leftCharging,
            RightCharging: rightCharging,
            CaseCharging: caseCharging,
            LeftInEar: leftInEar,
            RightInEar: rightInEar,
            LidOpen: lidOpen,
            Rssi: rssi,
            Timestamp: timestamp,
            RawHex: Convert.ToHexString(d));
    }

    private static int? ToPercent(int nibble) => nibble is >= 0 and <= 10 ? nibble * 10 : null;
}
