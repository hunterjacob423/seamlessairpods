using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using AirPodsTray.Audio;
using AirPodsTray.Ble;
using Microsoft.Win32;

namespace AirPodsTray;

/// <summary>
/// Windows 11-style flyout that pops up above the tray icon: battery rings for left, right and
/// case, connection status, and a connect/disconnect button. Everything is owner-drawn so it
/// scales cleanly with DPI and follows the taskbar's light/dark theme.
/// </summary>
internal sealed class BatteryFlyout : Form
{
    // Layout in 96-DPI units.
    private const int LogicalWidth = 320;
    private const int LogicalHeight = 294;
    private const int Pad = 16;
    private const int RingDiameter = 64;
    private const int RingStroke = 6;
    private const int RingTop = 70;
    private const int ButtonTop = 188;
    private const int ButtonHeight = 32;
    private const int TipTop = 225;
    private const int TipHeight = 18;
    private const int SwitchRowTop = 250;
    private const int SwitchRowHeight = 32;

    private AirPodsStatus? _status;
    private bool _stale = true;
    private BluetoothAudioDevice? _device;
    private bool _busy;

    private bool _autoStart;

    private enum Target { None, Button, AutoStart }
    private Target _hover, _press;
    private Point _anchor;
    private float _scale = 1f;
    private FlyoutTheme _theme = FlyoutTheme.Current();
    private Fonts? _fonts;

    /// <summary>Raised when the user clicks Connect / Disconnect.</summary>
    public event Action? ToggleRequested;

    /// <summary>Raised when the user clicks the "Start with Windows" switch.</summary>
    public event Action? AutoStartToggleRequested;

    /// <summary>When the flyout last closed; used to ignore the tray click that closed it.</summary>
    public DateTime LastHidden { get; private set; }

    public BatteryFlyout()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        KeyPreview = true;
        Text = "AirPods";
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW: no Alt+Tab entry
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2; // DWMWCP_ROUND (Windows 11; ignored on Windows 10)
        DwmSetWindowAttribute(Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref round, sizeof(int));
    }

    public void SetState(AirPodsStatus? status, bool stale, BluetoothAudioDevice? device, bool busy)
    {
        _status = status;
        _stale = stale;
        _device = device;
        _busy = busy;
        if (Visible)
            Invalidate();
    }

    public void SetAutoStart(bool enabled)
    {
        _autoStart = enabled;
        if (Visible)
            Invalidate();
    }

    /// <summary>Shows the flyout next to the taskbar, as close as possible to the given screen point.</summary>
    public void ShowNearTray(Point anchor)
    {
        _anchor = anchor;
        _theme = FlyoutTheme.Current();
        BackColor = _theme.Background;

        SetScale(GetDpiForPoint(anchor) / 96f);
        Bounds = ComputeBounds(Screen.FromPoint(anchor), anchor);

        Show();
        Activate();
    }

    private Rectangle ComputeBounds(Screen screen, Point cursor)
    {
        Rectangle wa = screen.WorkingArea, b = screen.Bounds;
        int w = S(LogicalWidth), h = S(LogicalHeight), m = S(12);
        int x, y;

        if (wa.Bottom < b.Bottom)      { y = wa.Bottom - h - m; x = Math.Clamp(cursor.X - w / 2, wa.Left + m, wa.Right - w - m); } // taskbar bottom
        else if (wa.Top > b.Top)       { y = wa.Top + m;        x = Math.Clamp(cursor.X - w / 2, wa.Left + m, wa.Right - w - m); } // top
        else if (wa.Left > b.Left)     { x = wa.Left + m;       y = Math.Clamp(cursor.Y - h / 2, wa.Top + m, wa.Bottom - h - m); } // left
        else if (wa.Right < b.Right)   { x = wa.Right - w - m;  y = Math.Clamp(cursor.Y - h / 2, wa.Top + m, wa.Bottom - h - m); } // right
        else                           { x = wa.Right - w - m;  y = wa.Bottom - h - m; }                                           // auto-hide

        return new Rectangle(x, y, w, h);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        SetScale(e.DeviceDpiNew / 96f);
        Bounds = ComputeBounds(Screen.FromPoint(_anchor), _anchor);
        Invalidate();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        HideFlyout();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape)
            HideFlyout();
    }

    public void HideFlyout()
    {
        if (!Visible) return;
        Hide();
        LastHidden = DateTime.Now;
        _hover = _press = Target.None;
    }

    // ---------- Painting ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var f = _fonts ??= new Fonts(_scale);
        var t = _theme;
        bool live = _status is not null && !_stale;

        // Header: model + connection pill.
        string title = live ? _status!.Model : "AirPods";
        var (statusText, dotColor) = ConnectionLabel();
        Size pillText = TextRenderer.MeasureText(g, statusText, f.Small, Size.Empty, TextFormatFlags.NoPadding);
        int dot = S(8);
        int pillRight = S(LogicalWidth - Pad);
        int pillTextX = pillRight - pillText.Width;
        int headerMid = S(Pad + 10);
        using (var b = new SolidBrush(dotColor))
            g.FillEllipse(b, pillTextX - S(6) - dot, headerMid - dot / 2, dot, dot);
        TextRenderer.DrawText(g, statusText, f.Small, new Point(pillTextX, headerMid - pillText.Height / 2), t.SubText, TextFormatFlags.NoPadding);

        var titleRect = new Rectangle(S(Pad), S(Pad), pillTextX - S(Pad) - S(20), S(22));
        TextRenderer.DrawText(g, title, f.Title, titleRect, t.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        string subtitle = live ? $"Nearby · signal {_status!.Rssi} dBm" : "Not detected nearby. Open the case to see battery.";
        TextRenderer.DrawText(g, subtitle, f.Small, new Rectangle(S(Pad), S(Pad + 24), S(LogicalWidth - 2 * Pad), S(18)), t.SubText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        // Battery rings.
        var s = live ? _status : null;
        DrawGauge(g, f, LogicalWidth / 6, "Left", s?.LeftBattery, s?.LeftCharging == true,
            s is null ? "" : s.LeftCharging ? "Charging" : s.LeftInEar ? "In ear" : "");
        DrawGauge(g, f, LogicalWidth / 2, "Right", s?.RightBattery, s?.RightCharging == true,
            s is null ? "" : s.RightCharging ? "Charging" : s.RightInEar ? "In ear" : "");
        DrawGauge(g, f, LogicalWidth * 5 / 6, "Case", s?.CaseBattery, s?.CaseCharging == true,
            s?.CaseCharging == true ? "Charging" : "");

        // Button.
        var btn = ButtonRect();
        bool enabled = !_busy;
        Color fill = !enabled ? t.ButtonBg : _press == Target.Button ? t.ButtonPressed : _hover == Target.Button ? t.ButtonHover : t.ButtonBg;
        using (var path = RoundedRect(btn, S(6)))
        using (var b = new SolidBrush(fill))
        using (var p = new Pen(t.ButtonBorder, Math.Max(1f, _scale)))
        {
            g.FillPath(b, path);
            g.DrawPath(p, path);
        }
        TextRenderer.DrawText(g, ButtonLabel(), f.Body, btn, enabled ? t.Text : t.SubText,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        if (_device is { IsConnected: false })
            TextRenderer.DrawText(g, "Tip: close the AirPods case before you connect.", f.Small,
                new Rectangle(S(Pad), S(TipTop), S(LogicalWidth - 2 * Pad), S(TipHeight)), t.SubText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        DrawAutoStartSwitch(g, f);
    }

    private void DrawAutoStartSwitch(Graphics g, Fonts f)
    {
        var t = _theme;
        var row = SwitchRowRect();
        TextRenderer.DrawText(g, "Start with Windows", f.Body, row, t.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        int w = S(40), h = S(20);
        var track = new Rectangle(row.Right - w, row.Top + (row.Height - h) / 2, w, h);
        using (var path = RoundedRect(track, h / 2))
        {
            using var fill = new SolidBrush(_autoStart ? t.Good : _hover == Target.AutoStart ? t.ButtonHover : t.ButtonBg);
            using var border = new Pen(_autoStart ? t.Good : t.Off, Math.Max(1f, _scale));
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        int knob = S(12), margin = S(4);
        int knobX = _autoStart ? track.Right - margin - knob : track.Left + margin;
        using var knobBrush = new SolidBrush(_autoStart ? t.Background : t.Off);
        g.FillEllipse(knobBrush, knobX, track.Top + (h - knob) / 2, knob, knob);

        string state = _autoStart ? "On" : "Off";
        var stateRect = new Rectangle(row.Left, row.Top, row.Width - w - S(10), row.Height);
        TextRenderer.DrawText(g, state, f.Small, stateRect, t.SubText,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void DrawGauge(Graphics g, Fonts f, int centerX, string label, int? percent, bool charging, string detail)
    {
        var t = _theme;
        float stroke = RingStroke * _scale;
        float d = RingDiameter * _scale;
        float cx = centerX * _scale;
        var ring = new RectangleF(cx - d / 2 + stroke / 2, S(RingTop) + stroke / 2, d - stroke, d - stroke);

        using (var track = new Pen(t.Track, stroke))
            g.DrawEllipse(track, ring);

        if (percent is int pct && pct > 0)
        {
            Color c = charging || pct > 20 ? t.Good : t.Low;
            using var arc = new Pen(c, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arc, ring, -90, 360f * pct / 100f);
        }

        var ringBox = Rectangle.Round(new RectangleF(cx - d / 2, S(RingTop), d, d));
        TextRenderer.DrawText(g, percent is int p ? $"{p}%" : "–", f.Value, ringBox, t.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        int colW = S(LogicalWidth / 3);
        int colX = (int)cx - colW / 2;
        int labelTop = S(RingTop + RingDiameter + 6);
        TextRenderer.DrawText(g, label, f.Body, new Rectangle(colX, labelTop, colW, S(18)), t.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (detail.Length > 0)
            TextRenderer.DrawText(g, detail, f.Small, new Rectangle(colX, labelTop + S(18), colW, S(16)), t.SubText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private (string Text, Color Dot) ConnectionLabel()
    {
        if (_device is null) return ("Not paired", _theme.Off);
        if (_busy) return (_device.IsConnected ? "Disconnecting…" : "Connecting…", _theme.Pending);
        return _device.IsConnected ? ("Connected", _theme.Good) : ("Not connected", _theme.Off);
    }

    private string ButtonLabel()
    {
        if (_device is null) return "Pair in Bluetooth settings";
        if (_busy) return "Working…";
        return _device.IsConnected ? "Disconnect from this PC" : "Connect to this PC";
    }

    // ---------- Mouse interaction ----------

    private Rectangle SwitchRowRect() => new(S(Pad), S(SwitchRowTop), S(LogicalWidth - 2 * Pad), S(SwitchRowHeight));

    private Target HitTest(Point p) =>
        ButtonRect().Contains(p) && !_busy ? Target.Button
        : SwitchRowRect().Contains(p) ? Target.AutoStart
        : Target.None;

    private Rectangle ButtonRect() => new(S(Pad), S(ButtonTop), S(LogicalWidth - 2 * Pad), S(ButtonHeight));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var over = HitTest(e.Location);
        if (over != _hover)
        {
            _hover = over;
            Cursor = over != Target.None ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != Target.None || _press != Target.None)
        {
            _hover = _press = Target.None;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _press = HitTest(e.Location);
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var clicked = e.Button == MouseButtons.Left && _press == HitTest(e.Location) ? _press : Target.None;
        _press = Target.None;
        Invalidate();

        if (clicked == Target.None)
            return;
        if (clicked == Target.AutoStart)
            AutoStartToggleRequested?.Invoke();
        else if (_device is null)
        {
            Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true });
            HideFlyout();
        }
        else
        {
            ToggleRequested?.Invoke();
        }
    }

    // ---------- Helpers ----------

    private int S(int logical) => (int)Math.Round(logical * _scale);

    private void SetScale(float scale)
    {
        if (Math.Abs(scale - _scale) < 0.001f && _fonts is not null) return;
        _scale = scale;
        _fonts?.Dispose();
        _fonts = new Fonts(scale);
    }

    private static GraphicsPath RoundedRect(Rectangle r, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static uint GetDpiForPoint(Point p)
    {
        try
        {
            IntPtr monitor = MonitorFromPoint(new NativePoint { X = p.X, Y = p.Y }, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (GetDpiForMonitor(monitor, 0 /* MDT_EFFECTIVE_DPI */, out uint dpiX, out _) == 0)
                return dpiX;
        }
        catch (DllNotFoundException) { }
        return 96;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _fonts?.Dispose();
        base.Dispose(disposing);
    }

    private sealed class Fonts : IDisposable
    {
        public readonly Font Title, Value, Body, Small;

        public Fonts(float scale)
        {
            Title = new Font("Segoe UI Semibold", 15f * scale, GraphicsUnit.Pixel);
            Value = new Font("Segoe UI Semibold", 14f * scale, GraphicsUnit.Pixel);
            Body = new Font("Segoe UI", 13f * scale, GraphicsUnit.Pixel);
            Small = new Font("Segoe UI", 12f * scale, GraphicsUnit.Pixel);
        }

        public void Dispose()
        {
            Title.Dispose(); Value.Dispose(); Body.Dispose(); Small.Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint pt, uint flags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int dpiType, out uint dpiX, out uint dpiY);
}

/// <summary>Colors matching the Windows 11 flyouts, picked from the taskbar's light/dark setting.</summary>
internal sealed record FlyoutTheme(
    Color Background, Color Text, Color SubText, Color Track, Color Good, Color Low, Color Pending, Color Off,
    Color ButtonBg, Color ButtonHover, Color ButtonPressed, Color ButtonBorder)
{
    public static FlyoutTheme Current()
    {
        bool light = Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0) is int v && v == 1;
        return light ? Light : Dark;
    }

    private static readonly FlyoutTheme Dark = new(
        Background: Color.FromArgb(0x2B, 0x2B, 0x2B),
        Text: Color.White,
        SubText: Color.FromArgb(0xA6, 0xA6, 0xA6),
        Track: Color.FromArgb(0x40, 0x40, 0x40),
        Good: Color.FromArgb(0x6C, 0xCB, 0x5F),
        Low: Color.FromArgb(0xFF, 0x99, 0xA4),
        Pending: Color.FromArgb(0xFC, 0xE1, 0x00),
        Off: Color.FromArgb(0x8A, 0x8A, 0x8A),
        ButtonBg: Color.FromArgb(0x37, 0x37, 0x37),
        ButtonHover: Color.FromArgb(0x42, 0x42, 0x42),
        ButtonPressed: Color.FromArgb(0x30, 0x30, 0x30),
        ButtonBorder: Color.FromArgb(0x48, 0x48, 0x48));

    private static readonly FlyoutTheme Light = new(
        Background: Color.FromArgb(0xF9, 0xF9, 0xF9),
        Text: Color.FromArgb(0x1A, 0x1A, 0x1A),
        SubText: Color.FromArgb(0x61, 0x61, 0x61),
        Track: Color.FromArgb(0xE3, 0xE3, 0xE3),
        Good: Color.FromArgb(0x0F, 0x7B, 0x0F),
        Low: Color.FromArgb(0xC4, 0x2B, 0x1C),
        Pending: Color.FromArgb(0x9D, 0x5D, 0x00),
        Off: Color.FromArgb(0x8A, 0x8A, 0x8A),
        ButtonBg: Color.White,
        ButtonHover: Color.FromArgb(0xF5, 0xF5, 0xF5),
        ButtonPressed: Color.FromArgb(0xEB, 0xEB, 0xEB),
        ButtonBorder: Color.FromArgb(0xD6, 0xD6, 0xD6));
}
