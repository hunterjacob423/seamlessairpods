using Microsoft.Win32;

namespace AirPodsTray;

/// <summary>
/// "Start with Windows" for the current user, via the HKCU Run key (no admin rights needed).
/// The entry also appears in Task Manager and Settings under Startup apps.
/// </summary>
internal static class AutoStart
{
    private const string ValueName = "SeamlessAirPods";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    // Where Windows records that the user switched a startup app off in Task Manager / Settings.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    /// <summary>True if Windows will launch this copy of the app at sign-in.</summary>
    public static bool IsEnabled()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey);
        if (run?.GetValue(ValueName) is not string command
            || !command.StartsWith($"\"{ExePath}\"", StringComparison.OrdinalIgnoreCase))
            return false;

        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
        // An odd first byte means the user disabled the entry.
        bool disabledByUser = approved?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) != 0;
        return !disabledByUser;
    }

    /// <param name="arguments">Command-line arguments to start the app with, or an empty string.</param>
    public static void Enable(string arguments)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        run.SetValue(ValueName, $"\"{ExePath}\" {arguments}".TrimEnd());
        ClearApprovedState();
    }

    public static void Disable()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        run?.DeleteValue(ValueName, throwOnMissingValue: false);
        ClearApprovedState();
    }

    private static string ExePath =>
        Environment.ProcessPath ?? throw new InvalidOperationException("Could not determine the app's location.");

    private static void ClearApprovedState()
    {
        using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
