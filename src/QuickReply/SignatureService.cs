using System.Net;
using System.Text.RegularExpressions;

namespace QuickReply;

/// <summary>
/// Owns the user's email-style signature: a single file kept next to the
/// exe. The signature is intentionally separate from <see cref="SnippetService"/>
/// because it round-trips as rich content (HTML + plain text), can embed
/// images as data URIs, and lives in one place (not as one entry among many).
///
/// The file stores the signature in whatever format the user has chosen
/// (HTML, Markdown, or plain text). Conversion to HTML for paste is done on
/// the fly based on the format setting.
/// </summary>
public class SignatureService
{
    private readonly SettingsService? _settings;

    public string FilePath { get; }

    public event EventHandler? Changed;

    public SignatureService(string filePath, SettingsService? settings = null)
    {
        FilePath = filePath;
        _settings = settings;
    }

    /// <summary>
    /// The source format of the signature: "html", "markdown", or "plaintext".
    /// </summary>
    public string Format => _settings?.Current.SignatureFormat ?? "html";

    private bool SafeMode => _settings?.Current.SafeSignatureMode ?? true;

    public bool LoadOrCreate()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                File.WriteAllText(FilePath, DefaultTemplateForFormat(Format));
            }
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not initialise signature.html.\n\n{ex.Message}",
                "QuickReply",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }
    }

    /// <summary>
    /// Returns the raw signature content as stored on disk (the source
    /// format). Use <see cref="GetHtmlForPaste"/> when about to put HTML on
    /// the clipboard, since that path applies format conversion and the
    /// sanitizer when safe mode is on.
    /// </summary>
    public string GetHtml()
    {
        try
        {
            return File.Exists(FilePath)
                ? File.ReadAllText(FilePath)
                : DefaultTemplateForFormat(Format);
        }
        catch
        {
            return DefaultTemplateForFormat(Format);
        }
    }

    /// <summary>
    /// Returns the signature as sanitized HTML ready for the clipboard,
    /// converting from the source format if necessary.
    /// </summary>
    public string GetHtmlForPaste()
    {
        var raw = GetHtml();
        var html = Format switch
        {
            "markdown"  => MarkdownConverter.ToHtml(raw),
            "plaintext" => PlainTextToHtml(raw),
            _           => raw  // html
        };
        return SafeMode ? HtmlSanitizer.Sanitize(html) : html;
    }

    public string GetPlainText()
    {
        var raw = GetHtml();
        return Format switch
        {
            "markdown"  => MarkdownConverter.ToPlainText(raw),
            "plaintext" => raw,
            _           => HtmlToPlainText(raw)  // html
        };
    }

    public bool Save(string html)
    {
        try
        {
            File.WriteAllText(FilePath, html ?? string.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"Could not save signature.\n\n{ex.Message}",
                "QuickReply",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }
    }

    public bool ResetToDefault() => Save(DefaultTemplateForFormat(Format));

    /// <summary>
    /// Returns the default template for the given format.
    /// </summary>
    public static string DefaultTemplateForFormat(string format) => format switch
    {
        "markdown"  => DefaultTemplateMarkdown,
        "plaintext" => DefaultTemplatePlainText,
        _           => DefaultTemplateHtml
    };

    // ── HTML to plain text ───────────────────────────────────────────────

    private static readonly Regex BrRegex   = new(@"<br\s*/?>",       RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PRegex    = new(@"</p\s*>",         RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DivRegex  = new(@"</div\s*>",       RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TagRegex  = new(@"<[^>]+>",         RegexOptions.Compiled);
    private static readonly Regex BlankLineRegex = new(@"(\r?\n){3,}",RegexOptions.Compiled);

    public static string HtmlToPlainText(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;

        var text = html;
        text = BrRegex.Replace(text, "\n");
        text = PRegex.Replace(text, "\n\n");
        text = DivRegex.Replace(text, "\n");
        text = TagRegex.Replace(text, string.Empty);
        text = WebUtility.HtmlDecode(text);
        text = BlankLineRegex.Replace(text, "\n\n");
        return text.Trim();
    }

    // ── Plain text to HTML ───────────────────────────────────────────────

    /// <summary>
    /// Wraps plain text in minimal HTML so it can be placed on the clipboard
    /// as rich content. Preserves line breaks and auto-links bare URLs.
    /// </summary>
    public static string PlainTextToHtml(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var encoded = WebUtility.HtmlEncode(text);
        // Preserve line breaks.
        encoded = encoded.Replace("\r\n", "\n").Replace('\r', '\n');
        var parts = encoded.Split('\n');
        var sb = new System.Text.StringBuilder();
        sb.Append("<div style=\"font-family:'Segoe UI',Arial,sans-serif;font-size:11pt;\">");
        foreach (var part in parts)
        {
            sb.Append(string.IsNullOrEmpty(part)
                ? "<br>"
                : part + "<br>");
        }
        sb.Append("</div>");
        return sb.ToString();
    }

    // ── Default templates ────────────────────────────────────────────────

    public const string DefaultTemplateHtml =
        "<div style=\"font-family: 'Segoe UI', Arial, sans-serif; font-size: 11pt; color: #1f2937; line-height: 1.45;\">\r\n" +
        "  <p style=\"margin: 0;\">Thanks,</p>\r\n" +
        "  <p style=\"margin: 12px 0 4px 0;\"><strong style=\"font-size: 13pt;\">Your Name</strong></p>\r\n" +
        "  <p style=\"margin: 0; color: #6b7280;\">Service Desk &middot; Your Company</p>\r\n" +
        "  <p style=\"margin: 0; color: #6b7280;\">\r\n" +
        "    <a href=\"mailto:you@example.com\" style=\"color: #6366f1; text-decoration: none;\">you@example.com</a>\r\n" +
        "    &middot; (555) 123-4567\r\n" +
        "  </p>\r\n" +
        "</div>\r\n";

    public const string MinimalTemplateHtml =
        "<div style=\"font-family: 'Segoe UI', Arial, sans-serif; font-size: 11pt;\">\r\n" +
        "  <p style=\"margin: 0;\">Thanks,</p>\r\n" +
        "  <p style=\"margin: 6px 0 0 0;\"><strong>Your Name</strong></p>\r\n" +
        "</div>\r\n";

    public const string WithLogoTemplateHtml =
        "<div style=\"font-family: 'Segoe UI', Arial, sans-serif; font-size: 11pt; color: #1f2937; line-height: 1.45;\">\r\n" +
        "  <p style=\"margin: 0 0 10px 0;\">Thanks,</p>\r\n" +
        "  <table cellpadding=\"0\" cellspacing=\"0\" border=\"0\"><tr>\r\n" +
        "    <td style=\"padding-right: 14px; vertical-align: top;\">\r\n" +
        "      <!-- Replace this img tag with your logo (use the Insert Image button). -->\r\n" +
        "      <div style=\"width: 64px; height: 64px; background: #6366f1; border-radius: 8px;\"></div>\r\n" +
        "    </td>\r\n" +
        "    <td style=\"vertical-align: top;\">\r\n" +
        "      <div style=\"font-size: 13pt;\"><strong>Your Name</strong></div>\r\n" +
        "      <div style=\"color: #6b7280;\">Service Desk &middot; Your Company</div>\r\n" +
        "      <div style=\"color: #6b7280;\">\r\n" +
        "        <a href=\"mailto:you@example.com\" style=\"color: #6366f1; text-decoration: none;\">you@example.com</a>\r\n" +
        "        &middot; (555) 123-4567\r\n" +
        "      </div>\r\n" +
        "    </td>\r\n" +
        "  </tr></table>\r\n" +
        "</div>\r\n";

    public const string DefaultTemplateMarkdown =
        "Thanks,\r\n\r\n" +
        "---\r\n\r\n" +
        "**Your Name**\r\n" +
        "Service Desk · Your Company\r\n" +
        "[you@example.com](mailto:you@example.com) · (555) 123-4567\r\n";

    public const string DefaultTemplatePlainText =
        "Thanks,\r\n\r\n" +
        "Your Name\r\n" +
        "Service Desk · Your Company\r\n" +
        "you@example.com · (555) 123-4567\r\n";
}
