// SPDX-License-Identifier: AGPL-3.0-or-later
// Copyright (C) 2026 Danilo De Simone, Dino Apicella
namespace Concilium;

/// <summary>«Informazioni su Concilium»: che cos'è, un ringraziamento e il pulsante per le donazioni.</summary>
sealed class AboutForm : KitDialog
{
    /// <summary>Indirizzo della pagina delle donazioni. Se lo svuoti, il pulsante non fa nulla.</summary>
    public const string DonateUrl = "https://ko-fi.com/kimi1985";

    public AboutForm() : base(L("Informazioni su Concilium"))
    {
        var body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(26, 24, 26, 10) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var title = new Label { Text = "Concilium", Tag = "head", AutoSize = true, Margin = new Padding(0, 0, 0, 0) };
        title.Font = new Font(Font.FontFamily, 18f, FontStyle.Bold);
        var ver = new Label { Text = LF("Versione {0}", Program.Version), Tag = "muted", AutoSize = true, Margin = new Padding(0, 0, 0, 0), Anchor = AnchorStyles.Left };
        var verRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 0, 0, 2), Tag = "plain" };
        verRow.Controls.Add(ver);
        verRow.Controls.Add(new EuFlag { Anchor = AnchorStyles.Left });
        var lic = new Label { Text = L("Licenza: AGPL-3.0-or-later"), Tag = "muted", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 2) };
        var by = new Label { Text = "© 2026 Danilo De Simone, Dino Apicella", Tag = "muted", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 2) };
        var ai = new Label { Text = L("Sviluppato con l'ausilio dell'IA"), Tag = "muted", AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 0, 0, 14) };
        var about = new Label
        {
            Text = L("Concilium è nato come il nostro spazio personale per comunicare, condividere e restare sempre in contatto tra amici. Vedendolo crescere, ci siamo convinti del suo potenziale e abbiamo deciso di donarlo al resto del mondo. Libero e gratuito, senza account e senza server, per restare vicini a chi conta davvero."),
            AutoSize = true, MaximumSize = new Size(440, 0), UseMnemonic = false, Margin = new Padding(0, 0, 0, 14)
        };
        var thanks = new Label
        {
            Text = L("Ogni donazione ci aiuterà ad aggiungere le tante nuove funzioni che abbiamo già in mente. Grazie di cuore a chi vorrà sostenerci."),
            AutoSize = true, MaximumSize = new Size(440, 0), UseMnemonic = false, Margin = new Padding(0, 0, 0, 6)
        };
        thanks.Font = new Font(Font, FontStyle.Italic);
        body.Controls.Add(title);
        body.Controls.Add(verRow);
        body.Controls.Add(lic);
        body.Controls.Add(by);
        body.Controls.Add(ai);
        body.Controls.Add(about);
        body.Controls.Add(thanks);

        var donate = new ToolIcon(-1) { Caption = L("Dona"), Primary = true };
        donate.Click += (_, _) =>
        {
            if (DonateUrl.Length == 0) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(DonateUrl) { UseShellExecute = true }); } catch { }
        };
        var close = new ToolIcon(-1) { Caption = L("Chiudi"), Result = DialogResult.Cancel };
        AcceptItem = close; CancelItem = close;
        var legal = new ToolIcon(-1) { Caption = L("Licenza…") };
        legal.Click += (_, _) => { using var f = new LegalForm(0); f.ShowDialog(this); };
        Build(body, Band(close, legal, donate), 380);
    }
}

/// <summary>
/// La licenza di Concilium (AGPL-3.0-or-later) e gli avvisi di terze parti: i testi sono incorporati nell'exe, così viaggiano sempre con il programma.
/// Si sceglie il documento da un elenco.
/// </summary>
sealed class LegalForm : KitDialog
{
    // (nome mostrato, risorsa incorporata)
    static readonly (string Name, string Res)[] Docs =
    {
        ("AGPL-3.0-or-later", "LICENSE.txt"),
        ("", "THIRD-PARTY-NOTICES.md"),                    // il nome si traduce a runtime
        (".NET runtime: LICENSE", "dotnet-LICENSE.txt"),
        (".NET runtime: THIRD-PARTY-NOTICES", "dotnet-THIRD-PARTY-NOTICES.txt"),
    };

    readonly TextBox _box;

    /// <param name="start">0 = licenza di Concilium, 1 = avvisi di terze parti, 2-3 = licenze del runtime .NET.</param>
    public LegalForm(int start) : base(L("Licenza e avvisi"))
    {
        var body = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Padding = new Padding(16, 16, 16, 8) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var pick = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 640, Margin = new Padding(0, 0, 0, 8) };
        pick.Items.Add(L("Licenza di Concilium") + " (AGPL-3.0-or-later)");
        pick.Items.Add(L("Avvisi di terze parti"));
        pick.Items.Add(Docs[2].Name);
        pick.Items.Add(Docs[3].Name);
        _box = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, MaxLength = int.MaxValue,
            Font = new Font("Consolas", 9f), Size = new Size(640, 400), TabStop = true, BorderStyle = BorderStyle.FixedSingle
        };
        pick.SelectedIndexChanged += (_, _) => ShowDoc(pick.SelectedIndex);
        body.Controls.Add(pick);
        body.Controls.Add(_box);
        pick.SelectedIndex = Math.Clamp(start, 0, Docs.Length - 1);
        var close = new ToolIcon(-1) { Caption = L("Chiudi"), Result = DialogResult.Cancel };
        AcceptItem = close; CancelItem = close;
        Build(body, Band(close), 680);
    }

    void ShowDoc(int i)
    {
        string text;
        try
        {
            using var s = typeof(LegalForm).Assembly.GetManifestResourceStream(Docs[i].Res);
            if (s == null) text = L("Testo non disponibile.");
            else { using var r = new StreamReader(s, System.Text.Encoding.UTF8); text = r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n"); }
        }
        catch { text = L("Testo non disponibile."); }
        _box.Text = text;
        _box.Select(0, 0);
    }
}
