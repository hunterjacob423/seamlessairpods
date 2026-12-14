# Seamless AirPods

See your AirPods battery on Windows, and connect or disconnect them with one click.

## Install

1. **[Download the installer](https://github.com/hunterjacob423/seamlessairpods/releases/latest/download/SeamlessAirPods-Setup.exe)** and run it. You don't need anything else.
2. If Windows says "Windows protected your PC", choose **More info**, then **Run anyway**. This appears because the installer isn't code-signed.
3. Pair your AirPods with Windows if you haven't yet: Settings → Bluetooth & devices → Add device.

Works on 64-bit Windows 11 and Windows 10 (version 2004 or later) with Bluetooth. To update, run the newest installer. To remove it, use Settings → Apps → Installed apps.

This is an early version, and battery readings may be missing or wrong on some AirPods models. It is an independent project, not affiliated with Apple.

## What it does

- **left-click the tray icon** → a Windows 11-style flyout with battery rings for left, right and case, charging / in-ear state, whether the AirPods are connected to this PC, and a Connect / Disconnect button
- **right-click** → menu with the same info plus Connect, Disconnect, Toggle, Copy last raw packet, Exit
- toggles the connection with **Ctrl+Alt+A**
- starts quietly in the tray when you sign in, if the **Start with Windows** switch in the popup (or right-click menu) is on
- opens from a **Seamless AirPods** shortcut on the desktop or in Windows search; opening it again while it is running just shows the popup

Battery and in-ear status come from the AirPods' BLE advertisements, so they show up whenever the AirPods are nearby, even when they're connected to your iPhone.

## Build from source

Only needed if you want to change the code. Requires the .NET 8 SDK.

```powershell
dotnet run --project AirPodsTray
```

If your paired device's name doesn't contain "AirPods":

```powershell
dotnet run --project AirPodsTray -- --device "My Pods"
```

### Shortcuts for a source build

The installer does this for you. After building from source, this adds **Seamless AirPods** to the desktop and the Start menu (so it can be found in search):

```powershell
powershell -ExecutionPolicy Bypass -File tools\create-shortcuts.ps1
```

The shortcuts and the startup entry point at the exe's current location. If you move the folder, run the script again and turn **Start with Windows** back on.

### Releasing a new version

GitHub Actions builds and tests the installer on every push to `main`. Pushing a version tag also publishes it on the Releases page:

```powershell
git tag v0.2.0
git push origin v0.2.0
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
