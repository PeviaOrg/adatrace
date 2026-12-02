using System.Text.RegularExpressions;

namespace AdaTrace.Spec.Documents;

/// <summary>A system test: its id, name, the formal-design units it demonstrates, and its purpose.</summary>
public sealed record SystemTestText(string Id, string Name, IReadOnlyList<string> DesignUnits, string Purpose);

/// <summary>A fault log row.</summary>
public sealed record ProblemReportText(int Number, string Title, string Raised, string? Investigated, string Classification, string Status);

/// <summary>
/// Tokeneer's System Test Specification (63_1). Each test is a section "3.N Name", then the test's id line
/// (<c>ST.Enrolment.1.FailedBadData1</c>), the <c>FD.*</c> units it demonstrates one per line, and subsection
/// "3.N.1 Purpose". The table of contents lists the same headings with page numbers but no id lines, so a heading
/// only starts a test when an id line follows it.
/// </summary>
public static partial class SystemTestReader
{
    public static IReadOnlyList<SystemTestText> Read(string pdfPath)
    {
        var lines = PdfText.Lines(pdfPath).Select(l => l.Text.Trim()).ToList();
        var tests = new List<SystemTestText>();
        for (var i = 0; i + 1 < lines.Count; i++)
        {
            if (TestHeading().Match(lines[i]) is not { Success: true } heading || !TestId().IsMatch(lines[i + 1])) continue;

            var number = heading.Groups[1].Value;
            var designUnits = new List<string>();
            var j = i + 2;
            for (; j < lines.Count && DesignUnit().IsMatch(lines[j]); j++) designUnits.Add(lines[j]);

            var purpose = new List<string>();
            var purposeStart = lines.FindIndex(j, l => l == $"3.{number}.1 Purpose");
            if (purposeStart >= 0)
                for (var k = purposeStart + 1; k < lines.Count && !SubHeading().IsMatch(lines[k]) && !TestHeading().IsMatch(lines[k]); k++)
                    purpose.Add(lines[k]);

            tests.Add(new SystemTestText(lines[i + 1], heading.Groups[2].Value.Trim(), designUnits, SrsReader.Join(purpose)));
        }
        return tests;
    }

    [GeneratedRegex(@"^3\.(\d+)\s+(\S.*)$")]
    private static partial Regex TestHeading();

    [GeneratedRegex(@"^3\.\d+\.\d+(?:\.\d+)*\s+\S")]
    private static partial Regex SubHeading();

    [GeneratedRegex(@"^ST\.\S+$")]
    private static partial Regex TestId();

    [GeneratedRegex(@"^FD\.\S+$")]
    private static partial Regex DesignUnit();
}

/// <summary>
/// Tokeneer's fault log (6_0): one row per problem report, "No, Title, Date Raised, Date Investigated,
/// Classification, Status". A long title may be set on its own line above its row, whose title cell is then empty.
/// Pages after the log hold impact matrices, which aren't read.
/// </summary>
public static partial class FaultLogReader
{
    public static IReadOnlyList<ProblemReportText> Read(string pdfPath)
    {
        var reports = new List<ProblemReportText>();
        string? pendingTitle = null;
        foreach (var line in PdfText.Lines(pdfPath).Select(l => l.Text.Trim()))
        {
            if (Row().Match(line) is not { Success: true } row)
            {
                pendingTitle = line.Length > 0 && !IsTableHeader(line) ? line : null;
                continue;
            }
            var title = row.Groups["title"].Value.Trim();
            if (title.Length == 0 && pendingTitle is not null) title = pendingTitle;
            pendingTitle = null;
            reports.Add(new ProblemReportText(
                int.Parse(row.Groups["number"].Value),
                title,
                row.Groups["raised"].Value,
                NullIfEmpty(row.Groups["investigated"].Value),
                row.Groups["classification"].Value,
                row.Groups["status"].Value));
        }
        return reports.OrderBy(r => r.Number).ToList();
    }

    private static bool IsTableHeader(string line) =>
        line.StartsWith("No Title", StringComparison.Ordinal) || line.StartsWith("Date", StringComparison.Ordinal) ||
        line.StartsWith("NB:", StringComparison.Ordinal) || line.StartsWith("Fault log", StringComparison.Ordinal);

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;

    // The raised date is required: the PDF's later pages hold impact matrices whose rows ("33 R R R") have none.
    // A classification can be two words ("no fault").
    [GeneratedRegex(@"^(?<number>\d{1,3})\s+(?<title>.*?)\s*(?<raised>\d\d/\d\d/\d{4})\s*(?<investigated>\d\d/\d\d/\d{4})?\s+(?<classification>[A-Za-z][A-Za-z ]*?)\s+(?<status>[A-Za-z]+)$")]
    private static partial Regex Row();
}
