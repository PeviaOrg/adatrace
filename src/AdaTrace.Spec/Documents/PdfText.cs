using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace AdaTrace.Spec.Documents;

/// <summary>One line of body text in a PDF; <see cref="StartsParagraph"/> when a clear vertical gap precedes it on its page.</summary>
public sealed record PdfLine(int Page, string Text, double X, bool StartsParagraph);

/// <summary>
/// Body text of a PDF as lines, rebuilt from word positions (PdfPig). Two generic filters, no per-document wording:
/// running headers and footers are lines that recur at the same height on many pages (page numbers aside), and
/// footnotes are set smaller than the document's body text. Margins can't be used: Tokeneer's Word documents put
/// headers at 86% of the page height, while its Protection Profile has body text at 90%.
/// </summary>
public static class PdfText
{
    private const double RunningLinePageShare = 0.3; // a line at the same height on 30% of pages is a header or footer
    private const double FootnoteFontRatio = 0.88;   // footnotes are set noticeably smaller than body text
    private const double ParagraphGapRatio = 1.45;   // a gap this many times the usual line spacing starts a paragraph
    private const double BaselineTolerance = 1.0;    // letters on one line sit within this many points of its first baseline
    private const double WordGapRatio = 0.15;        // a gap between letters wider than this share of the font size separates words

    public static IReadOnlyList<PdfLine> Lines(string path)
    {
        using var pdf = PdfDocument.Open(path);
        var pages = pdf.GetPages().Select(p => (p.Number, p.Height, Lines: RawLines(p))).ToList();

        var bodyFont = pages.SelectMany(p => p.Lines).GroupBy(l => Math.Round(l.FontSize, 1))
            .OrderByDescending(g => g.Count()).First().Key;
        var spacing = pages.SelectMany(p => p.Lines.Zip(p.Lines.Skip(1), (a, b) => Math.Round(a.Bottom - b.Bottom, 1)))
            .Where(d => d > 0).GroupBy(d => d).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key ?? 12;

        var running = pages.SelectMany(p => p.Lines.Select(RunningKey).Distinct())
            .GroupBy(k => k).Where(g => g.Count() >= Math.Max(2, pages.Count * RunningLinePageShare)).Select(g => g.Key).ToHashSet();

        var result = new List<PdfLine>();
        foreach (var (number, _, lines) in pages)
        {
            double? previousBottom = null;
            foreach (var line in lines)
            {
                if (running.Contains(RunningKey(line)) || line.FontSize < bodyFont * FootnoteFontRatio) continue;
                var startsParagraph = previousBottom is { } prev && prev - line.Bottom > spacing * ParagraphGapRatio;
                result.Add(new PdfLine(number, line.Text, line.Left, startsParagraph));
                previousBottom = line.Bottom;
            }
        }
        return result;
    }

    private sealed record RawLine(string Text, double Left, double Bottom, double FontSize);

    /// <summary>A line's height on the page and its text with digits masked, so "Page 15 of 36" and "Page 16 of 36" match.</summary>
    private static (long Height, string Text) RunningKey(RawLine line) =>
        ((long)Math.Round(line.Bottom / 3), new string(line.Text.Select(c => char.IsDigit(c) ? '#' : c).ToArray()));

    /// <summary>
    /// Lines of words, top to bottom, each line's words left to right. A line is the letters on one baseline; a word
    /// ends at a space glyph or a gap wider than <see cref="WordGapRatio"/> of the font size. So font changes don't
    /// break a word (the Protection Profile's italic assignments often switch back to upright a letter early: "t"
    /// italic, "o," upright), and a raised footnote mark is a line of its own (dropped as small print), never part of
    /// the word it follows. PdfPig's own word extractors got one or the other wrong, and its nearest-neighbour one
    /// differently on arm64; letters within a word are 0-0.1pt apart and words about 3pt, far from the threshold.
    /// Rotated text (vertical table headers in the Protection Profile) is dropped: it isn't prose, and its glyph
    /// positions round differently from one platform to another, which made the output OS-dependent.
    /// </summary>
    private static List<RawLine> RawLines(Page page) =>
        Baselines(page.Letters.Where(l => l.TextOrientation == TextOrientation.Horizontal && l.Value.Length > 0))
            .Select(Line)
            .Where(l => l is not null)
            .Select(l => l!)
            .ToList();

    /// <summary>
    /// Letters grouped by baseline, top to bottom. A baseline more than <see cref="BaselineTolerance"/> below the
    /// current line's starts a new one: letters of one line differ by about 0.1pt where the font changes (italic
    /// 681.19, upright 681.30), superscripts and the next line by 4pt or more. A fixed grid would split a line
    /// whose baselines straddle a cell edge.
    /// </summary>
    private static IEnumerable<List<Letter>> Baselines(IEnumerable<Letter> letters)
    {
        List<Letter>? line = null;
        foreach (var letter in letters.OrderByDescending(l => l.StartBaseLine.Y).ThenBy(l => l.StartBaseLine.X))
        {
            if (line is not null && line[0].StartBaseLine.Y - letter.StartBaseLine.Y <= BaselineTolerance)
            {
                line.Add(letter);
                continue;
            }
            if (line is not null) yield return line;
            line = [letter];
        }
        if (line is not null) yield return line;
    }

    private static RawLine? Line(IEnumerable<Letter> baseline)
    {
        var letters = baseline.OrderBy(l => l.StartBaseLine.X).ToList();
        var words = new List<string>();
        var word = new System.Text.StringBuilder();
        Letter? previous = null;
        foreach (var letter in letters)
        {
            var space = string.IsNullOrWhiteSpace(letter.Value);
            var gap = previous is not null &&
                      letter.StartBaseLine.X - previous.EndBaseLine.X > WordGapRatio * Math.Max(letter.PointSize, previous.PointSize);
            if ((space || gap) && word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
            if (!space) word.Append(letter.Value);
            previous = letter;
        }
        if (word.Length > 0) words.Add(word.ToString());
        if (words.Count == 0) return null;

        var printed = letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)).ToList();
        var sizes = printed.Select(l => l.PointSize).Order().ToList();
        return new RawLine(string.Join(' ', words), printed.Min(l => l.BoundingBox.Left), printed.Average(l => l.StartBaseLine.Y), sizes[sizes.Count / 2]);
    }
}
