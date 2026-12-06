namespace AirPodsTray;

/// <summary>Loads the embedded app icon at the size Windows wants (picks the best frame from the .ico).</summary>
internal static class AppIcon
{
    public static Icon Load(Size size)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico")
            ?? throw new InvalidOperationException("Embedded resource app.ico is missing.");
        return new Icon(stream, size);
    }

    /// <summary>Tray icons use the small-icon size (16 px at 100 %, 24 px at 150 %, ...).</summary>
    public static Icon LoadSmall() => Load(SystemInformation.SmallIconSize);
}
