using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

// See ThemeManager.cs for why these aliases exist: UseWindowsForms puts
// System.Drawing in scope, so FontFamily and friends are ambiguous.

namespace Lukup.App.Popup;

/// <summary>
/// Converts the subset of markdown that vision models actually emit into WPF
/// inlines. A TextBlock's Text property renders markup literally, which is why
/// answers were showing raw ** and * characters.
///
/// Deliberately not a full markdown implementation — no tables, links, or
/// nested structures. Models answering "what is this" produce bold, italics,
/// inline code, fenced code, bullets, and headings, and handling more than that
/// would be speculative complexity.
///
/// The whole buffer is re-parsed on every streamed chunk rather than parsed
/// incrementally. That's quadratic, but answers here are a few hundred words at
/// most, and incremental parsing of a format with multi-character delimiters
/// that may be split across chunk boundaries is a real source of bugs.
/// </summary>
public static class MarkdownRenderer
{
    // Order matters: bold (**/__) must be tried before italic (*/_), or the
    // first asterisk of a bold marker would match as an italic delimiter.
    private static readonly Regex InlinePattern = new(
        @"(\*\*|__)(?<b>.+?)\1|(\*|_)(?<i>.+?)\3|`(?<c>[^`]+)`",
        RegexOptions.Compiled);

    public static void Render(TextBlock target, string markdown)
    {
        target.Inlines.Clear();

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        bool inFencedCode = false;
        bool firstLine = true;

        foreach (var raw in lines)
        {
            var line = raw;

            if (line.TrimStart().StartsWith("```"))
            {
                inFencedCode = !inFencedCode;
                continue;
            }

            if (!firstLine) target.Inlines.Add(new LineBreak());
            firstLine = false;

            if (inFencedCode)
            {
                target.Inlines.Add(new Run(line)
                {
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"),
                    FontSize = 12
                });
                continue;
            }

            var heading = Regex.Match(line, @"^(#{1,6})\s+(.*)$");
            if (heading.Success)
            {
                AddInlineSpans(target, heading.Groups[2].Value, bold: true);
                continue;
            }

            var bullet = Regex.Match(line, @"^\s*[-*+]\s+(.*)$");
            if (bullet.Success)
            {
                target.Inlines.Add(new Run("•  "));
                AddInlineSpans(target, bullet.Groups[1].Value, bold: false);
                continue;
            }

            AddInlineSpans(target, line, bold: false);
        }
    }

    private static void AddInlineSpans(TextBlock target, string text, bool bold)
    {
        int cursor = 0;

        foreach (Match m in InlinePattern.Matches(text))
        {
            if (m.Index > cursor)
                target.Inlines.Add(Styled(text[cursor..m.Index], bold, false, false));

            if (m.Groups["b"].Success)
                target.Inlines.Add(Styled(m.Groups["b"].Value, true, false, false));
            else if (m.Groups["i"].Success)
                target.Inlines.Add(Styled(m.Groups["i"].Value, bold, true, false));
            else if (m.Groups["c"].Success)
                target.Inlines.Add(Styled(m.Groups["c"].Value, bold, false, true));

            cursor = m.Index + m.Length;
        }

        if (cursor < text.Length)
            target.Inlines.Add(Styled(text[cursor..], bold, false, false));
    }

    private static Run Styled(string text, bool bold, bool italic, bool code)
    {
        var run = new Run(text);
        if (bold) run.FontWeight = FontWeights.SemiBold;
        if (italic) run.FontStyle = FontStyles.Italic;
        if (code)
        {
            run.FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace");
            run.FontSize = 12;
        }
        return run;
    }
}
