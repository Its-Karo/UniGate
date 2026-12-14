using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using UniGate.Core;
using UniGate.Network;
using UniGate.SystemIntegration;

namespace UniGate.UI;

public class MainForm : Form
{
    private class HitTarget
    {
        public RectangleF Rect;
        public Action? ClickAction;
        public string? TooltipText;
        public bool IsSlider;
        public bool IsChrome;
    }

    private enum ButtonKind { Primary, Ghost, Icon, Danger }
    private const int ThMin = 50, ThMax = 3000, ThStep = 50;
    private const float TitleBarHeight = 40f;

    private const int WM_NCCALCSIZE = 0x0083;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_NCPAINT = 0x0085;
    private const int WM_NCACTIVATE = 0x0086;
    private const int WM_NCUAHDRAWCAPTION = 0x00AE;
    private const int WM_NCUAHDRAWFRAME = 0x00AF;
    private const int HTCLIENT = 1;
    private const int HTCAPTION = 2;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;

    private readonly UniGateEngine _engine;
    private Account[] _accounts = Array.Empty<Account>();
    private Account? _current;
    private string[] _events = Array.Empty<string>();
    private bool _autoStart;

    private readonly List<HitTarget> _hitTargets = new();
    private readonly System.Windows.Forms.Timer _motion = new() { Interval = 24 };
    private long _releasedAt;
    private int _releasedIndex = -1;
    private int _hoverIndex = -1;
    private int _pressedIndex = -1;
    private int _focusIndex = -1;
    private int _dragThreshold = -1;
    private bool _keyboardNav;
    private bool _isDraggingSlider;
    private float _scale = 1.0f;
    private float _scrollOffset;
    private RectangleF _activeClip = RectangleF.Empty;
    private RectangleF _rowsBoundingBox;
    private RectangleF _sliderTrackRect;
    private readonly ToolTip _toolTip = new();

    private readonly Font _r12, _r13, _r15, _s12, _s13, _s14, _s15, _s18, _s22, _s26, _s30;

    public MainForm(UniGateEngine engine)
    {
        _engine = engine;

        Text = "UniGate";
        Icon = Theme.AppIcon();
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        ResizeRedraw = true;
        StartPosition = FormStartPosition.CenterScreen;

        using (var gr = CreateGraphics())
        {
            _scale = gr.DpiX / 96f;
        }

        FormBorderStyle = FormBorderStyle.None;
        Size = ScaleSize(1012, 704);
        MinimumSize = ScaleSize(920, 636);
        _autoStart = AutoStartManager.IsEnabled;

        _r12 = Theme.Reg(12); _r13 = Theme.Reg(13); _r15 = Theme.Reg(15);
        _s12 = Theme.Semi(12); _s13 = Theme.Semi(13); _s14 = Theme.Semi(14);
        _s15 = Theme.Semi(15); _s18 = Theme.Semi(18); _s22 = Theme.Semi(22);
        _s26 = Theme.Semi(26); _s30 = Theme.Semi(30);

        _motion.Tick += (_, _) =>
        {
            if (_engine.Operation == null && Environment.TickCount64 - _releasedAt >= 140)
                _motion.Stop();
            Invalidate();
        };
        VisibleChanged += (_, _) => RefreshFromEngine();
        Disposed += (_, _) =>
        {
            _engine.StateChanged -= RefreshFromEngine;
            _motion.Dispose();
            _toolTip.Dispose();
        };
        _engine.StateChanged += RefreshFromEngine;
        RefreshFromEngine();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        _scale = e.DeviceDpiNew / 96f;
        base.OnDpiChanged(e);
        Invalidate();
    }

    private Size ScaleSize(int w, int h) => new((int)(w * _scale), (int)(h * _scale));

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style = (cp.Style & ~0x00C00000 /* WS_CAPTION */)
                     | 0x00040000 /* WS_THICKFRAME */
                     | 0x00020000 /* WS_MINIMIZEBOX */
                     | 0x00010000 /* WS_MAXIMIZEBOX */
                     | 0x00080000 /* WS_SYSMENU */;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(Handle, refreshFrame: true);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is WM_NCPAINT or WM_NCUAHDRAWCAPTION or WM_NCUAHDRAWFRAME)
        {
            m.Result = IntPtr.Zero;
            return;
        }

        if (m.Msg == WM_NCACTIVATE)
        {
            m.Result = (IntPtr)1;
            Invalidate();
            return;
        }

        if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
        {
            if (Theme.IsZoomed(Handle))
            {
                var ncParams = Marshal.PtrToStructure<Theme.NCCALCSIZE_PARAMS>(m.LParam);
                Theme.ClampToWorkArea(Handle, ref ncParams.rgrc0);
                Marshal.StructureToPtr(ncParams, m.LParam, false);
            }
            m.Result = IntPtr.Zero;
            return;
        }

        if (m.Msg == WM_NCHITTEST)
        {
            base.WndProc(ref m);
            if (m.Result == (IntPtr)HTCLIENT)
            {
                int screenX = (short)(m.LParam.ToInt64() & 0xFFFF);
                int screenY = (short)((m.LParam.ToInt64() >> 16) & 0xFFFF);
                Point pt = PointToClient(new Point(screenX, screenY));
                float lx = pt.X / _scale;
                float ly = pt.Y / _scale;

                if (WindowState == FormWindowState.Normal)
                {
                    const float grip = 6f;
                    float w = ClientSize.Width / _scale;
                    float h = ClientSize.Height / _scale;
                    bool left = lx < grip, right = lx >= w - grip, top = ly < grip, bottom = ly >= h - grip;
                    if (top && left) { m.Result = (IntPtr)HTTOPLEFT; return; }
                    if (top && right) { m.Result = (IntPtr)HTTOPRIGHT; return; }
                    if (bottom && left) { m.Result = (IntPtr)HTBOTTOMLEFT; return; }
                    if (bottom && right) { m.Result = (IntPtr)HTBOTTOMRIGHT; return; }
                    if (left) { m.Result = (IntPtr)HTLEFT; return; }
                    if (right) { m.Result = (IntPtr)HTRIGHT; return; }
                    if (top) { m.Result = (IntPtr)HTTOP; return; }
                    if (bottom) { m.Result = (IntPtr)HTBOTTOM; return; }
                }

                if (ly < TitleBarHeight && FindChromeHitTarget(new PointF(lx, ly)) < 0)
                {
                    m.Result = (IntPtr)HTCAPTION;
                    return;
                }
            }
            return;
        }

        base.WndProc(ref m);
    }

    private int FindChromeHitTarget(PointF p)
    {
        for (int i = _hitTargets.Count - 1; i >= 0; i--)
        {
            if (_hitTargets[i].IsChrome && _hitTargets[i].Rect.Contains(p)) return i;
        }
        return -1;
    }

    public void RefreshFromEngine()
    {
        if (IsDisposed) return;
        _motion.Enabled = Visible && _engine.Operation != null && SystemInformation.IsMenuAnimationEnabled;
        _accounts = _engine.GetAccountsSnapshot();
        _current = _engine.ActiveAccount;
        _events = _engine.GetEventsSnapshot();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(_scale, _scale);
        g.Clear(Theme.Bg);

        _hitTargets.Clear();
        float width = ClientSize.Width / _scale;
        float height = ClientSize.Height / _scale;

        PaintTitleBar(g, width);

        if (_accounts.Length == 0)
        {
            PaintWelcome(g, width, height);
        }
        else
        {
            PaintDashboard(g, width, height);
        }

        if (WindowState != FormWindowState.Maximized)
        {
            using var framePen = new Pen(Theme.Border, 1f);
            g.DrawRectangle(framePen, 0.5f, 0.5f, width - 1f, height - 1f);
        }
    }

    private void PaintTitleBar(Graphics g, float width)
    {
        using (var bgBrush = new SolidBrush(Theme.TitleBg))
        {
            g.FillRectangle(bgBrush, 0, 0, width, TitleBarHeight);
        }
        using (var linePen = new Pen(Theme.Border, 1f))
        {
            g.DrawLine(linePen, 0, TitleBarHeight - 0.5f, width, TitleBarHeight - 0.5f);
        }

        Theme.Glyph(g, "logo", new RectangleF(14, 10, 20, 20), Theme.Accent, 1.3f);
        DrawText(g, "UniGate", _s13, Theme.Text, new RectangleF(42, 0, 64, TitleBarHeight), StringAlignment.Near, StringAlignment.Center);
        float titleW = MeasureTextWidth(g, "UniGate", _s13);
        DrawText(g, "·  by Karo", _r12, Theme.Muted, new RectangleF(42 + titleW + 8, 0, 90, TitleBarHeight), StringAlignment.Near, StringAlignment.Center);

        const float capW = 42f, capH = TitleBarHeight - 2f;
        float closeX = width - capW - 1f;
        float maxX = closeX - capW;
        float minX = maxX - capW;
        float aboutW = 74f;
        float aboutX = minX - aboutW - 10f;

        DrawChromePill(g, new RectangleF(aboutX, 7, aboutW, 26), "About", "info", OpenAbout, "About UniGate & Licenses");
        DrawCaptionButton(g, new RectangleF(minX, 1, capW, capH), "minimize", () => WindowState = FormWindowState.Minimized, "Minimize", isClose: false);
        DrawCaptionButton(g, new RectangleF(maxX, 1, capW, capH),
            WindowState == FormWindowState.Maximized ? "restore" : "maximize",
            () => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized,
            WindowState == FormWindowState.Maximized ? "Restore" : "Maximize", isClose: false);
        DrawCaptionButton(g, new RectangleF(closeX, 1, capW, capH), "close", Close, "Hide to tray", isClose: true);
    }

    private void DrawChromePill(Graphics g, RectangleF r, string text, string glyph, Action click, string tip)
    {
        int idx = RegisterHitTarget(r, click, tip, isChrome: true);
        bool hot = idx >= 0 && idx == _hoverIndex;
        DrawBox(g, r, 8, hot ? Theme.Hover : Theme.Ghost);
        DrawOutline(g, r, 8, hot ? Theme.GhostLine : Theme.Border, 1);
        Color fg = hot ? Theme.Text : Theme.Muted;
        Theme.Glyph(g, glyph, new RectangleF(r.X + 10, r.Y + (r.Height - 13) / 2f, 13, 13), hot ? Theme.Accent : fg, 1.8f);
        DrawText(g, text, _r12, fg, new RectangleF(r.X + 27, r.Y, r.Width - 32, r.Height), StringAlignment.Near, StringAlignment.Center);
    }

    private void DrawCaptionButton(Graphics g, RectangleF r, string glyph, Action click, string tip, bool isClose)
    {
        int idx = RegisterHitTarget(r, click, tip, isChrome: true);
        bool hot = idx >= 0 && idx == _hoverIndex;
        if (hot)
        {
            using var brush = new SolidBrush(isClose ? Theme.RedBg : Theme.Hover);
            g.FillRectangle(brush, r);
        }
        Color fg = hot ? (isClose ? Theme.RedText : Theme.Text) : Theme.Muted;
        Theme.Glyph(g, glyph, new RectangleF(r.X + (r.Width - 14) / 2f, r.Y + (r.Height - 14) / 2f, 14, 14), fg, 1.6f);
    }

    private void PaintDashboard(Graphics g, float width, float height)
    {
        const float pad = 16, leftWidth = 340, poolHeight = 96, settingsHeight = 168;
        float topY = TitleBarHeight + pad;
        float rightWidth = width - leftWidth - 3 * pad;
        float contentHeight = height - TitleBarHeight - 2 * pad;
        float halfRight = (rightWidth - pad) / 2;

        var heroRect = new RectangleF(pad, topY, leftWidth, contentHeight - poolHeight - pad);
        PaintHeroCard(g, heroRect);

        var poolRect = new RectangleF(pad, heroRect.Bottom + pad, leftWidth, poolHeight);
        PaintPoolCard(g, poolRect);

        var accountsRect = new RectangleF(2 * pad + leftWidth, topY, rightWidth, contentHeight - settingsHeight - pad);
        PaintAccountsCard(g, accountsRect);

        var settingsRect = new RectangleF(accountsRect.X, accountsRect.Bottom + pad, halfRight, settingsHeight);
        PaintSettingsCard(g, settingsRect);

        var logRect = new RectangleF(accountsRect.X + halfRight + pad, accountsRect.Bottom + pad, rightWidth - halfRight - pad, settingsHeight);
        PaintLogCard(g, logRect);
    }

    private void PaintHeroCard(Graphics g, RectangleF r)
    {
        DrawCard(g, r);
        float x = r.X + 20, y = r.Y + 20, w = r.Width - 40;
        bool isOnline = _current != null;

        string? busy = _engine.Operation;
        string? warning = _engine.Problem ?? (_current?.QuotaError == true ? "Connected · Quota stale" : null);
        string pillText = busy ?? warning ?? (isOnline ? (_engine.Manual ? "Connected · Manual" : "Connected") : "Offline");
        Color statusColor = busy != null ? Theme.Text : warning != null ? Theme.AmberText :
            isOnline ? Theme.Accent : Theme.ChipText;
        var pillRect = new RectangleF(x, y, MeasureTextWidth(g, pillText, _s12) + 32, 26);
        DrawBox(g, pillRect, 13, isOnline ? Theme.AccentSoft : Theme.Chip);

        if (busy != null && _motion.Enabled)
        {
            using var pen = new Pen(statusColor, 2);
            g.DrawArc(pen, x + 8, y + 8, 10, 10, Environment.TickCount64 % 800 * 0.45f, 260);
        }
        else
            DrawDot(g, pillRect.X + 13, pillRect.Y + 13, 4, statusColor);
        DrawText(g, pillText, _s12, statusColor,
            new RectangleF(pillRect.X + 23, pillRect.Y, pillRect.Width - 23, pillRect.Height), StringAlignment.Near, StringAlignment.Center);

        if (isOnline && pillRect.Width + 90 < w)
        {
            DrawText(g, $"since {_engine.ConnectedAt:HH:mm}", _r12, Theme.Muted,
                new RectangleF(x, y, w, 26), StringAlignment.Far, StringAlignment.Center);
        }

        float bottomY = r.Bottom - 20 - 44, topY = y + 46, availableRoom = bottomY - 16 - topY;

        if (isOnline && _current != null)
        {
            const float ringSize = 170, statsHeight = 40;
            float yRing = topY + Math.Max(0, (availableRoom - ringSize - 24 - statsHeight) / 2);
            var ringRect = new RectangleF(r.X + (r.Width - ringSize) / 2 + 6, yRing + 6, ringSize - 12, ringSize - 12);

            double rem = _current.RemainingMB;
            double quota = _current.QuotaMB;
            double pct = double.IsInfinity(rem) ? 1.0 : (rem < 0 || quota <= 0 ? 0 : Math.Min(1.0, rem / quota));
            bool isLow = _current.IsLow(_engine.ThresholdMB);

            using (var pen = new Pen(Theme.Track, 12))
            {
                g.DrawEllipse(pen, ringRect);
            }

            if (pct > 0.001)
            {
                using var pen = new Pen(isLow ? Theme.Amber : Theme.Accent, 12) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(pen, ringRect, -90, (float)(360 * pct));
            }

            string quotaMainText = rem < 0 ? "…" : QuotaParser.FormatSize(rem);
            DrawText(g, quotaMainText, _s26, Theme.Text,
                new RectangleF(ringRect.X, ringRect.Y + ringRect.Height / 2 - 30, ringRect.Width, 34), StringAlignment.Center, StringAlignment.Center);

            string quotaSubText = rem < 0 ? "reading quota" : $"left of {FormatSizeOrDash(quota)}";
            DrawText(g, quotaSubText, _r12, Theme.Muted,
                new RectangleF(ringRect.X, ringRect.Y + ringRect.Height / 2 + 6, ringRect.Width, 18), StringAlignment.Center, StringAlignment.Center);

            float statsY = yRing + ringSize + 24, colWidth = w / 3;
            string[] labels = { "Account", "Speed", "Auto-switch" };
            string[] values = { _current.User, _current.RateMBps > 0.05 ? $"{_current.RateMBps:0.0} MB/s" : "idle", _engine.Manual ? "Off" : CalculateEta(_current) };

            for (int i = 0; i < 3; i++)
            {
                var colRect = new RectangleF(x + i * colWidth + (i == 0 ? 0 : 12), statsY, colWidth - 12, statsHeight);
                if (i > 0)
                {
                    using var pen = new Pen(Theme.Border);
                    g.DrawLine(pen, x + i * colWidth, statsY + 2, x + i * colWidth, statsY + statsHeight - 2);
                }
                DrawText(g, labels[i], _r12, Theme.Muted, new RectangleF(colRect.X, colRect.Y, colRect.Width, 16));
                DrawText(g, values[i], _s15, Theme.Text, new RectangleF(colRect.X, colRect.Y + 18, colRect.Width, 22));
            }
        }
        else
        {
            float y0 = topY + Math.Max(0, (availableRoom - 80) / 2);
            DrawText(g, busy ?? warning ?? "Disconnected", _s22, Theme.Text, new RectangleF(x, y0, w, 30));
            DrawText(g, warning != null ? "Check campus Wi-Fi and retry, or select an account." : "Smart connect picks the account with the most data left.",
                _r13, Theme.Muted, new RectangleF(x, y0 + 38, w, 40), StringAlignment.Near, StringAlignment.Near, true);
        }

        Action smartConnectAction = () => _engine.Run("Finding account…", _engine.SmartConnect);
        if (isOnline)
        {
            DrawButton(g, new RectangleF(x, bottomY, w - 142, 44), "Smart connect", "bolt", ButtonKind.Primary, smartConnectAction);
            DrawButton(g, new RectangleF(x + w - 132, bottomY, 132, 44), "Disconnect", "power", ButtonKind.Ghost, () => _engine.Run("Disconnecting…", _engine.Disconnect));
        }
        else
        {
            DrawButton(g, new RectangleF(x, bottomY, w, 44), "Smart connect", "bolt", ButtonKind.Primary, smartConnectAction);
        }
    }

    private void PaintPoolCard(Graphics g, RectangleF r)
    {
        DrawCard(g, r);
        float x = r.X + 20, w = r.Width - 40;
        double totalRem = 0, totalQuotas = 0;

        foreach (var a in _accounts)
        {
            if (a.QuotaError) continue;
            if (a.RemainingMB > 0) totalRem += a.RemainingMB;
            if (a.QuotaMB > 0 && !double.IsInfinity(a.QuotaMB)) totalQuotas += a.QuotaMB;
        }

        DrawText(g, _accounts.Any(a => a.QuotaError) ? "Known quota left" : "Left this cycle, all accounts", _r12, Theme.Muted, new RectangleF(x, r.Y + 16, w, 22), StringAlignment.Near, StringAlignment.Center);
        DrawText(g, QuotaParser.FormatSize(totalRem), _s18, Theme.Text, new RectangleF(x, r.Y + 14, w, 26), StringAlignment.Far, StringAlignment.Center);

        var barRect = new RectangleF(x, r.Y + 48, w, 8);
        DrawBox(g, barRect, 4, Theme.Track);

        if (totalQuotas > 0)
        {
            using var path = Theme.Round(barRect, 4);
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            float currentBarX = barRect.X;

            foreach (var a in _accounts)
            {
                if (a.QuotaError || a.RemainingMB <= 0 || double.IsInfinity(a.RemainingMB)) continue;
                float segWidth = (float)(a.RemainingMB / totalQuotas * w);
                Color segColor = a == _current ? Theme.Accent : a.IsLow(_engine.ThresholdMB) ? Theme.Amber : Theme.Grey;
                using var brush = new SolidBrush(segColor);
                g.FillRectangle(brush, currentBarX, barRect.Y, segWidth, barRect.Height);
                currentBarX += segWidth + 3;
            }

            g.Restore(state);
        }

        DateTime now = DateTime.Now;
        int readyCount = _accounts.Count(a => a != _current && a.IsUsable(now) && !a.IsLow(_engine.ThresholdMB));
        string readyMsg = readyCount == 0 ? "No backup account ready" : $"{readyCount} backup account{(readyCount == 1 ? "" : "s")} ready";
        DrawText(g, readyMsg, _r12, readyCount == 0 ? Theme.AmberText : Theme.Muted, new RectangleF(x, r.Y + 64, w, 18));
    }

    private void PaintAccountsCard(Graphics g, RectangleF r)
    {
        DrawCard(g, r);
        float headerY = r.Y + 16;
        DrawText(g, "Accounts", _s15, Theme.Text, new RectangleF(r.X + 20, headerY, 100, 36), StringAlignment.Near, StringAlignment.Center);

        string countStr = _accounts.Length.ToString();
        var badgeRect = new RectangleF(r.X + 20 + MeasureTextWidth(g, "Accounts", _s15) + 8, headerY + 8, MeasureTextWidth(g, countStr, _s12) + 14, 20);
        DrawBox(g, badgeRect, 6, Theme.Chip);
        DrawText(g, countStr, _s12, Theme.Muted, badgeRect, StringAlignment.Center, StringAlignment.Center);

        float addBtnWidth = MeasureTextWidth(g, "Add account", _r13) + 46;
        DrawButton(g, new RectangleF(r.Right - 16 - addBtnWidth, headerY, addBtnWidth, 36), "Add account", "plus", ButtonKind.Ghost, () => OpenAddAccount(null));
        DrawButton(g, new RectangleF(r.Right - 16 - addBtnWidth - 44, headerY, 36, 36), null, "refresh", ButtonKind.Icon, () => _engine.Run("Refreshing quotas…", _engine.RefreshAll), "Refresh quotas");

        const float rowHeight = 64, rowGap = 8;
        _rowsBoundingBox = new RectangleF(r.X + 16, headerY + 48, r.Width - 32, r.Bottom - 16 - (headerY + 48));
        float totalContentHeight = _accounts.Length * (rowHeight + rowGap) - rowGap;
        _scrollOffset = Math.Max(0, Math.Min(_scrollOffset, totalContentHeight - _rowsBoundingBox.Height));

        var state = g.Save();
        g.SetClip(_rowsBoundingBox);
        _activeClip = _rowsBoundingBox;

        for (int i = 0; i < _accounts.Length; i++)
        {
            var rowRect = new RectangleF(_rowsBoundingBox.X, _rowsBoundingBox.Y + i * (rowHeight + rowGap) - _scrollOffset, _rowsBoundingBox.Width, rowHeight);
            if (rowRect.Bottom > _rowsBoundingBox.Y && rowRect.Y < _rowsBoundingBox.Bottom)
            {
                PaintAccountRow(g, _accounts[i], rowRect);
            }
        }

        _activeClip = RectangleF.Empty;
        g.Restore(state);

        if (totalContentHeight > _rowsBoundingBox.Height)
        {
            float thumbHeight = _rowsBoundingBox.Height * _rowsBoundingBox.Height / totalContentHeight;
            float thumbY = _rowsBoundingBox.Y + _scrollOffset / (totalContentHeight - _rowsBoundingBox.Height) * (_rowsBoundingBox.Height - thumbHeight);
            DrawBox(g, new RectangleF(r.Right - 7, thumbY, 3, thumbHeight), 1.5f, Theme.GhostLine);
        }
    }

    private void PaintAccountRow(Graphics g, Account a, RectangleF r)
    {
        bool isActive = a == _current;
        bool isLow = a.IsLow(_engine.ThresholdMB);
        bool hasLoginError = !isActive && a.Status.Contains("login rejected", StringComparison.OrdinalIgnoreCase);

        DrawBox(g, r, 12, isActive ? Theme.RowOn : Theme.Row);
        DrawOutline(g, r, 12, isActive ? Color.FromArgb(100, Theme.Accent) : Theme.Border, 1);

        var avatarRect = new RectangleF(r.X + 14, r.Y + 14, 36, 36);
        DrawBox(g, avatarRect, 10, isActive ? Theme.AccentSoft : Theme.Chip);
        string initials = a.User.Length > 2 ? a.User[^2..] : a.User;
        DrawText(g, initials, _s12, isActive ? Theme.Accent : Theme.ChipText, avatarRect, StringAlignment.Center, StringAlignment.Center);

        float actionX = r.Right - 12 - 110;
        float textStartX = r.X + 64;
        float textEndX = actionX - 14;

        string chipText;
        Color chipBg = Theme.Chip, chipFg = Theme.ChipText, barColor = Theme.Grey;

        if (isActive)
        {
            chipText = a.RateMBps > 0.05 ? $"Active · {a.RateMBps:0.0} MB/s" : "Active";
            chipBg = Theme.AccentSoft;
            chipFg = Theme.Accent;
            barColor = isLow ? Theme.Amber : Theme.Accent;
        }
        else if (hasLoginError)
        {
            chipText = "Login failed";
            chipBg = Theme.RedBg;
            chipFg = Theme.RedText;
        }
        else if (a.FailedUntil > DateTime.Now)
        {
            chipText = "Skipped for now";
            chipBg = Theme.AmberBg;
            chipFg = Theme.AmberText;
        }
        else if (a.QuotaError)
        {
            chipText = "Quota stale";
            chipFg = Theme.AmberText;
        }
        else if (a.RemainingMB < 0)
        {
            chipText = string.IsNullOrEmpty(a.Status) ? "Checking…" : "Error";
        }
        else if (isLow)
        {
            chipText = "Low";
            chipBg = Theme.AmberBg;
            chipFg = Theme.AmberText;
            barColor = Theme.Amber;
        }
        else
        {
            chipText = "Ready";
        }

        float lineY = r.Y + 12;
        float userWidth = Math.Min(MeasureTextWidth(g, a.User, _s14), Math.Max(42, textEndX - textStartX - 152 - MeasureTextWidth(g, chipText, _r12)));
        DrawText(g, a.User, _s14, Theme.Text, new RectangleF(textStartX, lineY, userWidth + 2, 22), StringAlignment.Near, StringAlignment.Center);

        var chipRect = new RectangleF(textStartX + userWidth + 10, lineY + 2, MeasureTextWidth(g, chipText, _r12) + 16, 18);
        DrawBox(g, chipRect, 9, chipBg);
        DrawText(g, chipText, _r12, chipFg, chipRect, StringAlignment.Center, StringAlignment.Center);

        string quotaTotalStr = $" / {FormatSizeOrDash(a.QuotaMB)}";
        float quotaTotalWidth = MeasureTextWidth(g, quotaTotalStr, _r13);
        DrawText(g, quotaTotalStr, _r13, Theme.Muted, new RectangleF(textEndX - quotaTotalWidth, lineY, quotaTotalWidth + 1, 22), StringAlignment.Near, StringAlignment.Center);
        DrawText(g, FormatSizeOrDash(a.RemainingMB), _s13, Theme.Text,
            new RectangleF(chipRect.Right + 8, lineY, textEndX - quotaTotalWidth - chipRect.Right - 8, 22), StringAlignment.Far, StringAlignment.Center);

        if (!string.IsNullOrEmpty(a.Status) && !isActive)
        {
            RegisterHitTarget(new RectangleF(textStartX, r.Y, textEndX - textStartX, r.Height), null, a.Status);
        }

        var trackRect = new RectangleF(textStartX, r.Y + 42, textEndX - textStartX, 5);
        DrawBox(g, trackRect, 2.5f, Theme.Track);
        double pct = double.IsInfinity(a.RemainingMB) ? 1.0 : (a.RemainingMB < 0 || a.QuotaMB <= 0 ? 0 : Math.Min(1.0, a.RemainingMB / a.QuotaMB));
        if (pct > 0)
        {
            DrawBox(g, new RectangleF(trackRect.X, trackRect.Y, Math.Max(5, (float)(trackRect.Width * pct)), trackRect.Height), 2.5f, barColor);
        }

        if (isActive) return;

        var connectBtnRect = new RectangleF(actionX, r.Y + 15, 72, 34);
        if (hasLoginError)
        {
            DrawButton(g, connectBtnRect, "Fix", null, ButtonKind.Danger, () => OpenAddAccount(a.User), "Update the saved password");
        }
        else
        {
            DrawButton(g, connectBtnRect, "Connect", null, ButtonKind.Ghost, () => _engine.Run("Connecting…", () => _engine.Switch(a, "manual")));
        }

        DrawButton(g, new RectangleF(actionX + 76, r.Y + 15, 34, 34), null, "trash", ButtonKind.Icon, () => ConfirmRemoveAccount(a), "Remove account");
    }

    private void PaintSettingsCard(Graphics g, RectangleF r)
    {
        DrawCard(g, r);
        float x = r.X + 18, w = r.Width - 36, y = r.Y + 16;
        int currentVal = _dragThreshold >= 0 ? _dragThreshold : Math.Clamp(_engine.ThresholdMB, ThMin, ThMax);

        DrawText(g, "Auto-switch below", _s14, Theme.Text, new RectangleF(x, y, w, 20), StringAlignment.Near, StringAlignment.Center);
        DrawText(g, $"{currentVal} MB", _s14, Theme.Accent, new RectangleF(x, y, w, 20), StringAlignment.Far, StringAlignment.Center);

        _sliderTrackRect = new RectangleF(x + 9, y + 38, w - 18, 4);
        float knobX = _sliderTrackRect.X + (currentVal - ThMin) / (float)(ThMax - ThMin) * _sliderTrackRect.Width;
        int hitIndex = RegisterHitTarget(new RectangleF(x, y + 26, w, 28), null, null, isSlider: true);

        DrawBox(g, _sliderTrackRect, 2, Theme.Track);
        DrawBox(g, new RectangleF(_sliderTrackRect.X, _sliderTrackRect.Y, knobX - _sliderTrackRect.X, _sliderTrackRect.Height), 2, Theme.Accent);
        DrawDot(g, knobX, _sliderTrackRect.Y + 2, hitIndex == _hoverIndex || _isDraggingSlider ? 10 : 9, Theme.Text);

        if (_keyboardNav && hitIndex == _focusIndex)
        {
            using var pen = new Pen(Theme.Accent, 2);
            g.DrawEllipse(pen, knobX - 13, _sliderTrackRect.Y + 2 - 13, 26, 26);
        }

        DrawText(g, _engine.Manual ? "Smart connect turns automatic switching back on." : "Includes 45 seconds of data at your current speed.",
            _r12, Theme.Muted, new RectangleF(x, y + 58, w, 34), StringAlignment.Near, StringAlignment.Near, true);

        float dividerY = r.Bottom - 52;
        using (var pen = new Pen(Theme.Border))
        {
            g.DrawLine(pen, x, dividerY, x + w, dividerY);
        }

        DrawText(g, "Start with Windows", _r13, Theme.Text, new RectangleF(x, dividerY, w - 56, 52), StringAlignment.Near, StringAlignment.Center);
        var switchRect = new RectangleF(x + w - 44, dividerY + 13, 44, 26);
        int switchIndex = RegisterHitTarget(switchRect, () =>
        {
            _autoStart = !_autoStart;
            AutoStartManager.IsEnabled = _autoStart;
            Invalidate();
        }, "Start UniGate when you sign in to Windows");

        DrawBox(g, switchRect, 13, _autoStart ? Theme.Accent : (switchIndex == _hoverIndex ? Theme.GhostLine : Theme.Hex(0x2A3242)));
        DrawDot(g, _autoStart ? switchRect.Right - 13 : switchRect.X + 13, switchRect.Y + 13, 10, Theme.Text);

        if (_keyboardNav && switchIndex == _focusIndex)
        {
            DrawOutline(g, RectangleF.Inflate(switchRect, 3, 3), 16, Theme.Accent, 2);
        }
    }

    private void PaintLogCard(Graphics g, RectangleF r)
    {
        DrawCard(g, r);
        float x = r.X + 18, w = r.Width - 36, y = r.Y + 16;
        DrawText(g, "Activity", _s14, Theme.Text, new RectangleF(x, y, w, 20), StringAlignment.Near, StringAlignment.Center);

        if (_events.Length == 0)
        {
            DrawText(g, "Nothing yet", _r13, Theme.Muted, new RectangleF(x, y + 32, w, 20));
            return;
        }

        int maxItems = (int)((r.Height - 52) / 24);
        for (int i = 0; i < _events.Length && i < maxItems; i++)
        {
            int tabIndex = _events[i].IndexOf('\t');
            string time = tabIndex >= 0 ? _events[i][..tabIndex] : "";
            string text = tabIndex >= 0 ? _events[i][(tabIndex + 1)..] : _events[i];
            float itemY = y + 32 + i * 24;

            Color dotColor = text.StartsWith("Connected") || text.StartsWith("Switched") ? Theme.Accent
                : text.Contains("low") || text.Contains("No account") || text.Contains("failed") ? Theme.Amber : Theme.Grey;

            DrawDot(g, x + 3, itemY + 10, 3, dotColor);
            DrawText(g, time, _r12, Theme.Muted, new RectangleF(x + 14, itemY, 60, 20), StringAlignment.Near, StringAlignment.Center);
            DrawText(g, text, _r13, Theme.Text, new RectangleF(x + 72, itemY, w - 72, 20), StringAlignment.Near, StringAlignment.Center);
            RegisterHitTarget(new RectangleF(x, itemY, w, 20), null, text);
        }
    }

    private void PaintWelcome(Graphics g, float width, float height)
    {
        float cardWidth = Math.Min(820, width - 32);
        float cardX = (width - cardWidth) / 2;
        float colWidth = (cardWidth - 24) / 3;
        float y = Math.Max(TitleBarHeight + 24, TitleBarHeight + (height - TitleBarHeight - 540) / 2);

        Theme.Glyph(g, "logo", new RectangleF((width - 64) / 2, y, 64, 64), Theme.Accent, 1.4f);
        DrawText(g, "Manage your campus Wi-Fi", _s30, Theme.Text, new RectangleF(cardX, y + 84, cardWidth, 40), StringAlignment.Center, StringAlignment.Center);
        DrawText(g, "Check your remaining data, choose a login or let UniGate switch accounts when your quota runs low.",
            _r15, Theme.Muted, new RectangleF((width - Math.Min(560, cardWidth)) / 2, y + 134, Math.Min(560, cardWidth), 48), StringAlignment.Center, StringAlignment.Near, true);

        string[,] steps = {
            { "Add your accounts", "Each login is checked with the gateway and stored encrypted on this PC." },
            { "Smart connect", "One click picks the account with the most quota left." },
            { "Manual selection", "Use Connect next to an account to keep it active until you switch or disconnect." }
        };

        float stepY = y + 210;
        for (int i = 0; i < 3; i++)
        {
            var colRect = new RectangleF(cardX + i * (colWidth + 12), stepY, colWidth, 144);
            DrawCard(g, colRect);

            var numRect = new RectangleF(colRect.X + 18, colRect.Y + 18, 28, 28);
            DrawBox(g, numRect, 8, Theme.AccentSoft);
            DrawText(g, (i + 1).ToString(), _s13, Theme.Accent, numRect, StringAlignment.Center, StringAlignment.Center);
            DrawText(g, steps[i, 0], _s14, Theme.Text, new RectangleF(colRect.X + 18, colRect.Y + 54, colRect.Width - 36, 20));
            DrawText(g, steps[i, 1], _r13, Theme.Muted, new RectangleF(colRect.X + 18, colRect.Y + 78, colRect.Width - 36, 60), StringAlignment.Near, StringAlignment.Near, true);
        }

        float btnWidth = MeasureTextWidth(g, "Add your first account", _s14) + 64;
        DrawButton(g, new RectangleF((width - btnWidth) / 2, stepY + 180, btnWidth, 48), "Add your first account", "plus", ButtonKind.Primary, () => OpenAddAccount(null));
        DrawText(g, "Lives in the tray. Close the window any time.", _r12, Theme.Muted, new RectangleF(0, stepY + 238, width, 18), StringAlignment.Center, StringAlignment.Center);
    }

    private void DrawCard(Graphics g, RectangleF r)
    {
        DrawBox(g, r, 16, Theme.Card);
        DrawOutline(g, r, 16, Theme.Border, 1);
    }

    private static void DrawBox(Graphics g, RectangleF r, float rad, Color c)
    {
        using var path = Theme.Round(r, rad);
        using var brush = new SolidBrush(c);
        g.FillPath(brush, path);
    }

    private static void DrawOutline(Graphics g, RectangleF r, float rad, Color c, float width)
    {
        using var path = Theme.Round(new RectangleF(r.X + width / 2, r.Y + width / 2, r.Width - width, r.Height - width), rad);
        using var pen = new Pen(c, width);
        g.DrawPath(pen, path);
    }

    private static void DrawDot(Graphics g, float cx, float cy, float rad, Color c)
    {
        using var brush = new SolidBrush(c);
        g.FillEllipse(brush, cx - rad, cy - rad, rad * 2, rad * 2);
    }

    private static StringFormat CreateFormat(bool wrap, StringAlignment h, StringAlignment v)
    {
        var sf = (StringFormat)StringFormat.GenericTypographic.Clone();
        sf.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        if (!wrap)
        {
            sf.FormatFlags |= StringFormatFlags.NoWrap;
            sf.Trimming = StringTrimming.EllipsisCharacter;
        }
        else
        {
            sf.Trimming = StringTrimming.Word;
        }
        sf.Alignment = h;
        sf.LineAlignment = v;
        return sf;
    }

    private static void DrawText(Graphics g, string s, Font f, Color c, RectangleF r,
        StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Near, bool wrap = false)
    {
        using var sf = CreateFormat(wrap, h, v);
        using var brush = new SolidBrush(c);
        g.DrawString(s, f, brush, r, sf);
    }

    private static float MeasureTextWidth(Graphics g, string s, Font f)
    {
        using var sf = CreateFormat(false, StringAlignment.Near, StringAlignment.Near);
        return g.MeasureString(s, f, PointF.Empty, sf).Width;
    }

    private int RegisterHitTarget(RectangleF r, Action? click, string? tipText = null, bool isSlider = false, bool isChrome = false)
    {
        if (!_activeClip.IsEmpty)
        {
            r = RectangleF.Intersect(r, _activeClip);
            if (r.IsEmpty) return -2;
        }
        _hitTargets.Add(new HitTarget { Rect = r, ClickAction = click, TooltipText = tipText, IsSlider = isSlider, IsChrome = isChrome });
        return _hitTargets.Count - 1;
    }

    private void DrawButton(Graphics g, RectangleF r, string? text, string? glyph, ButtonKind kind, Action click, string? tipText = null)
    {
        bool disabled = _engine.Operation != null || _engine.Problem == "Connecting…";
        int index = RegisterHitTarget(r, disabled ? null : click, tipText);
        if (index >= 0)
        {
            float press = index == _pressedIndex ? 1 :
                index == _releasedIndex ? Math.Max(0, 1 - (Environment.TickCount64 - _releasedAt) / 140f) : 0;
            r.Inflate(-2 * press, -press);
        }
        bool isHot = !disabled && index >= 0 && index == _hoverIndex;
        float rad = r.Height >= 40 ? 12 : 9;

        Color bg, fg, border = Color.Empty;
        switch (kind)
        {
            case ButtonKind.Primary:
                bg = isHot ? Theme.AccentHot : Theme.Accent;
                fg = Theme.Ink;
                break;
            case ButtonKind.Ghost:
                bg = isHot ? Theme.Hover : Theme.Ghost;
                fg = Theme.Text;
                border = Theme.GhostLine;
                break;
            case ButtonKind.Danger:
                bg = isHot ? Theme.RedBg : Theme.Hex(0x1A1416);
                fg = Theme.RedText;
                border = Theme.Hex(0x3A2626);
                break;
            default:
                bg = isHot ? Theme.Hover : Color.Transparent;
                fg = isHot ? Theme.Text : Theme.Muted;
                break;
        }

        if (disabled)
        {
            bg = Theme.Chip;
            fg = Theme.Muted;
        }
        if (bg.A > 0) DrawBox(g, r, rad, bg);
        if (!border.IsEmpty) DrawOutline(g, r, rad, border, 1);

        var font = kind == ButtonKind.Primary ? _s14 : _r13;
        float glyphWidth = glyph != null ? 16 : 0;
        float textWidth = text != null ? MeasureTextWidth(g, text, font) : 0;
        float gap = glyph != null && text != null ? 8 : 0;
        float totalContentWidth = glyphWidth + gap + textWidth;
        float startX = r.X + (r.Width - totalContentWidth) / 2;

        if (glyph != null)
        {
            Theme.Glyph(g, glyph, new RectangleF(startX, r.Y + (r.Height - 16) / 2, 16, 16), fg, kind == ButtonKind.Primary ? 2.2f : 2.0f);
        }

        if (text != null)
        {
            DrawText(g, text, font, fg, new RectangleF(startX + glyphWidth + gap, r.Y, textWidth + 2, r.Height), StringAlignment.Near, StringAlignment.Center);
        }

        if (_keyboardNav && index >= 0 && index == _focusIndex)
        {
            DrawOutline(g, RectangleF.Inflate(r, 3, 3), rad + 3, Theme.Accent, 2);
        }
    }

    private static string FormatSizeOrDash(double mb) => mb < 0 ? "—" : QuotaParser.FormatSize(mb);

    private string CalculateEta(Account a)
    {
        if (double.IsInfinity(a.RemainingMB)) return "never";
        if (a.RemainingMB < 0 || a.RateMBps <= 0.05) return "—";

        double remainingSeconds = (a.RemainingMB - _engine.ThresholdMB) / a.RateMBps - GatewayEndpoints.SafetyMarginSec;
        double minutes = remainingSeconds / 60.0;
        if (minutes <= 0) return "now";
        return minutes >= 90 ? $"{(minutes / 60.0):0.0} h" : $"~{Math.Round(minutes)} min";
    }

    private void ConfirmRemoveAccount(Account a)
    {
        if (ConfirmDialog.Ask(this, "Remove account",
            $"Remove {a.User} from UniGate? Its saved password will be deleted.", "Remove", danger: true))
        {
            if (!_engine.RemoveAccount(a))
            {
                ConfirmDialog.Info(this, "Account in use", "Disconnect or switch away from this account first.");
            }
        }
    }

    private void OpenAddAccount(string? user)
    {
        using var dialog = new AddAccountDialog(_engine, user);
        dialog.ShowDialog(this);
    }

    public void OpenAbout()
    {
        using var dialog = new AboutDialog();
        dialog.ShowDialog(this);
    }

    private PointF MouseToLogical(MouseEventArgs e) => new(e.X / _scale, e.Y / _scale);

    private int FindHitTarget(PointF p)
    {
        for (int i = _hitTargets.Count - 1; i >= 0; i--)
        {
            if (_hitTargets[i].Rect.Contains(p)) return i;
        }
        return -1;
    }

    private bool IsTargetInteractable(int index) =>
        index >= 0 && index < _hitTargets.Count && (_hitTargets[index].ClickAction != null || _hitTargets[index].IsSlider);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = MouseToLogical(e);

        if (_isDraggingSlider)
        {
            UpdateSliderFromX(p.X);
            return;
        }

        int hit = FindHitTarget(p);
        if (hit == _hoverIndex) return;

        _hoverIndex = hit;
        Cursor = IsTargetInteractable(hit) ? Cursors.Hand : Cursors.Default;
        _toolTip.SetToolTip(this, hit >= 0 && _hitTargets[hit].TooltipText != null ? _hitTargets[hit].TooltipText : "");
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;

        _keyboardNav = false;
        _pressedIndex = FindHitTarget(MouseToLogical(e));
        Invalidate();

        if (_pressedIndex >= 0 && _hitTargets[_pressedIndex].IsSlider)
        {
            _isDraggingSlider = true;
            UpdateSliderFromX(MouseToLogical(e).X);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int pressed = _pressedIndex;
        _pressedIndex = -1;
        if (_isDraggingSlider)
        {
            _isDraggingSlider = false;
            _engine.ThresholdMB = _dragThreshold;
            _dragThreshold = -1;
            Invalidate();
            return;
        }

        int hit = FindHitTarget(MouseToLogical(e));
        if (hit >= 0 && hit == pressed)
        {
            if (SystemInformation.IsMenuAnimationEnabled)
            {
                _releasedIndex = hit;
                _releasedAt = Environment.TickCount64;
                _motion.Start();
            }
            _hitTargets[hit].ClickAction?.Invoke();
        }

        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Invalidate();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_rowsBoundingBox.Contains(MouseToLogical(e)))
        {
            _scrollOffset -= e.Delta / 120f * 48;
            Invalidate();
        }
    }

    private void UpdateSliderFromX(float x)
    {
        int val = ThMin + (int)Math.Round((x - _sliderTrackRect.X) / _sliderTrackRect.Width * (ThMax - ThMin) / ThStep) * ThStep;
        _dragThreshold = Math.Clamp(val, ThMin, ThMax);
        Invalidate();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key is Keys.Tab or (Keys.Tab | Keys.Shift))
        {
            int step = key == Keys.Tab ? 1 : -1;
            var interactables = Enumerable.Range(0, _hitTargets.Count).Where(IsTargetInteractable).ToList();
            if (interactables.Count > 0)
            {
                int currentPos = interactables.IndexOf(_focusIndex);
                _focusIndex = interactables[currentPos < 0 ? (step > 0 ? 0 : interactables.Count - 1) : (currentPos + step + interactables.Count) % interactables.Count];
            }
            _keyboardNav = true;
            Invalidate();
            return true;
        }

        if (key is Keys.Enter or Keys.Space && IsTargetInteractable(_focusIndex))
        {
            _hitTargets[_focusIndex].ClickAction?.Invoke();
            return true;
        }

        if (key is Keys.Left or Keys.Right && IsTargetInteractable(_focusIndex) && _hitTargets[_focusIndex].IsSlider)
        {
            _engine.ThresholdMB = Math.Clamp(_engine.ThresholdMB + (key == Keys.Right ? ThStep : -ThStep), ThMin, ThMax);
            Invalidate();
            return true;
        }

        if (key == Keys.Escape)
        {
            Hide();
            return true;
        }

        return base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }
}
