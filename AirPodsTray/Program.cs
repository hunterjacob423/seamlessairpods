namespace AirPodsTray;

internal static class Program
{
    /// <summary>
    /// Usage: AirPodsTray.exe [--device "name fragment"] [--flyout]
    /// The device name fragment picks which paired Bluetooth audio device the
    /// connect/disconnect commands act on (default: "AirPods").
    /// --flyout opens the battery flyout at startup.
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, "AirPodsTray.SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
            return;

        string deviceFilter = "AirPods";
        int i = Array.FindIndex(args, a => a.Equals("--device", StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i + 1 < args.Length)
            deviceFilter = args[i + 1];

        ApplicationConfiguration.Initialize();
        // Install the WinForms sync context up front so background events (BLE) can be marshalled to the UI thread.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        bool showFlyout = args.Any(a => a.Equals("--flyout", StringComparison.OrdinalIgnoreCase));
        Application.Run(new TrayApp(deviceFilter, showFlyout));
    }
}
