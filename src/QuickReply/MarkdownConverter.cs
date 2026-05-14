using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace QuickReply;

/// <summary>
/// A deliberately small Markdown-to-HTML converter for email-style signatures.
/// This is not a general-purpose Markdown engine. It supports the subset of
/// syntax that makes sense in a signature: bold, italic, strikethrough,
/// links, images, headings, paragraphs, line breaks, lists, blockquotes,
/// inline code, fenced code blocks, and horizontal rules.
/// </summary>
public static class MarkdownConverter
{
    // ── Inline patterns ────────────────────────────────────────────────

    private static readonly Regex BoldRegex = new(
        @"\*\*(.+?)\*\*",
        RegexOptions.Compiled);

    private static readonly Regex ItalicRegex = new(
        @"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)",
        RegexOptions.Compiled);

    private static readonly Regex StrikethroughRegex = new(
        @"~~(.+?)~~",
        RegexOptions.Compiled);

    private static readonly Regex InlineCodeRegex = new(
        @"`([^`]+)`",
        RegexOptions.Compiled);

    private static readonly Regex ImageRegex = new(
        @"!\[([^\]]*)\]\(([^)]+)\)",
        RegexOptions.Compiled);

    private static readonly Regex LinkRegex = new(
        @"(?<!!)\[([^\]]+)\]\(([^)]+)\)",
        RegexOptions.Compiled);

    // ── Public API ─────────────────────────────────────────────────────

    /// <summary>
    /// Converts a Markdown string to HTML suitable for a signature preview
    /// or clipboard paste. Returns an HTML fragment (no &lt;html&gt; wrapper).
    /// </summary>
    public static string ToHtml(string markdown)
    {
        if (string.IsNullOrEmpty(markdown)) return string.Empty;

        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var result = new StringBuilder();
        var inCodeBlock = false;
        var codeBlockLines = new List<string>();

        void FlushParagraph(List<string> paraLines, StringBuilder sb)
        {
            if (paraLines.Count == 0) return;
            // Rejoin the original lines preserving explicit <br> or soft breaks.
            var content = string.Join("\n", paraLines);
            content = ProcessInlineElements(content);
            sb.Append("<p style=\"margin: 0 0 0.5em 0;\">");
            sb.Append(content);
            sb.Append("</p>");
            sb.AppendLine();
            paraLines.Clear();
        }

        var paragraph = new List<string>();
        var inList = false;
        var listTag = string.Empty; // "ul" or "ol"

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];

            // Fenced code block
            if (line.StartsWith("```"))
            {
                if (!inCodeBlock)
                {
                    FlushParagraph(paragraph, result);
                    FlushList(result, ref inList, ref listTag);
                    inCodeBlock = true;
                    codeBlockLines.Clear();
                    continue;
                }
                else
                {
                    result.Append("<pre style=\"margin: 0 0 0.5em 0;\"><code>");
                    if (codeBlockLines.Count > 0)
                    {
                        result.Append(WebUtility.HtmlEncode(string.Join("\n", codeBlockLines)));
                    }
                    result.Append("</code></pre>");
                    result.AppendLine();
                    inCodeBlock = false;
                    codeBlockLines.Clear();
                    continue;
                }
            }

            if (inCodeBlock)
            {
                codeBlockLines.Add(line);
                continue;
            }

            // Blank line: flush current paragraph or list.
            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph(paragraph, result);
                FlushList(result, ref inList, ref listTag);
                continue;
            }

            // Horizontal rule
            if (Regex.IsMatch(line.Trim(), @"^[-*_]{3,}$"))
            {
                FlushParagraph(paragraph, result);
                FlushList(result, ref inList, ref listTag);
                result.AppendLine("<hr style=\"border: none; border-top: 1px solid #d1d5db; margin: 0.5em 0;\">");
                continue;
            }

            // Heading
            var headingMatch = Regex.Match(line, @"^(#{1,6})\s+(.+)$");
            if (headingMatch.Success)
            {
                FlushParagraph(paragraph, result);
                FlushList(result, ref inList, ref listTag);
                var level = headingMatch.Groups[1].Length;
                var text = ProcessInlineElements(headingMatch.Groups[2].Value);
                result.Append($"<h{level} style=\"margin: 0.2em 0 0.1em 0;\">");
                result.Append(text);
                result.Append($"</h{level}>");
                result.AppendLine();
                continue;
            }

            // Blockquote
            if (line.StartsWith('>'))
            {
                FlushParagraph(paragraph, result);
                FlushList(result, ref inList, ref listTag);
                var content = line[1..].TrimStart();
                // Gather continuation lines (lines starting with >)
                var quoteLines = new List<string> { content };
                while (i + 1 < lines.Length && lines[i + 1].StartsWith('>'))
                {
                    i++;
                    quoteLines.Add(lines[i][1..].TrimStart());
                }
                var quoteContent = ProcessInlineElements(string.Join(" ", quoteLines));
                result.Append("<blockquote style=\"border-left: 3px solid #d1d5db; padding-left: 12px; margin: 0 0 0.5em 0; color: #6b7280;\">");
                result.Append(quoteContent);
                result.Append("</blockquote>");
                result.AppendLine();
                continue;
            }

            // Unordered list item
            var ulMatch = Regex.Match(line, @"^(\s*)[-*+]\s+(.+)$");
            if (ulMatch.Success)
            {
                FlushParagraph(paragraph, result);
                if (!inList || listTag != "ul")
                {
                    FlushList(result, ref inList, ref listTag);
                    result.AppendLine("<ul style=\"margin: 0 0 0.5em 0; padding-left: 20px;\">");
                    inList = true;
                    listTag = "ul";
                }
                var item = ProcessInlineElements(ulMatch.Groups[2].Value);
                result.Append("<li>");
                result.Append(item);
                result.Append("</li>");
                result.AppendLine();
                continue;
            }

            // Ordered list item
            var olMatch = Regex.Match(line, @"^(\s*)\d+\.\s+(.+)$");
            if (olMatch.Success)
            {
                FlushParagraph(paragraph, result);
                if (!inList || listTag != "ol")
                {
                    FlushList(result, ref inList, ref listTag);
                    result.AppendLine("<ol style=\"margin: 0 0 0.5em 0; padding-left: 20px;\">");
                    inList = true;
                    listTag = "ol";
                }
                var item = ProcessInlineElements(olMatch.Groups[2].Value);
                result.Append("<li>");
                result.Append(item);
                result.Append("</li>");
                result.AppendLine();
                continue;
            }

            // Regular paragraph line: check for explicit line break (two trailing spaces).
            if (line.EndsWith("  "))
            {
                paragraph.Add(line.TrimEnd() + "<br>");
            }
            else
            {
                paragraph.Add(line);
            }
        }

        // Flush any remaining content.
        FlushParagraph(paragraph, result);
        FlushList(result, ref inList, ref listTag);

        // Unclosed code block (best-effort: treat remaining lines as code).
        if (inCodeBlock && codeBlockLines.Count > 0)
        {
            result.Append("<pre style=\"margin: 0 0 0.5em 0;\"><code>");
            result.Append(WebUtility.HtmlEncode(string.Join("\n", codeBlockLines)));
            result.Append("</code></pre>");
            result.AppendLine();
        }

        return result.ToString().TrimEnd();
    }

    /// <summary>
    /// Converts Markdown to plain text by stripping all markup characters.
    /// </summary>
    public static string ToPlainText(string markdown)
    {
        if (string.IsNullOrEmpty(markdown)) return string.Empty;

        // Remove images first (keep alt text)
        var text = ImageRegex.Replace(markdown, "$1");
        // Remove link URLs but keep the link text
        text = LinkRegex.Replace(text, "$1");
        // Remove formatting markers but keep the inner text
        text = BoldRegex.Replace(text, "$1");
        text = ItalicRegex.Replace(text, "$1");
        text = StrikethroughRegex.Replace(text, "$1");
        text = InlineCodeRegex.Replace(text, "$1");
        // Remove heading markers
        text = Regex.Replace(text, @"^#{1,6}\s+", string.Empty, RegexOptions.Multiline);
        // Remove list markers
        text = Regex.Replace(text, @"^(\s*)[-*+]\s+", "$1", RegexOptions.Multiline);
        text = Regex.Replace(text, @"^(\s*)\d+\.\s+", "$1", RegexOptions.Multiline);
        // Remove blockquote markers
        text = Regex.Replace(text, @"^>\s?", string.Empty, RegexOptions.Multiline);
        // Remove horizontal rules
        text = Regex.Replace(text, @"^[-*_]{3,}\s*$", string.Empty, RegexOptions.Multiline);
        // Remove code block fences
        text = Regex.Replace(text, @"^```.*$", string.Empty, RegexOptions.Multiline);
        // Collapse blank lines
        text = Regex.Replace(text, @"(\r?\n){3,}", "\n\n");
        return text.Trim();
    }

    // ── Helpers ─────────────────────────────────────────────────────────

    private static void FlushList(StringBuilder sb, ref bool inList, ref string listTag)
    {
        if (!inList) return;
        sb.AppendLine(listTag == "ol" ? "</ol>" : "</ul>");
        inList = false;
        listTag = string.Empty;
    }

    // ── HTML to Markdown ────────────────────────────────────────────────

    /// <summary>
    /// Converts basic HTML to Markdown. Handles the subset of HTML that
    /// makes sense in an email signature: bold, italic, strikethrough,
    /// links, images, headings, paragraphs, line breaks, lists, blockquotes,
    /// code, and horizontal rules. Tables, divs, spans, and inline styles
    /// are stripped but their text content is preserved.
    /// </summary>
    public static string HtmlToMarkdown(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;

        var text = html;

        // 1. Decode HTML entities so we work with real characters.
        text = WebUtility.HtmlDecode(text);

        // 2. Replace block-level structural elements with markers.

        // Line breaks
        text = Regex.Replace(text, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);

        // Paragraphs: closing tag adds a blank line, opening tag is stripped.
        text = Regex.Replace(text, @"</p\s*>", "\n\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<p\b[^>]*>", string.Empty, RegexOptions.IgnoreCase);

        // Divs: closing tag adds a newline, opening tag is stripped.
        text = Regex.Replace(text, @"</div\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<div\b[^>]*>", string.Empty, RegexOptions.IgnoreCase);

        // Horizontal rules
        text = Regex.Replace(text, @"<hr\s*/?>", "\n---\n", RegexOptions.IgnoreCase);

        // 3. Headings: <h1> through <h6>
        for (var level = 6; level >= 1; level--)
        {
            var prefix = new string('#', level) + " ";
            text = Regex.Replace(text,
                $@"</h{level}\s*>", "\n",
                RegexOptions.IgnoreCase);
            text = Regex.Replace(text,
                $@"<h{level}\b[^>]*>", "\n" + prefix,
                RegexOptions.IgnoreCase);
        }

        // 4. Lists: translate <li> items, strip <ul>/<ol> wrappers.
        text = Regex.Replace(text, @"<li\b[^>]*>", "\n- ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</li\s*>", string.Empty, RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</?(ul|ol)\b[^>]*>", "\n", RegexOptions.IgnoreCase);

        // 5. Blockquotes
        text = Regex.Replace(text, @"<blockquote\b[^>]*>", "\n> ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</blockquote\s*>", "\n", RegexOptions.IgnoreCase);

        // 6. Code blocks
        text = Regex.Replace(text, @"<pre\b[^>]*><code\b[^>]*>", "\n```\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</code></pre>", "\n```\n", RegexOptions.IgnoreCase);

        // 7. Inline formatting (order matters: links before bold, etc.)

        // Images: <img src="..." alt="...">
        text = Regex.Replace(text,
            @"<img\b[^>]*src\s*=\s*""([^""]+)""[^>]*alt\s*=\s*""([^""]*)""[^>]*/?>",
            "![$2]($1)", RegexOptions.IgnoreCase);
        // Reverse order (alt then src)
        text = Regex.Replace(text,
            @"<img\b[^>]*alt\s*=\s*""([^""]*)""[^>]*src\s*=\s*""([^""]+)""[^>]*/?>",
            "![$1]($2)", RegexOptions.IgnoreCase);
        // Img with no alt
        text = Regex.Replace(text,
            @"<img\b[^>]*src\s*=\s*""([^""]+)""[^>]*/?>",
            "![]($1)", RegexOptions.IgnoreCase);

        // Links: <a href="...">text</a>
        text = Regex.Replace(text,
            @"<a\b[^>]*href\s*=\s*""([^""]+)""[^>]*>(.*?)</a\s*>",
            "[$2]($1)", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        // Bold
        text = Regex.Replace(text,
            @"</?(strong|b)\s*>", "**", RegexOptions.IgnoreCase);

        // Italic
        text = Regex.Replace(text,
            @"</?(em|i)\s*>", "*", RegexOptions.IgnoreCase);

        // Strikethrough
        text = Regex.Replace(text,
            @"</?(del|s|strike)\s*>", "~~", RegexOptions.IgnoreCase);

        // Inline code
        text = Regex.Replace(text,
            @"<code\b[^>]*>(.*?)</code\s*>", "`$1`", RegexOptions.IgnoreCase | RegexOptions.Singleline);

        // 8. Strip remaining HTML tags (tables, spans, etc.) keeping inner text.
        text = Regex.Replace(text, @"<[^>]+>", string.Empty);

        // 9. Clean up whitespace.
        // Remove leading/trailing whitespace from each line.
        text = Regex.Replace(text, @"^[ \t]+", string.Empty, RegexOptions.Multiline);
        text = Regex.Replace(text, @"[ \t]+$", string.Empty, RegexOptions.Multiline);
        // Collapse 3+ blank lines to 2.
        text = Regex.Replace(text, @"(\n\s*){3,}", "\n\n");
        // Remove leading/trailing blank lines.
        text = text.Trim();

        return text;
    }

    private static string ProcessInlineElements(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;

        // Order matters: images before links, bold before italic.
        text = BoldRegex.Replace(text, "<strong>$1</strong>");
        text = ItalicRegex.Replace(text, "<em>$1</em>");
        text = StrikethroughRegex.Replace(text, "<del>$1</del>");
        text = InlineCodeRegex.Replace(text, "<code style=\"background:#f3f4f6; padding:1px 4px; border-radius:3px; font-family:Consolas,monospace;\">$1</code>");
        text = ImageRegex.Replace(text, "<img src=\"$2\" alt=\"$1\" style=\"max-width:200px; height:auto;\">");
        text = LinkRegex.Replace(text, "<a href=\"$2\" style=\"color:#6366f1;\">$1</a>");

        return text;
    }
}
