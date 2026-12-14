using System.Runtime.InteropServices;

namespace AirPodsTray;

internal static class Program
{
    private const string DefaultDeviceFilter = "AirPods";

    /// <summary>
    /// Usage: AirPodsTray.exe [--device "name fragment"] [--background]
    /// Opening the app shows the battery popup; if it is already running, the running copy shows it.
    /// --device picks which paired Bluetooth audio device to connect/disconnect (default: "AirPods").
    /// --background starts in the tray without the popup (used when Windows starts the app).
    /// --autostart on|off turns "Start with Windows" on or off and exits (also in the popup and menu).
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        string deviceFilter = GetOption(args, "--device") ?? DefaultDeviceFilter;
        bool background = args.Any(a => a.Equals("--background", StringComparison.OrdinalIgnoreCase));

        switch (GetOption(args, "--autostart")?.ToLowerInvariant())
        {
            case "on": AutoStart.Enable(AutoStartArguments(deviceFilter)); return;
            case "off": AutoStart.Disable(); return;
        }

        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "AirPodsTray.ShowFlyout");
        using var mutex = new Mutex(initiallyOwned: true, "AirPodsTray.SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            if (!background)
            {
                AllowSetForegroundWindow(-1 /* ASFW_ANY */); // let the running copy bring its popup to the front
                showSignal.Set();
            }
            return;
        }

        ApplicationConfiguration.Initialize();
        // Install the WinForms sync context up front so background events (BLE) can be marshalled to the UI thread.
        var ui = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);

        using var app = new TrayApp(deviceFilter);
        ThreadPool.RegisterWaitForSingleObject(showSignal, (_, _) => ui.Post(_ => app.ShowFlyout(), null),
            null, Timeout.Infinite, executeOnlyOnce: false);
        if (!background)
            ui.Post(_ => app.ShowFlyout(), null);

        Application.Run(app);
    }

    /// <summary>Arguments for the startup entry: quiet start, keeping a custom --device choice.</summary>
    internal static string AutoStartArguments(string deviceFilter) =>
        deviceFilter == DefaultDeviceFilter ? "--background" : $"--background --device \"{deviceFilter}\"";

    private static string? GetOption(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
