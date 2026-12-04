using System.Globalization;
using System.Text;

namespace AdaTrace.Tools;

/// <summary>
/// Tool results as plain text for a terminal: what <c>adatrace &lt;tool&gt;</c> prints and what the demo shows. Every
/// list says how long it is; <paramref name="max"/> caps how many items are printed (the demo keeps it short).
/// Plain ASCII only, so it reads the same in any console.
/// </summary>
public static class ToolText
{
    private const int Width = 100;

    public static void Write(TextWriter w, Overview o)
    {
        Wrap(w, o.About.ReplaceLineEndings(" "), "");
        w.WriteLine();
        w.WriteLine($"Nodes ({o.Nodes.Sum(n => n.Count):N0}) and relationships ({o.Relationships:N0}):");
        foreach (var n in o.Nodes) w.WriteLine($"  {n.Label,-14} {n.Count,6:N0}");
    }

    public static void Write(TextWriter w, IReadOnlyList<SearchHit> hits)
    {
        w.WriteLine($"Candidates by meaning ({hits.Count}); confirm them in the graph:");
        foreach (var h in hits)
            w.WriteLine($"  {h.Score:F3}  {h.Label,-13} {h.Id}  {Clip(h.Text, 60)}");
    }

    public static void Write(TextWriter w, RequirementTrace t, int max = int.MaxValue)
    {
        w.WriteLine($"{t.Id} ({t.Kind})");
        Wrap(w, t.Text, "  ");
        List(w, "parts", t.Parts, max);
        List(w, "spec and design units tracing to it", t.SpecAndDesign.Select(u => u.Id).ToList(), max);
        List(w, "code tracing to it", t.Code, max);
        w.WriteLine($"  system tests verifying it ({t.Tests.Count}){(t.Tests.Count == 0 ? ": none" : ":")}");
        foreach (var test in t.Tests.Take(max))
        {
            w.WriteLine($"    {test.Test}");
            foreach (var r in test.Runs)
                w.WriteLine($"      {r.Run}: {r.Verdict} on {r.Date} by {r.Tool}{(r.ToolQualified ? "" : " (NOT QUALIFIED)")}");
        }
        More(w, t.Tests.Count, max, "    ");
        Findings(w, t.Findings);
    }

    public static void Write(TextWriter w, CommitImpact c, int max = int.MaxValue)
    {
        w.WriteLine($"{c.Commit}");
        w.WriteLine($"  {c.Date} by {c.Author}: {c.Message}");
        List(w, "modifies", c.Modified, max);
        List(w, "requirements reached through their trace chains", c.Requirements, max);
        List(w, "system tests to rerun", c.TestsToRerun, max);
        List(w, "callers (up to 2 hops)", c.Callers, max);
        List(w, "further requirements reached through the callers", c.RequirementsViaCallers, max);
        List(w, "reviews this commit outdates", c.ReviewsInvalidated, max);
    }

    public static void Write(TextWriter w, ReviewIntegrity r)
    {
        w.WriteLine($"Stale reviews: closed before a later commit changed the reviewed code ({r.Stale.Count}){(r.Stale.Count == 0 ? ": none" : ":")}");
        foreach (var s in r.Stale)
            w.WriteLine($"  {s.Review} of {s.Package}, closed {s.ClosedAt}; later: {string.Join(", ", s.LaterCommits)}");
        w.WriteLine($"Reviews that are not independent: the reviewer wrote the code ({r.NotIndependent.Count}){(r.NotIndependent.Count == 0 ? ": none" : ":")}");
        foreach (var s in r.NotIndependent)
            w.WriteLine($"  {s.Review} of {s.Package}{(s.SfrEnforcing ? " (SFR-enforcing)" : "")} by {s.Person}, author of {string.Join(", ", s.CommitsByReviewer)}");
    }

    public static void Write(TextWriter w, IReadOnlyList<UnqualifiedEvidence> evidence, int max = int.MaxValue)
    {
        w.WriteLine($"Test results produced by unqualified tools ({evidence.Count}){(evidence.Count == 0 ? ": none" : ":")}");
        foreach (var u in evidence)
        {
            w.WriteLine($"  {u.Run} of {u.Test}, produced by {u.Tool}");
            List(w, "requirements it is verification evidence for", u.Requirements, max, "    ");
        }
    }

    public static void Write(TextWriter w, IReadOnlyList<SimilarReport> reports, int max = int.MaxValue)
    {
        w.WriteLine($"Problem reports by meaning ({reports.Count}), with what the graph links to them:");
        foreach (var r in reports)
        {
            w.WriteLine($"  {r.Score:F3}  {r.Id}{(r.Synthetic ? " (synthetic)" : "")}: {Clip(r.Title, 70)}");
            List(w, "mentions", r.Mentions, max, "    ");
            List(w, "other reports on the same units", r.OtherReportsOnSameUnits, max, "    ");
        }
    }

    public static void Write(TextWriter w, TraceGaps g, int max = int.MaxValue)
    {
        Counted(w, "requirements no code traces to", g.RequirementsWithoutCode, g.RequirementsWithoutCodeSample, max);
        Counted(w, "requirements no system test reaches", g.RequirementsWithoutTests, g.RequirementsWithoutTestsSample, max);
        Counted(w, "subprograms in SFR-enforcing packages with no trace link", g.UntracedEnforcingCode, g.UntracedEnforcingCodeSample, max);
        Counted(w, "broken trace links (the target is not in the design or spec)", g.BrokenTraces,
            g.BrokenTracesSample.Select(b => $"{b.Target} <- {b.From} ({b.Site})").ToList(), max);
    }

    public static void Write(TextWriter w, PackageClasses p, int max = int.MaxValue)
    {
        w.WriteLine("Common Criteria module classes, computed from the graph (a first cut for an evaluator to review):");
        List(w, "SFR-enforcing (code traces to an SFR)", p.SfrEnforcing, max);
        List(w, "SFR-supporting (called by enforcing code, at any depth)", p.SfrSupporting, max);
        List(w, "non-interfering (the rest)", p.NonInterfering, max);
        List(w, "data flows from non-interfering into enforcing state",
            p.FlowsIntoEnforcingFromNonInterfering.Select(f => $"{f.From} -> {f.To}{Via(f.Via)}").ToList(), max);
    }

    public static void Write(TextWriter w, DataFlowPath? path)
    {
        if (path is null)
        {
            w.WriteLine("No data-flow path: the first cannot influence the second through SPARK Global/Depends contracts.");
            return;
        }
        w.WriteLine($"{path.From} can influence {path.To} in {path.Steps.Count} step(s):");
        foreach (var s in path.Steps) w.WriteLine($"  {s.From} -> {s.To}{Via(s.Via)}");
    }

    public static void Write(TextWriter w, CypherRows rows)
    {
        w.WriteLine(string.Join(" | ", rows.Columns));
        foreach (var row in rows.Rows) w.WriteLine(string.Join(" | ", row.Select(Value)));
        w.WriteLine($"({rows.Rows.Count} row(s){(rows.Truncated ? $", cut at {TraceTools.MaxCypherRows}" : "")})");
    }

    // --- helpers ---

    private static void List(TextWriter w, string title, IReadOnlyList<string> items, int max, string indent = "  ")
    {
        w.WriteLine($"{indent}{title} ({items.Count}){(items.Count == 0 ? ": none" : ":")}");
        foreach (var item in items.Take(max)) w.WriteLine($"{indent}  {item}");
        More(w, items.Count, max, indent + "  ");
    }

    private static void Counted(TextWriter w, string title, int count, IReadOnlyList<string> sample, int max)
    {
        w.WriteLine($"{title}: {count}");
        foreach (var item in sample.Take(max)) w.WriteLine($"  {item}");
        More(w, count, Math.Min(max, sample.Count), "  ");
    }

    private static void More(TextWriter w, int count, int shown, string indent)
    {
        if (count > shown) w.WriteLine($"{indent}... and {count - shown} more");
    }

    private static void Findings(TextWriter w, IReadOnlyList<string> findings)
    {
        w.WriteLine($"  findings ({findings.Count}){(findings.Count == 0 ? ": none" : ":")}");
        foreach (var f in findings) w.WriteLine($"  ! {f}");
    }

    private static string Via(IReadOnlyList<string> via) => via.Count == 0 ? "" : $"  (via {string.Join(", ", via)})";

    private static string Value(object? value) => value switch
    {
        null => "null",
        string s => s,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => ToolJson.Serialize(value).ReplaceLineEndings(" "),
    };

    private static string Clip(string text, int length)
    {
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= length ? flat : flat[..(length - 3)] + "...";
    }

    /// <summary>Writes text word-wrapped to <see cref="Width"/> columns, keeping its line breaks.</summary>
    internal static void Wrap(TextWriter w, string text, string indent)
    {
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = new StringBuilder(indent);
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > indent.Length && line.Length + 1 + word.Length > Width)
                {
                    w.WriteLine(line.ToString());
                    line.Clear().Append(indent);
                }
                if (line.Length > indent.Length) line.Append(' ');
                line.Append(word);
            }
            w.WriteLine(line.ToString());
        }
    }
}
