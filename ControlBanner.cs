// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>Barra rossa sempre in primo piano su chi condivide mentre qualcuno controlla il suo PC: non si può non vederla.</summary>
sealed class ControlBanner : Form
{
    readonly Label _text = new();
    readonly Button _revoke = new();
    public event Action? RevokeClicked;

    public ControlBanner()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.FromArgb(0xB7, 0x1C, 0x1C);
        Font = Loc.UiFont(10f, FontStyle.Bold);
        Size = new Size(680, 38);

        _text.ForeColor = Color.White;
        _text.SetBounds(14, 0, 520, 38);
        _text.TextAlign = ContentAlignment.MiddleLeft;
        _text.AutoEllipsis = true;

        _revoke.Text = L("Revoca") + "  (Ctrl+Alt+R)";
        _revoke.SetBounds(540, 4, 130, 30);
        _revoke.FlatStyle = FlatStyle.Flat;
        _revoke.BackColor = Color.White;
        _revoke.ForeColor = Color.FromArgb(0xB7, 0x1C, 0x1C);
        _revoke.FlatAppearance.BorderSize = 0;
        _revoke.Font = Loc.UiFont(8.5f, FontStyle.Bold);
        _revoke.Cursor = Cursors.Hand;
        _revoke.Click += (_, _) => RevokeClicked?.Invoke();

        Controls.AddRange(new Control[] { _text, _revoke });
        var wa = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(wa.X + (wa.Width - Width) / 2, wa.Y + 6);
    }

    /// <summary>Si affianca alla barra rossa della condivisione (subito a destra, alla stessa altezza); se non c'è posto, all'estremo destro dello schermo.</summary>
    public void PlaceNear(Rectangle hud)
    {
        var wa = Screen.FromRectangle(hud).WorkingArea;
        int x = hud.Right + 6;
        if (x + Width > wa.Right) x = wa.Right - Width;
        int y = Math.Max(wa.Top + 2, hud.Top + 2);
        if (Location.X != x || Location.Y != y) Location = new Point(x, y);
    }

    protected override bool ShowWithoutActivation => true;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ShareBadge.Exclude(Handle);   // chi controlla non deve vedere questo avviso dentro il video che riceve
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80 | 0x08000000;   // finestra strumenti, senza attivazione
            return cp;
        }
    }

    public void SetState(string name, bool paused)
    {
        string normal = LF("{0} sta controllando il tuo PC (mouse e tastiera)", name);
        string pausedText = LF("In pausa: stai usando il mouse · {0} riprende tra pochi secondi", name);
        _text.Text = paused ? pausedText : normal;
        // larghezza fissa sul più lungo dei due testi: il tasto di revoca non si sposta quando il testo cambia
        int tw = Math.Max(TextRenderer.MeasureText(normal, Font).Width, TextRenderer.MeasureText(pausedText, Font).Width) + 6;
        int bw = TextRenderer.MeasureText(_revoke.Text, _revoke.Font).Width + 24;
        _text.SetBounds(12, 0, tw, 38);
        _revoke.SetBounds(12 + tw + 10, 4, bw, 30);
        int w = 12 + tw + 10 + bw + 8;
        if (Width != w) Width = w;
    }
}
