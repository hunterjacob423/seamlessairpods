using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth.Advertisement;

namespace AirPodsTray.Ble;

/// <summary>
/// Listens for AirPods proximity-pairing advertisements and reports the strongest nearby one.
///
/// Note: AirPods advertise from a rotating random address and the identifying part of the packet is
/// encrypted, so we can't tell *your* AirPods from someone else's without the device's keys. We use
/// signal strength as a proxy: the strongest nearby AirPods are assumed to be yours.
/// </summary>
public sealed class AirPodsWatcher : IDisposable
{
    private readonly BluetoothLEAdvertisementWatcher _watcher;
    private AirPodsStatus? _best;
    private readonly object _gate = new();

    /// <summary>Ignore anything weaker than this (dBm). Roughly "same room".</summary>
    public short MinRssi { get; set; } = -75;

    public event Action<AirPodsStatus>? StatusUpdated;
    public event Action<string>? Error;

    public AirPodsWatcher()
    {
        // Passive scanning is enough: everything we decode is in the advertisement itself.
        _watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
        _watcher.Received += OnReceived;
        _watcher.Stopped += (_, e) =>
        {
            if (e.Error != Windows.Devices.Bluetooth.BluetoothError.Success)
                OnFailure($"Bluetooth scan stopped: {e.Error}");
        };
    }

    /// <summary>Starts scanning if it isn't already. Safe to call repeatedly to recover from failures.</summary>
    public void Start()
    {
        if (_watcher.Status is BluetoothLEAdvertisementWatcherStatus.Started or BluetoothLEAdvertisementWatcherStatus.Stopping)
            return;
        try { _watcher.Start(); }
        catch (Exception ex) { OnFailure($"Could not start Bluetooth scan: {ex.Message}"); }
    }

    // Bluetooth is often not ready for the first seconds after sign-in, so stay quiet until
    // several attempts in a row have failed, then report it once.
    private const int FailuresBeforeReport = 4;
    private int _failures;

    private void OnFailure(string message)
    {
        if (Interlocked.Increment(ref _failures) == FailuresBeforeReport)
            Error?.Invoke(message);
    }

    public void Stop() => _watcher.Stop();

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        Interlocked.Exchange(ref _failures, 0); // scanning works
        if (args.RawSignalStrengthInDBm < MinRssi)
            return;

        foreach (var md in args.Advertisement.GetManufacturerDataByCompanyId(AirPodsAdvertisementParser.AppleCompanyId))
        {
            byte[] data = md.Data.ToArray();
            var status = AirPodsAdvertisementParser.TryParse(data, args.RawSignalStrengthInDBm, args.Timestamp);
            if (status is null)
                continue;

            lock (_gate)
            {
                // Keep the strongest signal; let a weaker one replace it only once the old reading is stale.
                bool replace = _best is null
                    || status.Rssi >= _best.Rssi - 5
                    || status.Timestamp - _best.Timestamp > TimeSpan.FromSeconds(3);
                if (!replace)
                    continue;
                _best = status;
            }
            StatusUpdated?.Invoke(status);
        }
    }

    public void Dispose()
    {
        _watcher.Received -= OnReceived;
        try { _watcher.Stop(); } catch { /* already stopped */ }
    }
}
