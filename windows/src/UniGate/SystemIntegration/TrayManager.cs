using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using UniGate.Core;
using UniGate.Network;
using UniGate.UI;

namespace UniGate.SystemIntegration;

public class TrayManager : IDisposable
{
    private readonly UniGateEngine _engine;
    private readonly Action _onOpenRequested;
    private readonly Action _onExitRequested;

    private readonly NotifyIcon _trayIcon;
    private Color _lastDotColor = Color.Empty;

    public TrayManager(UniGateEngine engine, Action onOpenRequested, Action onAboutRequested, Action onExitRequested)
    {
        _engine = engine;
        _onOpenRequested = onOpenRequested;
        _onExitRequested = onExitRequested;

        var menu = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()),
            ForeColor = Theme.Text,
            BackColor = Theme.Card
        };

        menu.Items.Add("Open", null, (_, _) => _onOpenRequested());
        var connect = menu.Items.Add("Smart connect", null, (_, _) => _engine.Run("Finding account…", _engine.SmartConnect));
        var disconnect = menu.Items.Add("Disconnect", null, (_, _) => _engine.Run("Disconnecting…", _engine.Disconnect));
        menu.Opening += (_, _) =>
        {
            connect.Enabled = _engine.Operation == null && _engine.GetAccountsSnapshot().Length > 0;
            disconnect.Enabled = _engine.Operation == null && _engine.ActiveAccount != null;
        };
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("About UniGate", null, (_, _) => onAboutRequested());
        menu.Items.Add("Exit", null, (_, _) => _onExitRequested());

        _trayIcon = new NotifyIcon
        {
            ContextMenuStrip = menu,
            Visible = true,
            Icon = CreateDotIcon(Color.Gray),
            Text = "UniGate · by Karo"
        };

        _trayIcon.DoubleClick += (_, _) => _onOpenRequested();

        _engine.StateChanged += UpdateTrayState;
        _engine.NotificationRequested += (text, balloon) =>
        {
            if (balloon && !Application.OpenForms.Cast<Form>().Any(f => f.Visible))
            {
                _trayIcon.ShowBalloonTip(3000, "UniGate", text, _engine.Problem != null ? ToolTipIcon.Warning : ToolTipIcon.Info);
            }
        };

        UpdateTrayState();
    }

    public void UpdateTrayState()
    {
        var cur = _engine.ActiveAccount;
        var accounts = _engine.GetAccountsSnapshot();

        double totalRemaining = 0;
        foreach (var a in accounts)
        {
            if (a.RemainingMB > 0) totalRemaining += a.RemainingMB;
        }

        var color = _engine.Operation != null || _engine.Problem != null || cur?.QuotaError == true ? Theme.Amber : cur == null ? Theme.Red
            : (cur.RemainingMB >= 0 && cur.RemainingMB < _engine.ThresholdMB * 2 ? Theme.Amber : Theme.Accent);

        if (color != _lastDotColor)
        {
            var old = _trayIcon.Icon;
            _trayIcon.Icon = CreateDotIcon(color);
            old?.Dispose();
            _lastDotColor = color;
        }

        string tip = cur == null
            ? "UniGate - not connected"
            : $"UniGate - {cur.User}: {QuotaParser.FormatSize(cur.RemainingMB)} | total {QuotaParser.FormatSize(totalRemaining)}";

        tip = _engine.Operation ?? _engine.Problem ?? (cur?.QuotaError == true ? "Connected · Quota stale" : tip);
        _trayIcon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    private static Icon CreateDotIcon(Color c)
    {
        using var bmp = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bmp))
        using (var b = new SolidBrush(c))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(b, 1, 1, 14, 14);
        }

        IntPtr hIcon = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(hIcon).Clone();
        DestroyIcon(hIcon);
        return icon;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr h);

    public void Dispose()
    {
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
    }
}
