using System.Runtime.InteropServices;

namespace AirPodsTray.Audio;

/// <summary>A paired Bluetooth audio device, grouped from its audio endpoints.</summary>
public sealed record BluetoothAudioDevice(string Name, IReadOnlyList<string> KsFilterIds, bool IsConnected);

/// <summary>
/// Connects / disconnects paired Bluetooth audio devices the same way the Windows Sound settings
/// "Connect" button does: by sending KSPROPERTY_ONESHOT_RECONNECT / _DISCONNECT to the Bluetooth
/// audio driver's kernel-streaming filter (the technique used by the open-source ToothTray project).
///
/// Path: audio endpoint (IMMDevice) -> IDeviceTopology -> connector -> the KS filter device it's
/// connected to -> IKsControl -> KsProperty(KSPROPSETID_BtAudio, RECONNECT/DISCONNECT).
///
/// Call from an STA thread (the WinForms UI thread is fine).
/// </summary>
public static class BluetoothAudioConnector
{
    public static IReadOnlyList<BluetoothAudioDevice> GetDevices()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        var groups = new Dictionary<string, (HashSet<string> Filters, bool Connected)>(StringComparer.OrdinalIgnoreCase);

        // Disconnected Bluetooth headphones show up as "unplugged" endpoints.
        var endpoints = enumerator.EnumAudioEndpoints(EDataFlow.Render, DeviceState.Active | DeviceState.Unplugged);
        uint count = endpoints.GetCount();
        for (uint i = 0; i < count; i++)
        {
            try
            {
                var endpoint = endpoints.Item(i);
                string? filterId = GetKsFilterId(endpoint);
                // Bluetooth audio filters are enumerated by BTHENUM (A2DP) or BTHHFENUM (hands-free).
                if (filterId is null || filterId.IndexOf("bth", StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                string name = GetName(endpoint) ?? filterId;
                bool active = endpoint.GetState() == DeviceState.Active;

                if (!groups.TryGetValue(name, out var g))
                    g = (new HashSet<string>(StringComparer.OrdinalIgnoreCase), false);
                g.Filters.Add(filterId);
                groups[name] = (g.Filters, g.Connected || active);
            }
            catch (COMException)
            {
                // Some endpoints (virtual devices etc.) have no topology; skip them.
            }
        }

        return groups
            .Select(kv => new BluetoothAudioDevice(kv.Key, kv.Value.Filters.ToList(), kv.Value.Connected))
            .OrderBy(d => d.Name)
            .ToList();
    }

    public static BluetoothAudioDevice? Find(string nameFragment) =>
        GetDevices().FirstOrDefault(d => d.Name.Contains(nameFragment, StringComparison.OrdinalIgnoreCase));

    /// <summary>Asks Windows to connect the device. Returns once the request is sent; connecting takes 1-3 s.</summary>
    public static void Connect(BluetoothAudioDevice device) => Send(device, KsConstants.KSPROPERTY_ONESHOT_RECONNECT);

    public static void Disconnect(BluetoothAudioDevice device) => Send(device, KsConstants.KSPROPERTY_ONESHOT_DISCONNECT);

    private static void Send(BluetoothAudioDevice device, uint propertyId)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        Exception? lastError = null;
        bool anySucceeded = false;

        foreach (string filterId in device.KsFilterIds)
        {
            try
            {
                var filterDevice = enumerator.GetDevice(filterId);
                Guid iid = KsConstants.IID_IKsControl;
                var ks = (IKsControl)filterDevice.Activate(ref iid, KsConstants.CLSCTX_ALL, IntPtr.Zero);

                var prop = new KsIdentifier
                {
                    Set = KsConstants.KSPROPSETID_BtAudio,
                    Id = propertyId,
                    Flags = KsConstants.KSPROPERTY_TYPE_GET,
                };
                int hr = ks.KsProperty(ref prop, (uint)Marshal.SizeOf<KsIdentifier>(), IntPtr.Zero, 0, out _);
                if (hr >= 0)
                    anySucceeded = true;
                else
                    lastError = Marshal.GetExceptionForHR(hr);
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        if (!anySucceeded)
            throw new InvalidOperationException($"Could not {(propertyId == KsConstants.KSPROPERTY_ONESHOT_RECONNECT ? "connect" : "disconnect")} \"{device.Name}\".", lastError);
    }

    private static string? GetKsFilterId(IMMDevice endpoint)
    {
        Guid iid = KsConstants.IID_IDeviceTopology;
        var topology = (IDeviceTopology)endpoint.Activate(ref iid, KsConstants.CLSCTX_ALL, IntPtr.Zero);
        if (topology.GetConnectorCount() == 0)
            return null;
        return topology.GetConnector(0).GetDeviceIdConnectedTo();
    }

    private static string? GetName(IMMDevice endpoint)
    {
        var store = endpoint.OpenPropertyStore(KsConstants.STGM_READ);
        foreach (var key in new[] { KsConstants.PKEY_DeviceInterface_FriendlyName, KsConstants.PKEY_Device_FriendlyName })
        {
            var k = key;
            store.GetValue(ref k, out var value);
            string? s = value.GetStringAndClear();
            if (!string.IsNullOrWhiteSpace(s))
                return s;
        }
        return null;
    }
}
