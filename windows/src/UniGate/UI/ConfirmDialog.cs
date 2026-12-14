namespace UniGate.UI;

/// <summary>
/// Dark-themed confirmation and info dialog replacing standard OS message boxes.
/// </summary>
public class ConfirmDialog : DarkDialogForm
{
    private ConfirmDialog(string title, string message, bool isQuestion, string confirmText, bool danger)
    {
        Text = title;
        ClientSize = new Size(420, 210);

        ContentPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, 0, ContentPanel.Height - 1);
            e.Graphics.DrawLine(pen, ContentPanel.Width - 1, 0, ContentPanel.Width - 1, ContentPanel.Height - 1);
            e.Graphics.DrawLine(pen, 0, ContentPanel.Height - 1, ContentPanel.Width - 1, ContentPanel.Height - 1);
        };

        var msg = new Label
        {
            Text = message,
            Left = 24,
            Top = 22,
            Width = 372,
            Height = 76,
            ForeColor = Theme.Text,
            Font = Theme.Pt(10f, false)
        };
        ContentPanel.Controls.Add(msg);

        var ok = CreateThemedButton(confirmText, primary: !danger);
        if (danger)
        {
            ok.BackColor = Theme.RedBg;
            ok.ForeColor = Theme.RedText;
            ok.FlatAppearance.BorderColor = Theme.Hex(0x4B282A);
            ok.FlatAppearance.MouseOverBackColor = Theme.Hex(0x3A1F22);
        }

        if (isQuestion)
        {
            var cancel = CreateThemedButton("Cancel", primary: false);
            cancel.SetBounds(190, 114, 96, 38);
            cancel.DialogResult = DialogResult.Cancel;
            ok.SetBounds(296, 114, 100, 38);
            ok.DialogResult = DialogResult.Yes;
            ContentPanel.Controls.Add(cancel);
            ContentPanel.Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = cancel;
        }
        else
        {
            ok.SetBounds(296, 114, 100, 38);
            ok.DialogResult = DialogResult.OK;
            ContentPanel.Controls.Add(ok);
            AcceptButton = ok;
            CancelButton = ok;
        }
    }

    public static bool Ask(IWin32Window owner, string title, string message, string confirmText = "Confirm", bool danger = false)
    {
        using var dlg = new ConfirmDialog(title, message, isQuestion: true, confirmText, danger);
        return dlg.ShowDialog(owner) == DialogResult.Yes;
    }

    public static void Info(IWin32Window owner, string title, string message)
    {
        using var dlg = new ConfirmDialog(title, message, isQuestion: false, "OK", danger: false);
        dlg.ShowDialog(owner);
    }
}
