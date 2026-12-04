using AdaTrace.Generate;

namespace AdaTrace.Tools;

/// <summary>
/// <c>adatrace demo</c>: a walk through what the graph answers, for someone with five minutes and only the .NET SDK.
/// Part 1 asks the question behind each planted defect (process.json), shows the graph path that answers it and
/// checks the answer against the ground truth. Part 2 shows what the same queries find in the real Tokeneer data.
/// No AI model is involved: every answer is a Cypher query over the store.
/// </summary>
public sealed class Demo(TraceTools tools, IReadOnlyList<PlantedDefect> planted, TextWriter w)
{
    private const int Shown = 6;
    private readonly List<(string Defect, bool Found)> results = [];

    /// <summary>Runs the walk-through; returns how many planted defects were not found exactly (0 means all were).</summary>
    public int Run()
    {
        var overview = tools.Overview();
        Title("AdaTrace demo: certification traceability for Tokeneer ID Station, as one graph");
        ToolText.Wrap(w, $"The store holds {overview.Nodes.Sum(n => n.Count):N0} nodes and {overview.Relationships:N0} relationships: " +
                         "Tokeneer's code, requirements, formal spec, design, system tests and fault log (all real), plus a synthetic " +
                         "process layer of people, commits, reviews, tools and test runs. Every answer below is a graph query; " +
                         "no AI model decides anything.", "");

        Title("Part 1: five defects planted in the synthetic process data (generated/ground-truth.md)");
        CommitImpact(Expected(DefectKinds.CommitImpact));
        StaleReview(Expected(DefectKinds.StaleReview));
        SelfReview(Expected(DefectKinds.SelfReview));
        UnqualifiedTool(Expected(DefectKinds.UnqualifiedTool));
        NearDuplicates(Expected(DefectKinds.NearDuplicateReports));

        Title("Part 2: what the same graph finds in the real Tokeneer data");
        RealFindings();

        var missed = results.Count(r => !r.Found);
        Title($"Result: {results.Count - missed} of {results.Count} planted defects found exactly");
        foreach (var (defect, found) in results) w.WriteLine($"  {(found ? "[found]  " : "[MISSED] ")} {defect}");
        w.WriteLine();
        w.WriteLine("Ask your own questions: adatrace trace-requirement req:FDP_RIP.2.1, adatrace impact-of-commit <sha>,");
        w.WriteLine("adatrace similar-reports \"<text>\", adatrace cypher \"<query>\" (adatrace help lists them all), or connect");
        w.WriteLine("any MCP client to adatrace-mcp and ask in plain words (docs/tools.md).");
        return missed;
    }

    private void CommitImpact(IReadOnlyDictionary<string, IReadOnlyList<string>> expected)
    {
        var sha = expected["commit"][0]["commit:".Length..][..7];
        Step(1, "Commit impact", $"What can commit {sha} affect, and which system tests must be rerun?",
            "(Commit)-[:MODIFIES]->(Subprogram)-[:TRACES_TO*]->(Requirement); (SystemTest)-[:VERIFIES]->(a unit on that chain)");
        var impact = tools.ImpactOfCommit(sha);
        ToolText.Write(w, impact, Shown);
        Verdict("Commit impact", impact.Modified.SequenceEqual(expected["subprograms"])
                                 && impact.Requirements.SequenceEqual(expected["requirements"])
                                 && impact.TestsToRerun.SequenceEqual(expected["tests"]),
            $"{expected["requirements"].Count} requirements and {expected["tests"].Count} system tests, as planted");
    }

    private void StaleReview(IReadOnlyDictionary<string, IReadOnlyList<string>> expected)
    {
        Step(2, "Stale review", "Does every review still cover the code it approved?",
            "(Review)-[:REVIEWED]->(Package)-[:CONTAINS]->(Subprogram)<-[:MODIFIES]-(Commit) with commit.date > review.closedAt");
        var integrity = tools.ReviewIntegrity();
        ToolText.Write(w, integrity);
        Verdict("Stale review", integrity.Stale.Select(s => s.Review).SequenceEqual(expected["review"])
                                && integrity.Stale[0].LaterCommits.SequenceEqual(expected["commits"]),
            $"{expected["review"][0]}, and only that review");
    }

    private void SelfReview(IReadOnlyDictionary<string, IReadOnlyList<string>> expected)
    {
        Step(3, "Review independence", "Was any review performed by an author of the code it reviewed?",
            "(Person)-[:PERFORMED]->(Review)-[:REVIEWED]->(Package)-[:CONTAINS]->(Subprogram)<-[:MODIFIES]-(Commit)<-[:AUTHORED]-(same Person)");
        w.WriteLine("  (same query as step 2; the second half of its answer)");
        var self = tools.ReviewIntegrity().NotIndependent;
        Verdict("Review independence", self.Select(s => s.Review).SequenceEqual(expected["review"])
                                       && self[0].Package == expected["package"][0] && self[0].SfrEnforcing
                                       && self[0].CommitsByReviewer.SequenceEqual(expected["commits"]),
            $"{expected["review"][0]} of {expected["package"][0]}, an SFR-enforcing package");
    }

    private void UnqualifiedTool(IReadOnlyDictionary<string, IReadOnlyList<string>> expected)
    {
        Step(4, "Unqualified tool", "Was every test result produced by a qualified tool?",
            "(TestRun)-[:PRODUCED_BY]->(Tool {qualified: false}); (TestRun)-[:RUN_OF]->(SystemTest)-[:VERIFIES]->()-[:TRACES_TO*]->(Requirement)");
        var evidence = tools.UnqualifiedEvidence();
        ToolText.Write(w, evidence, Shown);
        var found = evidence.Select(e => e.Run).SequenceEqual(expected["run"]) && evidence[0].Test == expected["test"][0];
        if (found && evidence[0].Requirements.Count > 0)
        {
            var requirement = evidence[0].Requirements[0];
            w.WriteLine();
            w.WriteLine($"  The weakness also shows up when someone asks about a requirement it supports (trace-requirement {requirement}):");
            foreach (var finding in tools.TraceRequirement(requirement).Findings) w.WriteLine($"  ! {finding}");
        }
        Verdict("Unqualified tool", found, $"{expected["run"][0]}, and only that run");
    }

    private void NearDuplicates(IReadOnlyDictionary<string, IReadOnlyList<string>> expected)
    {
        var (report, duplicate, related) = (expected["reports"][0], expected["reports"][1], expected["related"][0]);
        var row = tools.Cypher("MATCH (p:ProblemReport {id: $id}) RETURN p.title, p.searchText", new { id = report }).Rows.Single();
        Step(5, "Near-duplicate problem reports", $"New report {report} says: \"{row[0]}\". Have we seen this before?",
            "vector search over ProblemReport text, then (report)-[:MENTIONS]->(Subprogram)<-[:MENTIONS]-(other ProblemReport)");
        var text = (string)row[1]!;
        var similar = tools.SimilarReports(text, 3).Where(r => r.Id != report).ToList();
        ToolText.Write(w, similar, Shown);

        var byMeaning = tools.SimilarReports(text, 100).Where(r => r.Id != report).Select(r => r.Id).ToList();
        var rank = byMeaning.IndexOf(related) + 1;
        w.WriteLine();
        w.WriteLine($"  By meaning alone, {related} ranks {(rank == 0 ? "below the top 100" : $"#{rank} of {byMeaning.Count}")}: its title is just a subprogram name.");
        w.WriteLine($"  The graph reaches it in one hop: {duplicate} and {related} mention the same code.");
        Verdict("Near-duplicate problem reports", similar.Count > 0 && similar[0].Id == duplicate
                                                  && similar[0].Mentions.SequenceEqual(expected["code"])
                                                  && similar[0].OtherReportsOnSameUnits.Contains(related),
            $"{duplicate} by meaning, then real {related} through the code both mention");
    }

    private void RealFindings()
    {
        Section("Trace gaps", "What is untraced, untested or broken?",
            "anti-joins on the TRACES_TO and VERIFIES chains; BrokenTrace nodes from Traceto comments whose target is missing");
        ToolText.Write(w, tools.TraceGaps(), 4);

        // The Ada 2005 rename: the code's packages and Traceto comments say Interfac, the design still says Interface.
        var rename = tools.Cypher("""
            MATCH (:Subprogram)-[:HAS_BROKEN_TRACE]->(b:BrokenTrace) WHERE b.target CONTAINS '.Interfac.'
            WITH count(*) AS links, collect(DISTINCT b.target) AS targets
            OPTIONAL MATCH (d:DesignUnit) WHERE d.id IN [t IN targets | 'design:' + replace(t, '.Interfac.', '.Interface.')]
            RETURN links, size(targets), count(d)
            """).Rows.Single();
        w.WriteLine();
        ToolText.Wrap(w, $"{rename[0]} of the broken links point at FD.Interfac.* units, and for {rename[2]} of their {rename[1]} targets " +
                         "the design has the same unit as FD.Interface.*: the code was renamed for Ada 2005, where interface is a " +
                         "reserved word, and its Traceto comments were renamed with it, away from the design. Most requirements " +
                         "without code are met by the environment rather than by TIS code.", "  ");

        Section("Module classes", "Which packages are SFR-enforcing, SFR-supporting or non-interfering (Common Criteria ADV_TDS)?",
            "(Package)-[:CONTAINS]->(Subprogram)-[:TRACES_TO*]->(Requirement {kind: 'sfr'}); then [:CALLS*] from that code");
        ToolText.Write(w, tools.ClassifyPackages(), Shown);
    }

    // --- layout ---

    private IReadOnlyDictionary<string, IReadOnlyList<string>> Expected(string kind) =>
        planted.SingleOrDefault(p => p.Kind == kind)?.Expected ?? throw new InvalidDataException($"no planted {kind} defect in process.json");

    private void Title(string text)
    {
        w.WriteLine();
        w.WriteLine(text);
        w.WriteLine(new string('=', text.Length));
    }

    private void Step(int n, string name, string question, string path) => Section($"[{n}/5] {name}", question, path);

    private void Section(string name, string question, string path)
    {
        w.WriteLine();
        w.WriteLine(name);
        ToolText.Wrap(w, "Q: " + question, "  ");
        ToolText.Wrap(w, "path: " + path, "  ");
        w.WriteLine();
    }

    private void Verdict(string defect, bool found, string what)
    {
        results.Add((defect, found));
        w.WriteLine();
        w.WriteLine(found ? $"  => found, exactly as planted: {what}" : $"  => NOT found as planted (expected {what}); see generated/ground-truth.md");
    }
}
