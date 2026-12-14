using System.Drawing.Drawing2D;

namespace UniGate.UI;

/// <summary>
/// Borderless dark dialog base with a custom draggable title bar and DWM drop shadow/rounded corners.
/// </summary>
public class DarkDialogForm : Form
{
    private const int HeaderHeight = 40;
    private readonly Panel _header;
    protected readonly Panel ContentPanel;
    private bool _closeHot;
    private Rectangle _closeRect;

    public DarkDialogForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        Font = Theme.Pt(10f, false);
        DoubleBuffered = true;

        _header = new Panel
        {
            Dock = DockStyle.Top,
            Height = HeaderHeight,
            BackColor = Theme.TitleBg,
            Cursor = Cursors.Default
        };
        _header.Paint += PaintHeader;
        _header.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && !_closeRect.Contains(e.Location))
            {
                Theme.BeginDragMove(Handle);
            }
        };
        _header.MouseMove += (_, e) =>
        {
            bool hot = _closeRect.Contains(e.Location);
            if (hot != _closeHot)
            {
                _closeHot = hot;
                _header.Cursor = hot ? Cursors.Hand : Cursors.Default;
                _header.Invalidate(_closeRect);
            }
        };
        _header.MouseLeave += (_, _) =>
        {
            if (_closeHot)
            {
                _closeHot = false;
                _header.Cursor = Cursors.Default;
                _header.Invalidate(_closeRect);
            }
        };
        _header.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _closeRect.Contains(e.Location))
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        };

        ContentPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Theme.Card,
            Padding = new Padding(1, 0, 1, 1)
        };

        Controls.Add(ContentPanel);
        Controls.Add(_header);
        ResumeLayout(false);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(Handle, refreshFrame: false);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg is 0x0085 /* WM_NCPAINT */ or 0x00AE /* WM_NCUAHDRAWCAPTION */ or 0x00AF /* WM_NCUAHDRAWFRAME */)
        {
            m.Result = IntPtr.Zero;
            return;
        }
        if (m.Msg == 0x0086 /* WM_NCACTIVATE */)
        {
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        _header.Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Border, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    private void PaintHeader(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        float scale = DeviceDpi / 96f;
        int h = _header.Height;
        int w = _header.Width;

        // 1px outer border top/left/right + bottom hairline
        using (var borderPen = new Pen(Theme.Border, 1f))
        {
            g.DrawLine(borderPen, 0, 0, w - 1, 0);
            g.DrawLine(borderPen, 0, 0, 0, h - 1);
            g.DrawLine(borderPen, w - 1, 0, w - 1, h - 1);
            g.DrawLine(borderPen, 0, h - 1, w - 1, h - 1);
        }

        int iconSize = (int)(18 * scale);
        int padX = (int)(14 * scale);
        Theme.Glyph(g, "logo", new RectangleF(padX, (h - iconSize) / 2f, iconSize, iconSize), Theme.Accent, 1.3f);

        using var titleFont = Theme.Pt(9.5f, true);
        using var titleBrush = new SolidBrush(Theme.Text);
        var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        int btnW = (int)(42 * scale);
        g.DrawString(Text, titleFont, titleBrush,
            new RectangleF(padX + iconSize + (int)(10 * scale), 0, w - padX - iconSize - btnW - (int)(16 * scale), h), sf);

        _closeRect = new Rectangle(w - btnW - 1, 1, btnW, h - 2);
        if (_closeHot)
        {
            using var hoverBrush = new SolidBrush(Theme.RedBg);
            g.FillRectangle(hoverBrush, _closeRect);
        }

        float glyphSize = 14 * scale;
        var glyphRect = new RectangleF(
            _closeRect.X + (_closeRect.Width - glyphSize) / 2f,
            _closeRect.Y + (_closeRect.Height - glyphSize) / 2f,
            glyphSize, glyphSize);
        Theme.Glyph(g, "close", glyphRect, _closeHot ? Theme.RedText : Theme.Muted, 1.7f);
    }

    protected static Button CreateThemedButton(string text, bool primary)
    {
        var b = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = Theme.Pt(10f, true),
            BackColor = primary ? Theme.Accent : Theme.Ghost,
            ForeColor = primary ? Theme.Ink : Theme.Text
        };
        b.FlatAppearance.BorderColor = primary ? Theme.Accent : Theme.GhostLine;
        b.FlatAppearance.MouseOverBackColor = primary ? Theme.AccentHot : Theme.Hover;
        return b;
    }
}
