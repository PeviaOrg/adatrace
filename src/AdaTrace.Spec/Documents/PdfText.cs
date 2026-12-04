using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.WordExtractor;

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
    /// Words grouped into lines by baseline, top to bottom, each line's words left to right. Words come from PdfPig's
    /// nearest-neighbour extractor, which joins letters by position: the default one also splits at font changes, and
    /// the Protection Profile's italic assignments often switch back to upright a letter early ("t" italic, "o," upright).
    /// Rotated text (vertical table headers in the Protection Profile) is dropped: it isn't prose, and its glyph
    /// positions round differently from one platform to another, which made the output OS-dependent.
    /// </summary>
    private static List<RawLine> RawLines(Page page) =>
        page.GetWords(NearestNeighbourWordExtractor.Instance)
            .Where(w => !string.IsNullOrWhiteSpace(w.Text) && w.TextOrientation == TextOrientation.Horizontal)
            .GroupBy(w => Math.Round(w.BoundingBox.Bottom / 2.5))
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var words = g.OrderBy(w => w.BoundingBox.Left).ToList();
                var sizes = words.SelectMany(w => w.Letters).Select(l => l.PointSize).Order().ToList();
                return new RawLine(string.Join(' ', words.Select(w => w.Text)), words[0].BoundingBox.Left,
                    words.Average(w => w.BoundingBox.Bottom), sizes.Count == 0 ? 0 : sizes[sizes.Count / 2]);
            })
            .ToList();
}
