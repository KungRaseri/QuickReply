using System.Drawing.Drawing2D;
using System.Net;

namespace QuickReply;

public class SignatureEditorForm : Form
{
    private readonly SignatureService _signatures;

    private string _currentFormat;
    private TextBox _sourceEditor = null!;
    private CardPanel _editorCard = null!;
    private WebBrowser _preview = null!;
    private CardPanel _previewCard = null!;
    private ActionButton _saveButton = null!;
    private ActionButton _cancelButton = null!;
    private ActionButton _insertImageButton = null!;
    private ActionButton _resetButton = null!;
    private ActionButton _templateButton = null!;
    private Label _statusLabel = null!;
    private Label _safetyLabel = null!;
    private Label _editorLabel = null!;
    private Label _subtitleLabel = null!;
    private ChipButton _htmlFormatBtn = null!;
    private ChipButton _mdFormatBtn = null!;
    private ChipButton _plainFormatBtn = null!;
    private bool _isDirty;
    private bool _previewReady; // true once the WebBrowser document is initialised

    public SignatureEditorForm(SignatureService signatures)
    {
        _signatures = signatures;
        _currentFormat = _signatures.Format;
        InitializeUi();

        _sourceEditor.Text = _signatures.GetHtml();
        _isDirty = false;
        UpdateStatus();
        UpdateSafetyBanner();

        // Defer the initial preview until the WebBrowser handle is ready.
        Shown += (_, _) => UpdatePreview();
    }

    private void UpdateSafetyBanner()
    {
        if (_currentFormat == "plaintext")
        {
            _safetyLabel.Text = "Plain text signatures are always safe (no scripts, tags, or links to sanitize).";
            _safetyLabel.ForeColor = Theme.Success;
            return;
        }

        var htmlToInspect = _currentFormat == "markdown"
            ? MarkdownConverter.ToHtml(_sourceEditor.Text)
            : _sourceEditor.Text;

        var warnings = HtmlSanitizer.Inspect(htmlToInspect);
        if (warnings.Count == 0)
        {
            _safetyLabel.Text = _currentFormat == "markdown"
                ? "Safe mode is on. Markdown is converted to HTML and sanitized before paste (scripts, event handlers, javascript: URLs are stripped)."
                : "Safe mode is on. Signature HTML is sanitized before paste (scripts, event handlers, javascript: URLs are stripped).";
            _safetyLabel.ForeColor = Theme.Success;
            return;
        }
        _safetyLabel.Text = "Sanitizer will modify this signature on paste: " + string.Join("  ·  ", warnings);
        _safetyLabel.ForeColor = Theme.AccentSoft;
    }

    private void InitializeUi()
    {
        SuspendLayout();

        Text = "QuickReply - Signature";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        KeyPreview = true;
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.75f);
        ClientSize = new Size(960, 620);
        DoubleBuffered = true;

        const int pad = 24;
        var inner = ClientSize.Width - pad * 2;
        var paneWidth = (inner - 24) / 2;

        // ── Header ────────────────────────────────────────────────────────
        var titleLabel = new Label
        {
            Text = "Signature",
            Font = Theme.H1(),
            ForeColor = Theme.Text,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(pad, 20)
        };
        _subtitleLabel = new Label
        {
            Text = FormatSubtitle(),
            Font = Theme.Subtitle(),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(pad + 2, 50)
        };

        // ── Format selector ───────────────────────────────────────────────
        var formatLabel = new Label
        {
            Text = "FORMAT",
            Font = Theme.Caps(),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(pad, 84)
        };

        _htmlFormatBtn = MakeFormatChip("HTML", new Point(pad, 100), "html");
        _mdFormatBtn   = MakeFormatChip("Markdown", new Point(pad + _htmlFormatBtn.Width + 6, 100), "markdown");
        _plainFormatBtn = MakeFormatChip("Plain text", new Point(pad + _htmlFormatBtn.Width + 6 + _mdFormatBtn.Width + 6, 100), "plaintext");
        SyncFormatChips();

        // ── Toolbar ───────────────────────────────────────────────────────
        _insertImageButton = new ActionButton
        {
            Text = "Insert image...",
            Style = ActionButtonStyle.Secondary,
            Size = new Size(130, 30),
            Location = new Point(pad, 138),
            BackColor = Theme.Bg
        };
        _insertImageButton.Click += (_, _) => InsertImageFromFile();

        _templateButton = new ActionButton
        {
            Text = "Templates...",
            Style = ActionButtonStyle.Secondary,
            Size = new Size(120, 30),
            Location = new Point(pad + 138, 138),
            BackColor = Theme.Bg
        };
        _templateButton.Click += (_, _) => ShowTemplateMenu();

        _resetButton = new ActionButton
        {
            Text = "Reset to default",
            Style = ActionButtonStyle.Ghost,
            Size = new Size(140, 30),
            Location = new Point(pad + 266, 138),
            BackColor = Theme.Bg
        };
        _resetButton.Click += (_, _) =>
        {
            var choice = MessageBox.Show(this,
                "Replace the current signature with the default template?\n\nThis cannot be undone (unless you cancel without saving).",
                "QuickReply",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (choice == DialogResult.Yes)
            {
                _sourceEditor.Text = SignatureService.DefaultTemplateForFormat(_currentFormat);
            }
        };

        SyncToolbarForFormat();

        // ── Editor pane ───────────────────────────────────────────────────
        _editorLabel = new Label
        {
            Text = FormatEditorLabel(),
            Font = Theme.Caps(),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(pad, 178)
        };
        _editorCard = new CardPanel
        {
            Location = new Point(pad, 198),
            Size = new Size(paneWidth, 322),
            FillColor = Theme.BgRaised,
            BorderColor = Theme.Border,
            BackColor = Theme.Bg
        };
        _sourceEditor = new TextBox
        {
            Multiline = true,
            AcceptsReturn = true,
            AcceptsTab = true,
            ScrollBars = ScrollBars.Vertical,
            WordWrap = false,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.BgRaised,
            ForeColor = Theme.Text,
            Font = new Font("Consolas", 10f),
            Location = new Point(12, 10),
            Size = new Size(_editorCard.Width - 24, _editorCard.Height - 20)
        };
        _sourceEditor.TextChanged += (_, _) =>
        {
            _isDirty = true;
            UpdatePreview();
            UpdateStatus();
            UpdateSafetyBanner();
        };
        _sourceEditor.GotFocus  += (_, _) => { _editorCard.IsFocused = true;  _editorCard.Invalidate(); };
        _sourceEditor.LostFocus += (_, _) => { _editorCard.IsFocused = false; _editorCard.Invalidate(); };
        _editorCard.Controls.Add(_sourceEditor);

        // ── Preview pane ──────────────────────────────────────────────────
        var previewLabel = new Label
        {
            Text = "PREVIEW",
            Font = Theme.Caps(),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(pad + paneWidth + 24, 178)
        };
        _previewCard = new CardPanel
        {
            Location = new Point(pad + paneWidth + 24, 198),
            Size = new Size(paneWidth, 322),
            FillColor = Color.White,
            BorderColor = Theme.Border,
            BackColor = Theme.Bg
        };
        _preview = new WebBrowser
        {
            Location = new Point(4, 4),
            Size = new Size(_previewCard.Width - 8, _previewCard.Height - 8),
            AllowNavigation = false,
            ScriptErrorsSuppressed = true,
            IsWebBrowserContextMenuEnabled = false,
            WebBrowserShortcutsEnabled = false,
            AllowWebBrowserDrop = false
        };
        _previewCard.Controls.Add(_preview);

        // ── Footer ────────────────────────────────────────────────────────
        _safetyLabel = new Label
        {
            Text = "Safe mode is on. Signature HTML is sanitized before paste (scripts, event handlers, javascript: URLs are stripped).",
            Font = Theme.Status(),
            ForeColor = Theme.Success,
            BackColor = Theme.Bg,
            AutoSize = false,
            Size = new Size(inner, 18),
            Location = new Point(pad + 2, 524),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var tip = new Label
        {
            Text = "Tip: paste with the picker by typing the signature code (default \"sig\"). Inline images are embedded as base64.",
            Font = Theme.Status(),
            ForeColor = Theme.TextDim,
            BackColor = Theme.Bg,
            AutoSize = true,
            Location = new Point(pad + 2, 548)
        };
        _statusLabel = new Label
        {
            Location = new Point(pad + 2, 580),
            AutoSize = false,
            Size = new Size(inner - 220, 24),
            TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.Status(),
            ForeColor = Theme.TextMuted,
            BackColor = Theme.Bg
        };
        _cancelButton = new ActionButton
        {
            Text = "Cancel",
            Style = ActionButtonStyle.Ghost,
            Size = new Size(86, 34),
            Location = new Point(ClientSize.Width - pad - 200, 578),
            BackColor = Theme.Bg
        };
        _cancelButton.Click += (_, _) => RequestClose();

        _saveButton = new ActionButton
        {
            Text = "Save",
            Style = ActionButtonStyle.Primary,
            Size = new Size(100, 34),
            Location = new Point(ClientSize.Width - pad - 100, 578),
            BackColor = Theme.Bg
        };
        _saveButton.Click += (_, _) => DoSave();

        Controls.Add(titleLabel);
        Controls.Add(_subtitleLabel);
        Controls.Add(formatLabel);
        Controls.Add(_htmlFormatBtn);
        Controls.Add(_mdFormatBtn);
        Controls.Add(_plainFormatBtn);
        Controls.Add(_insertImageButton);
        Controls.Add(_templateButton);
        Controls.Add(_resetButton);
        Controls.Add(_editorLabel);
        Controls.Add(_editorCard);
        Controls.Add(previewLabel);
        Controls.Add(_previewCard);
        Controls.Add(_safetyLabel);
        Controls.Add(tip);
        Controls.Add(_statusLabel);
        Controls.Add(_cancelButton);
        Controls.Add(_saveButton);

        Paint += DrawChrome;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                RequestClose();
            }
            else if (e.KeyCode == Keys.Enter && e.Control)
            {
                e.SuppressKeyPress = true;
                DoSave();
            }
        };

        ResumeLayout(false);
        PerformLayout();
    }

    // ── Format switching ────────────────────────────────────────────────

    private ChipButton MakeFormatChip(string label, Point location, string format)
    {
        // Measure the label text to size the chip to fit cleanly.
        var textSize = TextRenderer.MeasureText(label, Theme.ChipCode());
        var width = textSize.Width + 24; // 12px padding each side
        var btn = new ChipButton
        {
            Code = label,
            Label = string.Empty,
            Size = new Size(width, 28),
            Location = location,
            BackColor = Theme.Bg
        };
        btn.Click += (_, _) => SwitchFormat(format);
        return btn;
    }

    private void SyncFormatChips()
    {
        _htmlFormatBtn.Selected = _currentFormat == "html";
        _mdFormatBtn.Selected   = _currentFormat == "markdown";
        _plainFormatBtn.Selected = _currentFormat == "plaintext";
        _htmlFormatBtn.Invalidate();
        _mdFormatBtn.Invalidate();
        _plainFormatBtn.Invalidate();
    }

    private void SwitchFormat(string format)
    {
        if (format == _currentFormat) return;

        // If there are unsaved changes the user is about to lose, confirm first.
        if (_isDirty)
        {
            var choice = MessageBox.Show(this,
                "Switching format will convert your signature to the new format. Some formatting may not survive the conversion and unsaved changes will be lost.\n\nContinue?",
                "QuickReply",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (choice != DialogResult.Yes) return;
        }

        var newContent = ConvertContentForFormatSwitch(_sourceEditor.Text, _currentFormat, format);
        _currentFormat = format;
        _sourceEditor.Text = newContent;
        _isDirty = _sourceEditor.Text != _signatures.GetHtml();

        _subtitleLabel.Text = FormatSubtitle();
        _editorLabel.Text = FormatEditorLabel();
        SyncToolbarForFormat();
        SyncFormatChips();
        UpdatePreview();
        UpdateStatus();
        UpdateSafetyBanner();
    }

    private static string ConvertContentForFormatSwitch(string content, string fromFormat, string toFormat)
    {
        if (string.IsNullOrWhiteSpace(content)) return SignatureService.DefaultTemplateForFormat(toFormat);

        // Direct conversion table. Falls back to plain-text intermediate
        // only for combinations that don't have a direct path.
        return (fromFormat, toFormat) switch
        {
            // HTML → Markdown: strip tags, convert to Markdown syntax
            ("html", "markdown") => MarkdownConverter.HtmlToMarkdown(content),

            // Markdown → HTML: convert Markdown to HTML
            ("markdown", "html") => MarkdownConverter.ToHtml(content),

            // HTML → Plain text: strip all tags
            ("html", "plaintext") => SignatureService.HtmlToPlainText(content),

            // Markdown → Plain text: strip all Markdown markers
            ("markdown", "plaintext") => MarkdownConverter.ToPlainText(content),

            // Plain text → HTML: wrap in minimal HTML
            ("plaintext", "html") => SignatureService.PlainTextToHtml(content),

            // Plain text → Markdown: plain text is valid Markdown as-is
            ("plaintext", "markdown") => content,

            // Same format (shouldn't happen, but be safe)
            _ => content
        };
    }

    private void SyncToolbarForFormat()
    {
        _insertImageButton.Enabled = _currentFormat != "plaintext";
        _insertImageButton.Visible = _currentFormat != "plaintext";
        _templateButton.Enabled = true;
    }

    private string FormatSubtitle() => _currentFormat switch
    {
        "markdown"  => "Edit the Markdown on the left. The right pane previews how it will look when pasted.",
        "plaintext" => "Edit the plain text on the left. The right pane previews how it will look when pasted.",
        _           => "Edit the HTML on the left. The right pane previews how it will look when pasted."
    };

    private string FormatEditorLabel() => _currentFormat switch
    {
        "markdown"  => "MARKDOWN",
        "plaintext" => "PLAIN TEXT",
        _           => "HTML"
    };

    // ── Editor operations ───────────────────────────────────────────────

    private void UpdatePreview()
    {
        try
        {
            if (!_preview.IsHandleCreated) return;

            var bodyHtml = _currentFormat switch
            {
                "markdown"  => MarkdownConverter.ToHtml(_sourceEditor.Text),
                "plaintext" => SignatureService.PlainTextToHtml(_sourceEditor.Text),
                _           => _sourceEditor.Text
            };

            if (!_previewReady || _preview.Document == null)
            {
                // First render: load the full document shell.
                _preview.DocumentText = WrapForPreview(bodyHtml);
                _previewReady = true;
            }
            else
            {
                // Subsequent renders: update only the body content.
                // This avoids a full page reload and keeps the preview reactive.
                if (_preview.Document.Body != null)
                    _preview.Document.Body.InnerHtml = bodyHtml;
                else
                    _preview.DocumentText = WrapForPreview(bodyHtml);
            }
        }
        catch
        {
            // Bad input or DOM not ready will not crash the form.
            // On next keystroke, fall back to a full DocumentText reload.
            _previewReady = false;
        }
    }

    private static string WrapForPreview(string body) =>
        "<!doctype html><html><head><meta charset=\"utf-8\">" +
        "<style>html,body{margin:0;padding:14px;background:#ffffff;color:#1f2937;font-family:'Segoe UI',Arial,sans-serif;}</style>" +
        "</head><body>" + body + "</body></html>";

    private void InsertImageFromFile()
    {
        if (_currentFormat == "plaintext") return;

        using var dlg = new OpenFileDialog
        {
            Title = "Choose an image to embed",
            Filter = "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp|All files (*.*)|*.*",
            CheckFileExists = true
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            var bytes = File.ReadAllBytes(dlg.FileName);
            var mime  = MimeFromExtension(Path.GetExtension(dlg.FileName));
            var b64   = Convert.ToBase64String(bytes);
            var altText = Path.GetFileNameWithoutExtension(dlg.FileName);

            string tag;
            if (_currentFormat == "markdown")
            {
                tag = $"![{altText}](data:{mime};base64,{b64})";
            }
            else
            {
                tag = $"<img src=\"data:{mime};base64,{b64}\" alt=\"{WebUtility.HtmlEncode(altText)}\" style=\"max-width: 200px; height: auto;\">";
            }

            var start = _sourceEditor.SelectionStart;
            _sourceEditor.Text = _sourceEditor.Text.Insert(start, tag);
            _sourceEditor.SelectionStart = start + tag.Length;
            _sourceEditor.Focus();

            if (bytes.Length > 200 * 1024)
            {
                _statusLabel.Text = $"Image inserted ({bytes.Length / 1024} KB). Large images may bloat your signature.";
                _statusLabel.ForeColor = Theme.AccentSoft;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not embed image: " + ex.Message,
                "QuickReply", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static string MimeFromExtension(string ext) => ext.ToLowerInvariant() switch
    {
        ".png"            => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif"            => "image/gif",
        ".bmp"            => "image/bmp",
        _                 => "application/octet-stream"
    };

    private void ShowTemplateMenu()
    {
        var menu = new ContextMenuStrip();
        if (_currentFormat == "html")
        {
            menu.Items.Add("Default (with contact info)", null, (_, _) =>
                ReplaceWithTemplate(SignatureService.DefaultTemplateHtml));
            menu.Items.Add("Minimal", null, (_, _) =>
                ReplaceWithTemplate(SignatureService.MinimalTemplateHtml));
            menu.Items.Add("With logo placeholder", null, (_, _) =>
                ReplaceWithTemplate(SignatureService.WithLogoTemplateHtml));
        }
        else if (_currentFormat == "markdown")
        {
            menu.Items.Add("Default (with contact info)", null, (_, _) =>
                ReplaceWithTemplate(SignatureService.DefaultTemplateMarkdown));
        }
        else
        {
            menu.Items.Add("Default (with contact info)", null, (_, _) =>
                ReplaceWithTemplate(SignatureService.DefaultTemplatePlainText));
        }
        menu.Show(_templateButton, new Point(0, _templateButton.Height));
    }

    private void ReplaceWithTemplate(string text)
    {
        if (_isDirty)
        {
            var choice = MessageBox.Show(this,
                "Replace your current edits with this template?\nUnsaved changes will be lost.",
                "QuickReply",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (choice != DialogResult.Yes) return;
        }
        _sourceEditor.Text = text;
    }

    private void DoSave()
    {
        if (_signatures.Save(_sourceEditor.Text))
        {
            _isDirty = false;
            _statusLabel.Text = $"Saved {DateTime.Now:HH:mm:ss}.";
            _statusLabel.ForeColor = Theme.Success;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void RequestClose()
    {
        if (_isDirty)
        {
            var choice = MessageBox.Show(this,
                "You have unsaved changes. Discard them and close?",
                "QuickReply",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (choice != DialogResult.Yes) return;
        }
        DialogResult = DialogResult.Cancel;
        Close();
    }

    private void UpdateStatus()
    {
        var byteCount = System.Text.Encoding.UTF8.GetByteCount(_sourceEditor.Text);
        var size = byteCount switch
        {
            < 1024            => $"{byteCount} bytes",
            < 1024 * 1024     => $"{byteCount / 1024} KB",
            _                 => $"{byteCount / 1024 / 1024} MB"
        };
        _statusLabel.Text = (_isDirty ? "Unsaved changes  ·  " : "") + size + "  ·  Ctrl+Enter to save";
        _statusLabel.ForeColor = _isDirty ? Theme.AccentSoft : Theme.TextMuted;
    }

    private void DrawChrome(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(Theme.Border, 1f))
            g.DrawLine(pen, 24, 84, ClientSize.Width - 24, 84);
        using (var pen = new Pen(Theme.BorderHi, 1f))
            g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            const int CS_DROPSHADOW = 0x00020000;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    // Drag by header
    protected override void WndProc(ref Message m)
    {
        const int WM_NCHITTEST = 0x84;
        const int HTCLIENT = 1;
        const int HTCAPTION = 2;
        if (m.Msg == WM_NCHITTEST)
        {
            base.WndProc(ref m);
            if (m.Result.ToInt32() == HTCLIENT)
            {
                var lp = m.LParam.ToInt32();
                var pt = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                if (pt.Y < 84) m.Result = (IntPtr)HTCAPTION;
            }
            return;
        }
        base.WndProc(ref m);
    }
}
