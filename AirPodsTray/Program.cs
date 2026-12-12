namespace AirPodsTray;

internal static class Program
{
    /// <summary>
    /// Usage: AirPodsTray.exe [--device "name fragment"] [--flyout]
    /// The device name fragment picks which paired Bluetooth audio device the
    /// connect/disconnect commands act on (default: "AirPods").
    /// --flyout opens the battery flyout at startup.
    /// --autostart on|off turns "Start with Windows" on or off and exits (also in the tray menu).
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        string deviceFilter = GetOption(args, "--device") ?? DefaultDeviceFilter;

        switch (GetOption(args, "--autostart")?.ToLowerInvariant())
        {
            case "on": AutoStart.Enable(AutoStartArguments(deviceFilter)); return;
            case "off": AutoStart.Disable(); return;
        }

        using var mutex = new Mutex(initiallyOwned: true, "AirPodsTray.SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
            return;

        ApplicationConfiguration.Initialize();
        // Install the WinForms sync context up front so background events (BLE) can be marshalled to the UI thread.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        bool showFlyout = args.Any(a => a.Equals("--flyout", StringComparison.OrdinalIgnoreCase));
        Application.Run(new TrayApp(deviceFilter, showFlyout));
    }

    private const string DefaultDeviceFilter = "AirPods";

    /// <summary>Keeps a custom --device choice when Windows starts the app.</summary>
    internal static string AutoStartArguments(string deviceFilter) =>
        deviceFilter == DefaultDeviceFilter ? "" : $"--device \"{deviceFilter}\"";

    private static string? GetOption(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
