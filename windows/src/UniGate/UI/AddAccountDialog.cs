using UniGate.Core;

namespace UniGate.UI;

public class AddAccountDialog : DarkDialogForm
{
    private readonly UniGateEngine _engine;
    private readonly TextBox _user = new();
    private readonly TextBox _pass = new() { UseSystemPasswordChar = true };
    private readonly Label _status = new() { Left = 24, Top = 226, Width = 392, Height = 40 };
    private readonly Button _go;
    private readonly Button _cancel;

    private bool _busy;
    private bool _verified;
    private bool _saveAnyway;

    public AddAccountDialog(UniGateEngine engine, string? prefill = null)
    {
        _engine = engine;
        if (prefill == "") prefill = null;

        Text = prefill == null ? "Add account" : "Update account";
        ClientSize = new Size(440, 422);

        ContentPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, 0, ContentPanel.Height - 1);
            e.Graphics.DrawLine(pen, ContentPanel.Width - 1, 0, ContentPanel.Width - 1, ContentPanel.Height - 1);
            e.Graphics.DrawLine(pen, 0, ContentPanel.Height - 1, ContentPanel.Width - 1, ContentPanel.Height - 1);
        };

        ContentPanel.Controls.Add(new Label
        {
            Text = "Your university Wi-Fi login. UniGate checks it with the gateway and reads the quota before saving.",
            Left = 24,
            Top = 18,
            Width = 392,
            Height = 48,
            ForeColor = Theme.Muted
        });

        ContentPanel.Controls.Add(new Label { Text = "Username", Left = 24, Top = 74, AutoSize = true, Font = Theme.Pt(9.5f, true) });
        CreateFieldPanel(_user, 98);

        ContentPanel.Controls.Add(new Label { Text = "Password", Left = 24, Top = 152, AutoSize = true, Font = Theme.Pt(9.5f, true) });
        var showBtn = new Button
        {
            Text = "Show",
            Dock = DockStyle.Right,
            Width = 60,
            FlatStyle = FlatStyle.Flat,
            ForeColor = Theme.Muted,
            BackColor = Theme.Field,
            Cursor = Cursors.Hand,
            TabStop = false
        };
        showBtn.FlatAppearance.BorderSize = 0;
        showBtn.FlatAppearance.MouseOverBackColor = Theme.Hover;
        showBtn.Click += (_, _) =>
        {
            _pass.UseSystemPasswordChar = !_pass.UseSystemPasswordChar;
            showBtn.Text = _pass.UseSystemPasswordChar ? "Show" : "Hide";
        };
        CreateFieldPanel(_pass, 176).Controls.Add(showBtn);

        ContentPanel.Controls.Add(_status);
        ContentPanel.Controls.Add(new Label
        {
            Text = "Encrypted with Windows DPAPI. Only your Windows user on this PC can read it.",
            Left = 24,
            Top = 268,
            Width = 392,
            Height = 44,
            ForeColor = Theme.Muted,
            Font = Theme.Pt(8.5f, false)
        });

        _cancel = CreateThemedButton("Cancel", primary: false);
        _cancel.SetBounds(160, 318, 96, 40);
        _cancel.DialogResult = DialogResult.Cancel;

        _go = CreateThemedButton("Check and save", primary: true);
        _go.SetBounds(266, 318, 150, 40);
        _go.Click += (_, _) => HandleSaveClick();

        ContentPanel.Controls.Add(_cancel);
        ContentPanel.Controls.Add(_go);
        AcceptButton = _go;
        CancelButton = _cancel;

        _user.Text = prefill ?? "";
        _user.TextChanged += (_, _) => ResetState();
        _pass.TextChanged += (_, _) => ResetState();
        ActiveControl = prefill == null ? _user : _pass;
    }

    private Panel CreateFieldPanel(TextBox t, int top)
    {
        var p = new Panel { Left = 24, Top = top, Width = 392, Height = 40, BackColor = Theme.Field, Padding = new Padding(12, 11, 4, 0) };
        t.BorderStyle = BorderStyle.None;
        t.BackColor = Theme.Field;
        t.ForeColor = Theme.Text;
        t.Dock = DockStyle.Fill;
        p.Controls.Add(t);
        p.Paint += (_, e) =>
        {
            using var pen = new Pen(t.Focused ? Theme.Accent : Theme.GhostLine);
            e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
        };
        t.Enter += (_, _) => p.Invalidate();
        t.Leave += (_, _) => p.Invalidate();
        ContentPanel.Controls.Add(p);
        return p;
    }

    private void SetStatus(string text, Color c)
    {
        _status.Text = text;
        _status.ForeColor = c;
    }

    private void ResetState()
    {
        if (_busy) return;
        _verified = _saveAnyway = false;
        _go.Text = "Check and save";
        SetStatus("", Theme.Muted);
    }

    private void HandleSaveClick()
    {
        if (_busy) return;
        if (_verified)
        {
            DialogResult = DialogResult.OK;
            return;
        }

        string u = _user.Text.Trim();
        string p = _pass.Text;
        if (string.IsNullOrEmpty(u) || string.IsNullOrEmpty(p))
        {
            SetStatus("Enter both username and password.", Theme.RedText);
            return;
        }

        if (_saveAnyway)
        {
            _engine.AddOrUpdateAccount(u, p);
            DialogResult = DialogResult.OK;
            return;
        }

        _busy = true;
        _go.Text = "Checking…";
        _go.Enabled = _user.Enabled = _pass.Enabled = false;
        SetStatus("Logging in to the user portal and reading quota…", Theme.ChipText);

        _engine.VerifyAccount(u, p, (ok, info) =>
        {
            if (IsDisposed) return;
            _busy = false;
            _go.Text = "Check and save";
            _go.Enabled = _user.Enabled = _pass.Enabled = true;

            if (ok)
            {
                _engine.AddOrUpdateAccount(u, p);
                _verified = true;
                _go.Text = "Done";
                SetStatus($"✓  Login works · {info}", Theme.Accent);
            }
            else if (info.Contains("login rejected", StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("Login rejected. Check your username and password.", Theme.RedText);
            }
            else
            {
                _saveAnyway = true;
                _go.Text = "Save anyway";
                SetStatus($"Couldn't check it ({info}). Are you on the university Wi-Fi?", Theme.AmberText);
            }
        });
    }
}
