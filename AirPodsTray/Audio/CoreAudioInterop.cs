using System.Runtime.InteropServices;

namespace AirPodsTray.Audio;

// Minimal COM interop for the Windows Core Audio + Kernel Streaming APIs we need.
// Method order matters (it is the vtable order); trailing methods we don't call are omitted.

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorComObject { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    IMMDeviceCollection EnumAudioEndpoints(EDataFlow dataFlow, DeviceState stateMask);
    IMMDevice GetDefaultAudioEndpoint(EDataFlow dataFlow, int role);
    IMMDevice GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    uint GetCount();
    IMMDevice Item(uint index);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object Activate(ref Guid iid, uint clsCtx, IntPtr activationParams);
    IPropertyStore OpenPropertyStore(uint stgmAccess);
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetId();
    DeviceState GetState();
}

[ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore
{
    uint GetCount();
    PropertyKey GetAt(uint index);
    void GetValue(ref PropertyKey key, out PropVariant value);
}

[ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDeviceTopology
{
    uint GetConnectorCount();
    IConnector GetConnector(uint index);
}

[ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IConnector
{
    int GetConnectorType();
    EDataFlow GetDataFlow();
    void ConnectTo(IConnector other);
    void Disconnect();
    [return: MarshalAs(UnmanagedType.Bool)]
    bool IsConnected();
    IConnector GetConnectedTo();
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetConnectorIdConnectedTo();
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetDeviceIdConnectedTo();
}

[ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IKsControl
{
    [PreserveSig]
    int KsProperty(ref KsIdentifier property, uint propertyLength, IntPtr propertyData, uint dataLength, out uint bytesReturned);
}

internal enum EDataFlow { Render = 0, Capture = 1, All = 2 }

[Flags]
internal enum DeviceState : uint
{
    Active = 0x1,
    Disabled = 0x2,
    NotPresent = 0x4,
    Unplugged = 0x8,
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid FormatId;
    public uint PropertyId;
    public PropertyKey(Guid formatId, uint propertyId) { FormatId = formatId; PropertyId = propertyId; }
}

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant
{
    public ushort VarType;
    private ushort _reserved1, _reserved2, _reserved3;
    public IntPtr Pointer;
    private IntPtr _pointer2;

    private const ushort VT_LPWSTR = 31;

    public string? GetStringAndClear()
    {
        string? s = VarType == VT_LPWSTR ? Marshal.PtrToStringUni(Pointer) : null;
        PropVariantClear(ref this);
        return s;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant pvar);
}

[StructLayout(LayoutKind.Sequential)]
internal struct KsIdentifier
{
    public Guid Set;
    public uint Id;
    public uint Flags;
}

internal static class KsConstants
{
    /// <summary>KSPROPSETID_BtAudio from bthhfpddi.h / ksmedia.h.</summary>
    public static readonly Guid KSPROPSETID_BtAudio = new("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
    public const uint KSPROPERTY_ONESHOT_RECONNECT = 0;
    public const uint KSPROPERTY_ONESHOT_DISCONNECT = 1;
    public const uint KSPROPERTY_TYPE_GET = 0x1;

    public const uint CLSCTX_ALL = 0x17;
    public const uint STGM_READ = 0;

    public static readonly Guid IID_IDeviceTopology = typeof(IDeviceTopology).GUID;
    public static readonly Guid IID_IKsControl = typeof(IKsControl).GUID;

    /// <summary>PKEY_Device_FriendlyName, e.g. "Headphones (Alex's AirPods Pro)".</summary>
    public static readonly PropertyKey PKEY_Device_FriendlyName = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
    /// <summary>PKEY_DeviceInterface_FriendlyName, e.g. "Alex's AirPods Pro".</summary>
    public static readonly PropertyKey PKEY_DeviceInterface_FriendlyName = new(new Guid("026e516e-b814-414b-83cd-856d6fef4822"), 2);
}
