using AirPodsTray.Audio;
using AirPodsTray.Ble;

namespace AirPodsTray;

/// <summary>
/// Tray icon for the AirPods. Left-click opens the battery flyout, right-click opens the menu,
/// and Ctrl+Alt+A toggles the connection to this PC.
/// </summary>
internal sealed class TrayApp : ApplicationContext
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PendingTimeout = TimeSpan.FromSeconds(8);

    private readonly string _deviceFilter;
    private readonly SynchronizationContext _ui;
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _modelItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _batteryItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _earItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _deviceItem = new() { Enabled = false };
    private readonly ToolStripMenuItem _connectItem;
    private readonly ToolStripMenuItem _disconnectItem;
    private readonly ToolStripMenuItem _autoStartItem = new("Start with Windows");
    private readonly AirPodsWatcher _watcher = new();
    private readonly GlobalHotKey _hotKey;
    private readonly BatteryFlyout _flyout = new();
    private readonly System.Windows.Forms.Timer _staleTimer = new() { Interval = 5000 };
    private readonly System.Windows.Forms.Timer _deviceTimer = new() { Interval = 1000 };

    private AirPodsStatus? _last;
    private BluetoothAudioDevice? _device;
    private bool? _pendingConnected;   // the state we asked Windows for and are waiting on
    private DateTime _pendingUntil;

    public TrayApp(string deviceFilter)
    {
        _deviceFilter = deviceFilter;
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Must be created on the UI thread.");

        _connectItem = new ToolStripMenuItem("Connect to this PC", null, (_, _) => Connect());
        _disconnectItem = new ToolStripMenuItem("Disconnect from this PC", null, (_, _) => Disconnect());

        _hotKey = new GlobalHotKey(GlobalHotKey.MOD_CONTROL | GlobalHotKey.MOD_ALT, Keys.A);
        _hotKey.Pressed += Toggle;
        var toggleItem = new ToolStripMenuItem(
            _hotKey.IsRegistered ? "Toggle\tCtrl+Alt+A" : "Toggle (hotkey unavailable)", null, (_, _) => Toggle());

        _menu.Items.AddRange(new ToolStripItem[]
        {
            _modelItem, _batteryItem, _earItem,
            new ToolStripSeparator(),
            _deviceItem, _connectItem, _disconnectItem, toggleItem,
            new ToolStripSeparator(),
            _autoStartItem,
            new ToolStripMenuItem("Copy last raw packet", null, (_, _) => CopyRaw()),
            new ToolStripMenuItem("Exit", null, (_, _) => ExitThread()),
        });
        _menu.Opening += (_, _) =>
        {
            RefreshDevice();
            _autoStartItem.Checked = AutoStart.IsEnabled(); // may have been changed in Task Manager
        };
        _autoStartItem.Click += (_, _) => ToggleAutoStart();

        _icon = new NotifyIcon
        {
            Icon = AppIcon.LoadSmall(),
            ContextMenuStrip = _menu,
            Visible = true,
            Text = "AirPods: searching…",
        };
        _icon.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleFlyout(); };

        _flyout.ToggleRequested += Toggle;
        _flyout.AutoStartToggleRequested += ToggleAutoStart;
        _flyout.VisibleChanged += (_, _) => UpdateDeviceTimer();

        _watcher.StatusUpdated += s => _ui.Post(_ => OnStatus(s), null);
        _watcher.Error += msg => _ui.Post(_ => ShowBalloon(msg, ToolTipIcon.Warning), null);
        _watcher.Start();

        _staleTimer.Tick += (_, _) =>
        {
            _watcher.Start(); // no-op while scanning; retries if Bluetooth was off or not ready at sign-in
            UpdateStatus();
        };
        _staleTimer.Start();
        _deviceTimer.Tick += (_, _) => RefreshDevice();

        RefreshDevice();
        UpdateStatus();
    }

    // ---------- Flyout ----------

    private void ToggleFlyout()
    {
        if (_flyout.Visible)
        {
            _flyout.HideFlyout();
            return;
        }
        // Clicking the tray icon while the flyout is open deactivates (closes) it first; don't reopen it.
        if (DateTime.Now - _flyout.LastHidden < TimeSpan.FromMilliseconds(300))
            return;

        RefreshDevice();
        _flyout.SetAutoStart(AutoStart.IsEnabled());
        _flyout.ShowNearTray(Cursor.Position);
    }

    /// <summary>Opens the popup in the corner by the clock (used when the app is opened from a shortcut).</summary>
    public void ShowFlyout()
    {
        RefreshDevice();
        _flyout.SetAutoStart(AutoStart.IsEnabled());
        var screen = Screen.PrimaryScreen!.Bounds;
        _flyout.ShowNearTray(new Point(screen.Right - 1, screen.Bottom - 1));
    }

    private void UpdateDeviceTimer() =>
        _deviceTimer.Enabled = _flyout.Visible || _pendingConnected is not null;

    // ---------- State ----------

    private void OnStatus(AirPodsStatus status)
    {
        _last = status;
        UpdateStatus();
    }

    private bool IsStale => _last is null || DateTimeOffset.Now - _last.Timestamp > StaleAfter;

    /// <summary>Re-reads whether the AirPods are connected to this PC and updates the UI.</summary>
    private void RefreshDevice()
    {
        _device = FindDevice(reportErrors: false);

        if (_pendingConnected is bool wanted && (_device?.IsConnected == wanted || DateTime.Now > _pendingUntil))
            _pendingConnected = null;

        UpdateDeviceTimer();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        _flyout.SetState(_last, IsStale, _device, busy: _pendingConnected is not null);

        // Context menu: connection.
        if (_device is null)
        {
            _deviceItem.Text = $"No paired device matching \"{_deviceFilter}\"";
            _connectItem.Enabled = _disconnectItem.Enabled = false;
        }
        else
        {
            _deviceItem.Text = $"{_device.Name}: {(_device.IsConnected ? "connected to PC" : "not connected")}";
            _connectItem.Enabled = !_device.IsConnected;
            _disconnectItem.Enabled = _device.IsConnected;
        }

        // Context menu + tooltip: battery.
        var s = _last;
        string connection = _device?.IsConnected == true ? "Connected" : "Not connected";
        if (s is null || IsStale)
        {
            _modelItem.Text = "No AirPods nearby (open the case)";
            _batteryItem.Text = "Battery: –";
            _earItem.Text = "In ear: –";
            _icon.Text = $"AirPods: not detected · {connection}";
            return;
        }

        string battery = $"L {Fmt(s.LeftBattery, s.LeftCharging)} · R {Fmt(s.RightBattery, s.RightCharging)} · Case {Fmt(s.CaseBattery, s.CaseCharging)}";
        _modelItem.Text = $"{s.Model}  ({s.Rssi} dBm)";
        _batteryItem.Text = battery;
        _earItem.Text = $"In ear: L {(s.LeftInEar ? "yes" : "no")} · R {(s.RightInEar ? "yes" : "no")} · Lid {(s.LidOpen ? "open" : "closed")}";

        string tip = $"{s.Model} · {connection}\n{battery}";
        _icon.Text = tip.Length > 127 ? tip[..127] : tip; // NotifyIcon tooltip limit
    }

    private static string Fmt(int? pct, bool charging) =>
        pct is null ? "?" : $"{pct}%{(charging ? "⚡" : "")}";

    private BluetoothAudioDevice? FindDevice(bool reportErrors)
    {
        try
        {
            return BluetoothAudioConnector.Find(_deviceFilter);
        }
        catch (Exception ex)
        {
            if (reportErrors)
                ShowBalloon($"Could not list audio devices: {ex.Message}", ToolTipIcon.Error);
            return null;
        }
    }

    // ---------- Actions ----------

    private void Toggle()
    {
        RefreshDevice();
        if (_pendingConnected is not null)
            return; // a connect/disconnect is already in progress
        if (_device is null)
        {
            ShowBalloon($"No paired Bluetooth audio device matching \"{_deviceFilter}\". Pair your AirPods with Windows first.", ToolTipIcon.Warning);
            return;
        }
        if (_device.IsConnected) Disconnect(_device); else Connect(_device);
    }

    private void Connect(BluetoothAudioDevice? device = null) => Request(device, connect: true);

    private void Disconnect(BluetoothAudioDevice? device = null) => Request(device, connect: false);

    private void Request(BluetoothAudioDevice? device, bool connect)
    {
        device ??= FindDevice(reportErrors: true);
        if (device is null) return;
        try
        {
            if (connect) BluetoothAudioConnector.Connect(device);
            else BluetoothAudioConnector.Disconnect(device);

            // Windows takes a moment; poll until the endpoint state flips (or we give up).
            _pendingConnected = connect;
            _pendingUntil = DateTime.Now + PendingTimeout;
            UpdateDeviceTimer();
            UpdateStatus();

            if (!_flyout.Visible)
                ShowBalloon(connect ? $"Connecting {device.Name}…" : $"Disconnected {device.Name}", ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            ShowBalloon($"{ex.Message} {ex.InnerException?.Message}", ToolTipIcon.Error);
        }
    }

    private void ToggleAutoStart()
    {
        try
        {
            if (AutoStart.IsEnabled()) AutoStart.Disable();
            else AutoStart.Enable(Program.AutoStartArguments(_deviceFilter));
        }
        catch (Exception ex)
        {
            ShowBalloon($"Could not change the startup setting: {ex.Message}", ToolTipIcon.Error);
        }
        _flyout.SetAutoStart(AutoStart.IsEnabled());
    }

    private void CopyRaw()
    {
        if (_last is null)
        {
            ShowBalloon("No packet received yet.", ToolTipIcon.Info);
            return;
        }
        Clipboard.SetText($"{_last.Timestamp:O} rssi={_last.Rssi} 4C00{_last.RawHex}");
    }

    private void ShowBalloon(string text, ToolTipIcon icon) =>
        _icon.ShowBalloonTip(3000, "AirPods Tray", text, icon);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _staleTimer.Dispose();
            _deviceTimer.Dispose();
            _watcher.Dispose();
            _hotKey.Dispose();
            _flyout.Dispose();
            _icon.Visible = false;
            _icon.Dispose();
            _menu.Dispose();
        }
        base.Dispose(disposing);
    }
}
