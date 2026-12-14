using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;

namespace UniGate.UI;

/// <summary>
/// About and Licenses dialog showcasing Karo branding, version info, MIT license, and third-party notices.
/// </summary>
public class AboutDialog : DarkDialogForm
{
    private enum TabKind { Overview, License, ThirdParty }

    private const string RepoUrl = "https://github.com/Its-Karo/UniGate";
    private TabKind _activeTab = TabKind.Overview;
    private readonly Panel _heroPanel;
    private readonly Panel _tabBar;
    private readonly Panel _overviewBody;
    private readonly TextBox _licenseBox;

    private static readonly string MitLicenseText = """
        MIT License

        Copyright (c) 2026 Karo

        Permission is hereby granted, free of charge, to any person obtaining a copy
        of this software and associated documentation files (the "Software"), to deal
        in the Software without restriction, including without limitation the rights
        to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
        copies of the Software, and to permit persons to whom the Software is
        furnished to do so, subject to the following conditions:

        The above copyright notice and this permission notice shall be included in all
        copies or substantial portions of the Software.

        THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
        IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
        FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
        AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
        LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
        OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
        SOFTWARE.
        """;

    private static readonly string ThirdPartyText = """
        UniGate (by Karo) uses the following open-source technologies:

        • .NET 10 & .NET Windows Desktop Runtime
          License: MIT License — Microsoft Corporation

        • xUnit.net (Automated Unit Test Suite)
          License: Apache License 2.0 — .NET Foundation

        • Cross-Platform Sibling Clients (Repository):
          - Android: Jetpack Compose, Material 3, AndroidX Security Crypto,
            OkHttp, Kotlinx Coroutines (Apache License 2.0)
          - Apple (iOS & macOS): SwiftUI & Foundation (Apple SDK)
          - Linux: Python 3 & Tkinter (PSF License)
        """;

    public AboutDialog()
    {
        Text = "About UniGate";
        ClientSize = new Size(540, 572);

        ContentPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, 0, ContentPanel.Height - 1);
            e.Graphics.DrawLine(pen, ContentPanel.Width - 1, 0, ContentPanel.Width - 1, ContentPanel.Height - 1);
            e.Graphics.DrawLine(pen, 0, ContentPanel.Height - 1, ContentPanel.Width - 1, ContentPanel.Height - 1);
        };

        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2.0.0";

        _heroPanel = new Panel { Left = 22, Top = 18, Width = 496, Height = 128, BackColor = Theme.Card };
        _heroPanel.Paint += (_, e) => PaintHero(_heroPanel, e.Graphics, version);

        _tabBar = new Panel { Left = 22, Top = 158, Width = 496, Height = 36, BackColor = Theme.Card };
        _tabBar.Paint += (_, e) => PaintTabs(e.Graphics);
        _tabBar.MouseClick += (_, e) =>
        {
            int idx = Math.Clamp(e.X * 3 / _tabBar.Width, 0, 2);
            SwitchTab((TabKind)idx);
        };
        _tabBar.Cursor = Cursors.Hand;

        _overviewBody = new Panel { Left = 22, Top = 206, Width = 496, Height = 256, BackColor = Theme.Row };
        _overviewBody.Paint += (_, e) => PaintCardBorder(_overviewBody, e.Graphics);
        BuildOverviewControls();

        _licenseBox = new TextBox
        {
            Left = 22,
            Top = 206,
            Width = 496,
            Height = 256,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.Field,
            ForeColor = Theme.ChipText,
            Font = new Font("Consolas", 9f),
            Visible = false,
            TabStop = false
        };

        var closeBtn = CreateThemedButton("Close", primary: true);
        closeBtn.SetBounds(408, 476, 110, 38);
        closeBtn.DialogResult = DialogResult.OK;

        var copyBtn = CreateThemedButton("Copy License", primary: false);
        copyBtn.SetBounds(22, 476, 126, 38);
        copyBtn.Click += (_, _) =>
        {
            Clipboard.SetText(MitLicenseText);
            copyBtn.Text = "Copied ✓";
        };

        ContentPanel.Controls.Add(_heroPanel);
        ContentPanel.Controls.Add(_tabBar);
        ContentPanel.Controls.Add(_overviewBody);
        ContentPanel.Controls.Add(_licenseBox);
        ContentPanel.Controls.Add(copyBtn);
        ContentPanel.Controls.Add(closeBtn);
        AcceptButton = closeBtn;
        CancelButton = closeBtn;
    }

    private void BuildOverviewControls()
    {
        _overviewBody.Controls.Add(new Label
        {
            Text = "UniGate is a fast, lightweight campus Wi-Fi and quota manager designed for the Urmia University gateway.",
            Left = 18,
            Top = 14,
            Width = 460,
            Height = 48,
            ForeColor = Theme.Text,
            Font = Theme.Pt(9.5f, false)
        });

        AddInfoRow("Creator", "Karo", 72);
        AddInfoRow("License", "MIT License (Open Source)", 102);
        AddInfoRow("Credential Storage", "Windows DPAPI (Current User)", 132);
        AddInfoRow("Platform", $".NET {Environment.Version.Major} Windows Desktop (x64)", 162);

        var repoLink = new LinkLabel
        {
            Text = "Project Repository & Releases (GitHub)",
            UseMnemonic = false,
            Left = 18,
            Top = 204,
            AutoSize = true,
            LinkColor = Theme.Accent,
            ActiveLinkColor = Theme.AccentHot,
            VisitedLinkColor = Theme.Accent,
            Font = Theme.Pt(9.5f, true)
        };
        repoLink.LinkClicked += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(RepoUrl) { UseShellExecute = true }); }
            catch { }
        };
        _overviewBody.Controls.Add(repoLink);
    }

    private void AddInfoRow(string label, string value, int top)
    {
        _overviewBody.Controls.Add(new Label
        {
            Text = label,
            Left = 18,
            Top = top,
            Width = 150,
            Height = 22,
            ForeColor = Theme.Muted,
            Font = Theme.Pt(9.2f, false)
        });
        _overviewBody.Controls.Add(new Label
        {
            Text = value,
            Left = 172,
            Top = top,
            Width = 304,
            Height = 22,
            ForeColor = Theme.Text,
            Font = Theme.Pt(9.2f, true)
        });
    }

    private void SwitchTab(TabKind tab)
    {
        _activeTab = tab;
        _tabBar.Invalidate();
        if (tab == TabKind.Overview)
        {
            _overviewBody.Visible = true;
            _licenseBox.Visible = false;
        }
        else
        {
            _overviewBody.Visible = false;
            _licenseBox.Text = tab == TabKind.License ? MitLicenseText : ThirdPartyText;
            _licenseBox.SelectionLength = 0;
            _licenseBox.Visible = true;
        }
    }

    private static void PaintCardBorder(Control c, Graphics g)
    {
        using var pen = new Pen(Theme.Border, 1f);
        g.DrawRectangle(pen, 0, 0, c.Width - 1, c.Height - 1);
    }

    private static void PaintHero(Panel panel, Graphics g, string version)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, panel.Width - 1, panel.Height - 1), 12))
        using (var bg = new SolidBrush(Theme.Row))
        using (var border = new Pen(Theme.Border, 1f))
        {
            g.FillPath(bg, path);
            g.DrawPath(border, path);
        }

        float scale = panel.DeviceDpi / 96f;
        float iconSize = 62 * scale;
        float iconY = (panel.Height - iconSize) / 2f;
        Theme.Glyph(g, "logo", new RectangleF(20 * scale, iconY, iconSize, iconSize), Theme.Accent, 1.4f);

        float textX = 20 * scale + iconSize + 18 * scale;
        using var titleFont = Theme.Pt(16f, true);
        using var subFont = Theme.Pt(9.5f, false);
        using var chipFont = Theme.Pt(8.5f, true);
        using var textBrush = new SolidBrush(Theme.Text);
        using var mutedBrush = new SolidBrush(Theme.Muted);
        using var accentBrush = new SolidBrush(Theme.Accent);

        g.DrawString("UniGate", titleFont, textBrush, textX, 16 * scale);

        string badgeText = $"v{version}  ·  by Karo";
        var badgeSize = g.MeasureString(badgeText, chipFont);
        var badgeRect = new RectangleF(textX, 48 * scale, badgeSize.Width + 16 * scale, 22 * scale);
        using (var pill = Theme.Round(badgeRect, 11 * scale))
        using (var pillBg = new SolidBrush(Theme.AccentSoft))
        {
            g.FillPath(pillBg, pill);
        }
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(badgeText, chipFont, accentBrush, badgeRect, sf);

        g.DrawString("University Internet Gateway & Quota Manager", subFont, mutedBrush, textX, 80 * scale);
    }

    private void PaintTabs(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        string[] titles = { "Overview", "MIT License", "Third-Party" };
        float tabW = _tabBar.Width / 3f;
        using var activeBg = new SolidBrush(Theme.RowOn);
        using var idleBg = new SolidBrush(Theme.Field);
        using var borderPen = new Pen(Theme.Border, 1f);
        using var activeBorder = new Pen(Theme.Accent, 1.5f);
        using var activeText = new SolidBrush(Theme.Accent);
        using var mutedText = new SolidBrush(Theme.Muted);
        using var font = Theme.Pt(9.5f, true);
        var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        for (int i = 0; i < 3; i++)
        {
            bool active = (int)_activeTab == i;
            var r = new RectangleF(i * tabW + (i > 0 ? 4 : 0), 1, tabW - (i is 0 or 2 ? 4 : 8), _tabBar.Height - 2);
            using var path = Theme.Round(r, 8);
            g.FillPath(active ? activeBg : idleBg, path);
            g.DrawPath(active ? activeBorder : borderPen, path);
            g.DrawString(titles[i], font, active ? activeText : mutedText, r, sf);
        }
    }
}
