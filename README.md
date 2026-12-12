# AirPods Tray (milestone 1)

A Windows tray app that:

- **left-click the tray icon** → a Windows 11-style flyout with battery rings for left, right and case, charging / in-ear state, whether the AirPods are connected to this PC, and a Connect / Disconnect button
- **right-click** → menu with the same info plus Connect, Disconnect, Toggle, Copy last raw packet, Exit
- toggles the connection with **Ctrl+Alt+A**
- starts automatically when you sign in, if **Start with Windows** is ticked in the right-click menu (or run `AirPodsTray.exe --autostart on`). The entry points at the exe's current location, so turn it on again if you move the app.

Battery and in-ear status come from the AirPods' BLE advertisements, so they show up whenever the AirPods are nearby, even when they're connected to your iPhone.

## Requirements

- Windows 10 2004+ / Windows 11 with Bluetooth LE
- .NET 8 SDK
- AirPods already paired with Windows (Settings → Bluetooth & devices → Add device)

## Build & run

```powershell
dotnet run --project AirPodsTray
```

If your paired device's name doesn't contain "AirPods":

```powershell
dotnet run --project AirPodsTray -- --device "My Pods"
```

## How it works

| Piece | File | Approach |
|---|---|---|
| Status | `Ble/AirPodsWatcher.cs`, `Ble/AirPodsAdvertisementParser.cs` | `BluetoothLEAdvertisementWatcher`, Apple manufacturer data (`0x004C`), proximity-pairing message `0x07` |
| Connect / disconnect | `Audio/BluetoothAudioConnector.cs`, `Audio/CoreAudioInterop.cs` | Audio endpoint → `IDeviceTopology` → Bluetooth KS filter → `IKsControl` with `KSPROPERTY_ONESHOT_RECONNECT` / `_DISCONNECT` (same as the Sound settings "Connect" button) |
| Hotkey | `GlobalHotKey.cs` | `RegisterHotKey` on a message-only window |
| Tray icon + menu | `TrayApp.cs` | WinForms `NotifyIcon` |
| App / tray icon | `Assets/app.ico`, `tools/make-icon.ps1` | Drawn by script with System.Drawing (16–256 px); rerun the script after changing it |
| Flyout | `BatteryFlyout.cs` | Owner-drawn borderless form; DPI-aware, follows the taskbar light/dark theme, rounded corners via DWM |

## Known limitations

- **Which AirPods?** The advertisement's identifying part is encrypted, so the app shows the *strongest* AirPods in range (≥ −75 dBm). Someone else's AirPods close by can show up instead.
- **Byte offsets are unofficial.** They follow the community reverse-engineering. If a value looks wrong, use *Copy last raw packet* and compare against the comments in `AirPodsAdvertisementParser.cs`. In-ear and lid bits are the least certain.
- Taking the AirPods back from an iPhone/Mac still happens on that device (Control Center, or the companion pieces in later milestones).

## Next milestones

1. Auto-connect when PC audio starts and the AirPods are in ear (WASAPI session monitoring)
2. Local HTTP endpoint so an iPhone Shortcut can say "release" before Set Playback Destination
3. macOS menu-bar companion (IOBluetooth) for Mac ⇄ PC handoff
