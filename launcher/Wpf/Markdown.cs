namespace GRIDAutosportVR.Wpf;

using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Media;

// README.md as a document to read: headings, paragraphs, lists, bold, code and links, which is all it
// uses. Anything else shows as it is written.
internal static partial class Markdown
{
    // openPage: gets a clicked link's address.
    public static FlowDocument Document(string text, Action<string> openPage)
    {
        var document = new FlowDocument { PagePadding = new(0, 18, 18, 18), FontFamily = new("Segoe UI"), FontSize = 14, LineHeight = 21, TextAlignment = TextAlignment.Left };
        document.SetResourceReference(TextElement.ForegroundProperty, "Ink");
        List<string> lines = []; // Of the paragraph being read.
        List? list = null;

        void EndParagraph()
        {
            if (lines.Count > 0) document.Blocks.Add(Paragraph(string.Join(" ", lines), openPage));
            lines.Clear();
        }

        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (Entry().Match(line) is { Success: true } entry)
            {
                EndParagraph();
                var style = char.IsAsciiDigit(line[0]) ? TextMarkerStyle.Decimal : TextMarkerStyle.Box;
                if (list?.MarkerStyle != style) document.Blocks.Add(list = new() { MarkerStyle = style, Margin = new(0, 0, 0, 12), Padding = new(style == TextMarkerStyle.Decimal ? 26 : 18, 0, 0, 0) });
                list.ListItems.Add(new(Paragraph(line[entry.Length..], openPage)));
                continue;
            }
            if (line.Length > 0) list = null; // A blank line between entries does not end their list.
            if (Heading().Match(line) is { Success: true } heading)
            {
                EndParagraph();
                document.Blocks.Add(Title(line[heading.Length..], heading.Groups[1].Length));
            }
            else if (line.Trim().Length == 0) EndParagraph();
            else lines.Add(line.Trim());
        }
        EndParagraph();
        return document;
    }

    private static Paragraph Title(string text, int level)
    {
        var title = new Paragraph(new Run(text)) { FontSize = level == 1 ? 26 : level == 2 ? 20 : 16, FontWeight = FontWeights.SemiBold, FontStretch = FontStretches.SemiCondensed, LineHeight = double.NaN, Margin = new(0, level == 1 ? 0 : 14, 0, 8) };
        title.SetResourceReference(TextElement.FontFamilyProperty, "Head");
        AutomationProperties.SetHeadingLevel(title, level == 1 ? AutomationHeadingLevel.Level1 : level == 2 ? AutomationHeadingLevel.Level2 : AutomationHeadingLevel.Level3);
        return title;
    }

    private static Paragraph Paragraph(string text, Action<string> openPage)
    {
        var paragraph = new Paragraph { Margin = new(0, 0, 0, 10) };
        Add(paragraph.Inlines, text, openPage);
        return paragraph;
    }

    private static void Add(InlineCollection inlines, string text, Action<string> openPage)
    {
        var at = 0;
        foreach (Match mark in Marks().Matches(text))
        {
            if (mark.Index > at) inlines.Add(new Run(text[at..mark.Index]));
            at = mark.Index + mark.Length;
            if (mark.Groups["bold"] is { Success: true } bold) { var span = new Bold(); Add(span.Inlines, bold.Value, openPage); inlines.Add(span); }
            else if (mark.Groups["code"] is { Success: true } code)
            {
                var run = new Run(code.Value) { FontFamily = new FontFamily("Consolas"), FontSize = 13 };
                run.SetResourceReference(TextElement.BackgroundProperty, "Hover"); inlines.Add(run);
            }
            else
            {
                var address = mark.Groups["address"].Success ? mark.Groups["address"].Value : mark.Value;
                var link = new Hyperlink(new Run(mark.Groups["label"].Success ? mark.Groups["label"].Value : address)) { ToolTip = address };
                link.Click += (_, _) => openPage(address);
                inlines.Add(link);
            }
        }
        if (at < text.Length) inlines.Add(new Run(text[at..]));
    }

    [GeneratedRegex(@"^(#{1,3}) +")] private static partial Regex Heading();
    [GeneratedRegex(@"^(?:[-*]|\d+\.) +")] private static partial Regex Entry();
    [GeneratedRegex(@"\*\*(?<bold>.+?)\*\*|`(?<code>[^`]+)`|\[(?<label>[^\]]+)\]\((?<address>https?://[^\s)]+)\)|https?://[^\s)]*[^\s).,]")] private static partial Regex Marks();
}
