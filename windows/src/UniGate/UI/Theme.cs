using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;

namespace UniGate.UI;

public static class Theme
{
    public static readonly Color Bg = Hex(0x0A0D13);
    public static readonly Color TitleBg = Hex(0x0D1119);
    public static readonly Color Card = Hex(0x11151E);
    public static readonly Color Border = Hex(0x1C2230);
    public static readonly Color Row = Hex(0x0E1219);
    public static readonly Color RowOn = Hex(0x141A25);
    public static readonly Color Track = Hex(0x1A2030);
    public static readonly Color Ghost = Hex(0x151A25);
    public static readonly Color GhostLine = Hex(0x262E3E);
    public static readonly Color Hover = Hex(0x1B2130);
    public static readonly Color Text = Hex(0xE7EBF3);
    public static readonly Color Muted = Hex(0x8B95A8);
    public static readonly Color Chip = Hex(0x1A1F2B);
    public static readonly Color ChipText = Hex(0xAEB6C6);
    public static readonly Color Accent = Hex(0x34D3B8);
    public static readonly Color AccentHot = Hex(0x52DCC5);
    public static readonly Color Ink = Hex(0x05201B);
    public static readonly Color Amber = Hex(0xF2B546);
    public static readonly Color AmberBg = Hex(0x2A2213);
    public static readonly Color AmberText = Hex(0xF2C46B);
    public static readonly Color Red = Hex(0xF27A6E);
    public static readonly Color RedBg = Hex(0x2A1719);
    public static readonly Color RedText = Hex(0xF4A39A);
    public static readonly Color Grey = Hex(0x5E6B82);
    public static readonly Color Field = Hex(0x0C1017);

    public static readonly Color AccentSoft = Color.FromArgb(34, Accent);

    public static Color Hex(int v) => Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255);

    private static readonly string? Sans = GetFontFamily("Segoe UI");
    private static readonly string? SansSemi = GetFontFamily("Segoe UI Semibold");

    private static string? GetFontFamily(string name)
    {
        try { using var f = new FontFamily(name); return name; }
        catch { return null; }
    }

    public static Font Reg(float px) =>
        new(Sans ?? SystemFonts.MessageBoxFont!.FontFamily.Name, px, FontStyle.Regular, GraphicsUnit.Pixel);

    public static Font Semi(float px) =>
        new(SansSemi ?? Sans ?? SystemFonts.MessageBoxFont!.FontFamily.Name, px,
            SansSemi != null ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel);

    public static Font Pt(float pt, bool semi) =>
        new((semi ? SansSemi : null) ?? Sans ?? SystemFonts.MessageBoxFont!.FontFamily.Name, pt);

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Glyph(Graphics g, string name, RectangleF r, Color c, float w)
    {
        var st = g.Save();
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width / 24f, r.Height / 24f);
        using var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

        switch (name)
        {
            case "bolt":
                g.DrawPolygon(pen, new[] { P(13, 2), P(4, 14), P(11, 14), P(10, 22), P(19, 10), P(12, 10) });
                break;
            case "power":
                g.DrawArc(pen, 4, 5, 16, 16, 310, 280);
                g.DrawLine(pen, 12, 3, 12, 11);
                break;
            case "refresh":
                g.DrawArc(pen, 4, 4, 16, 16, 0, 315);
                g.DrawLines(pen, new[] { P(20, 4), P(20, 8), P(16, 8) });
                break;
            case "plus":
                g.DrawLine(pen, 12, 5, 12, 19);
                g.DrawLine(pen, 5, 12, 19, 12);
                break;
            case "trash":
                g.DrawLine(pen, 4, 7, 20, 7);
                g.DrawLines(pen, new[] { P(6, 7), P(7, 20), P(17, 20), P(18, 7) });
                g.DrawLines(pen, new[] { P(9, 7), P(9, 4), P(15, 4), P(15, 7) });
                g.DrawLine(pen, 10, 11, 10, 16);
                g.DrawLine(pen, 14, 11, 14, 16);
                break;
            case "info":
                g.DrawEllipse(pen, 3.5f, 3.5f, 17f, 17f);
                g.DrawLine(pen, 12, 11, 12, 16.5f);
                using (var dot = new SolidBrush(c)) g.FillEllipse(dot, 10.9f, 7.1f, 2.2f, 2.2f);
                break;
            case "minimize":
                g.DrawLine(pen, 6, 12.5f, 18, 12.5f);
                break;
            case "maximize":
                g.DrawRectangle(pen, 6.5f, 6.5f, 11f, 11f);
                break;
            case "restore":
                g.DrawRectangle(pen, 6, 8.5f, 9.5f, 9.5f);
                g.DrawLines(pen, new[] { P(8.5f, 8.5f), P(8.5f, 6), P(18, 6), P(18, 15.5f), P(15.5f, 15.5f) });
                break;
            case "close":
                g.DrawLine(pen, 7, 7, 17, 17);
                g.DrawLine(pen, 17, 7, 7, 17);
                break;
            case "external":
                g.DrawLines(pen, new[] { P(14, 5), P(19, 5), P(19, 10) });
                g.DrawLine(pen, 11, 13, 19, 5);
                g.DrawLines(pen, new[] { P(17, 13.5f), P(17, 18), P(6, 18), P(6, 7), P(10.5f, 7) });
                break;
            case "logo":
                // Karo x UniGate emblem: dark squircle + crisp 'K' gateway + mint signal waves
                using (var path = Round(new RectangleF(1, 1, 22, 22), 5.6f))
                using (var bgBrush = new SolidBrush(Hex(0x0F141E)))
                using (var edge = new Pen(Color.FromArgb(145, c), 0.9f))
                {
                    g.FillPath(bgBrush, path);
                    g.DrawPath(edge, path);
                }
                using (var kPen = new Pen(Text, 1.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLine(kPen, 6.4f, 6.3f, 6.4f, 17.7f);
                    g.DrawLine(kPen, 7.1f, 12f, 12.5f, 6.5f);
                    g.DrawLine(kPen, 7.1f, 12f, 12.5f, 17.5f);
                }
                using (var nodeBrush = new SolidBrush(AccentHot))
                {
                    g.FillEllipse(nodeBrush, 10.95f, 10.95f, 2.1f, 2.1f);
                }
                using (var wavePen = new Pen(c, 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(wavePen, 7.8f, 8.6f, 6.8f, 6.8f, -42f, 84f);
                    g.DrawArc(wavePen, 5.4f, 6.2f, 11.6f, 11.6f, -42f, 84f);
                }
                break;
        }

        g.Restore(st);
    }

    private static PointF P(float x, float y) => new(x, y);

    public static Icon AppIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("UniGate.Assets.unigate.ico");
            if (stream != null)
            {
                return new Icon(stream);
            }
        }
        catch { }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Glyph(g, "logo", new RectangleF(0, 0, 32, 32), Accent, 1.6f);
        }
        IntPtr hIcon = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(hIcon).Clone();
        DestroyIcon(hIcon);
        return icon;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr h);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS
    {
        public int cxLeftWidth, cxRightWidth, cyTopHeight, cyBottomHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NCCALCSIZE_PARAMS
    {
        public RECT rgrc0, rgrc1, rgrc2;
        public IntPtr lppos;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    public static void DarkTitle(IntPtr h)
    {
        int on = 1;
        int caption = Bg.B << 16 | Bg.G << 8 | Bg.R;
        try
        {
            DwmSetWindowAttribute(h, 20, ref on, 4);
            DwmSetWindowAttribute(h, 35, ref caption, 4);
        }
        catch { }
    }

    public static void ApplyWindowChrome(IntPtr h, bool refreshFrame = true)
    {
        int dark = 1;
        int round = 2; // DWMWCP_ROUND
        int border = Border.B << 16 | Border.G << 8 | Border.R;
        try
        {
            DwmSetWindowAttribute(h, 20, ref dark, 4);   // DWMWA_USE_IMMERSIVE_DARK_MODE
            DwmSetWindowAttribute(h, 33, ref round, 4);  // DWMWA_WINDOW_CORNER_PREFERENCE
            DwmSetWindowAttribute(h, 34, ref border, 4); // DWMWA_BORDER_COLOR
            var margins = new MARGINS { cyTopHeight = 1 };
            DwmExtendFrameIntoClientArea(h, ref margins);
        }
        catch { }

        if (refreshFrame)
        {
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0020);
        }
    }

    public static void ClampToWorkArea(IntPtr hWnd, ref RECT rect)
    {
        IntPtr monitor = MonitorFromWindow(hWnd, 2); // MONITOR_DEFAULTTONEAREST
        if (monitor == IntPtr.Zero) return;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (GetMonitorInfo(monitor, ref info))
        {
            rect = info.rcWork;
        }
    }

    public static void BeginDragMove(IntPtr hWnd)
    {
        ReleaseCapture();
        SendMessage(hWnd, 0x00A1 /* WM_NCLBUTTONDOWN */, (IntPtr)2 /* HTCAPTION */, IntPtr.Zero);
    }
}
