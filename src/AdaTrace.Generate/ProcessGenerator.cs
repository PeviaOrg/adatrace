using System.Globalization;
using AdaGraph.Model;

namespace AdaTrace.Generate;

/// <summary>
/// Generates Tokeneer's missing process layer from a seed: who wrote and reviewed what and when, which tool produced
/// each system test result, and two new problem reports. Everything is marked synthetic. Normal data is generated
/// so that it has no defects of the planted kinds (reviewers never write code, reviews close after the package's
/// last change, the test harness in use is qualified); then exactly one instance of each planted defect is added
/// and recorded with the answer a correct query must give.
/// </summary>
public static class ProcessGenerator
{
    public const int DefaultSeed = 42;
    private static readonly DateOnly ProjectStart = new(2003, 3, 3);

    private static readonly (string Name, string Role)[] People =
    [
        ("Ana Ruiz", "developer"), ("Ben Carter", "developer"), ("Chen Liu", "developer"), ("Dara Novak", "developer"),
        ("Eli Brooks", "reviewer"), ("Femi Adeyemi", "reviewer"), ("Gwen Hale", "tester"),
    ];

    public static ProcessDocument Generate(InputGraph input, int seed = DefaultSeed)
    {
        var rng = new Random(seed);
        var g = new Builder();
        var planted = new List<PlantedDefect>();

        var people = People.ToDictionary(p => p.Name, p => g.Node(ProcessLabels.Person, PersonId(p.Name), ("name", p.Name), ("role", p.Role)));
        var developers = People.Where(p => p.Role == "developer").Select(p => p.Name).ToArray();
        var reviewers = People.Where(p => p.Role == "reviewer").Select(p => p.Name).ToArray();
        var tester = People.Single(p => p.Role == "tester").Name;

        // Pick the planted cases first, so normal generation can keep clear of them.
        var impact = PickImpactCommit(input);
        var packages = input.Packages.Keys.ToList();
        var enforcing = packages.Where(input.IsSfrEnforcing).ToList();
        var selfReviewed = Pick(rng, enforcing.Where(p => p != impact.Package && input.Packages[p].Count >= 2).ToList());
        var stale = Pick(rng, packages.Where(p => p != impact.Package && p != selfReviewed && input.Packages[p].Count >= 2).ToList());

        // Commits and one review per package.
        var reviewNumber = 0;
        foreach (var package in packages)
        {
            var subs = input.Packages[package];
            var owner = developers[rng.Next(developers.Length)];
            var day = ProjectStart.AddDays(rng.Next(0, 120));
            var commits = new List<(string Id, DateOnly Date, string Author, List<string> Subs)>();
            for (var i = 0; i < 1 + rng.Next(3); i++)
            {
                var author = i == 0 || rng.Next(5) > 0 ? owner : developers[rng.Next(developers.Length)];
                var touched = subs.OrderBy(_ => rng.Next()).Take(1 + rng.Next(Math.Min(4, subs.Count))).Order(StringComparer.Ordinal).ToList();
                commits.Add(Commit(g, rng, day, author, touched, $"Update {Short(package)}"));
                day = day.AddDays(rng.Next(2, 11));
            }
            if (package == impact.Package)
            {
                commits.Add(Commit(g, rng, day, owner, impact.Subs, $"Rework {Short(package)} failure handling"));
                day = day.AddDays(rng.Next(2, 11));
            }

            var closed = commits.Max(c => c.Date).AddDays(rng.Next(1, 8));
            var reviewer = package == selfReviewed ? owner : reviewers[rng.Next(reviewers.Length)];
            var review = g.Node(ProcessLabels.Review, $"review:R-{++reviewNumber:D3}", ("closedAt", Date(closed)), ("outcome", "approved"));
            g.Edge(ProcessEdgeTypes.Performed, PersonId(reviewer), review);
            g.Edge(ProcessEdgeTypes.Reviewed, review, package);

            if (package == impact.Package)
            {
                var c = commits[^1];
                planted.Add(new PlantedDefect(DefectKinds.CommitImpact,
                    $"Commit {c.Id[7..14]} changes {string.Join(", ", impact.Subs.Select(Short))}: the requirements and system tests it can affect",
                    Expected(("commit", [c.Id]), ("subprograms", impact.Subs), ("requirements", impact.Requirements), ("tests", impact.Tests))));
            }
            if (package == selfReviewed)
            {
                planted.Add(new PlantedDefect(DefectKinds.SelfReview,
                    $"{owner} reviewed {Short(package)}, an SFR-enforcing package they also wrote",
                    Expected(("review", [review]), ("person", [PersonId(owner)]), ("package", [package]),
                        ("commits", commits.Where(c => c.Author == owner).Select(c => c.Id).Order(StringComparer.Ordinal).ToList()))));
            }
            if (package == stale)
            {
                // A fix after the review closed: the review no longer covers the code.
                var late = Commit(g, rng, closed.AddDays(rng.Next(3, 15)), owner, [subs[rng.Next(subs.Count)]], $"Fix {Short(package)} after review");
                planted.Add(new PlantedDefect(DefectKinds.StaleReview,
                    $"Review {review[7..]} of {Short(package)} closed {Date(closed)}, before commit {late.Id[7..14]} on {Date(late.Date)}",
                    Expected(("review", [review]), ("commits", [late.Id]), ("subprograms", late.Subs))));
            }
        }

        // Test runs: one per system test, by the tester, with the qualified harness, except the planted one.
        var qualified = g.Node(ProcessLabels.Tool, "tool:tis-harness-1.2", ("name", "TIS test harness"), ("version", "1.2"), ("qualified", true));
        var unqualified = g.Node(ProcessLabels.Tool, "tool:tis-harness-1.3", ("name", "TIS test harness"), ("version", "1.3"), ("qualified", false));
        var plantedRun = Pick(rng, input.SystemTests.ToList());
        var runDay = new DateOnly(2003, 9, 1);
        foreach (var test in input.SystemTests)
        {
            var run = g.Node(ProcessLabels.TestRun, "run:" + test[5..], ("date", Date(runDay)), ("verdict", "pass"));
            g.Edge(ProcessEdgeTypes.RunOf, run, test);
            g.Edge(ProcessEdgeTypes.Performed, PersonId(tester), run);
            g.Edge(ProcessEdgeTypes.ProducedBy, run, test == plantedRun ? unqualified : qualified);
            if (test == plantedRun)
                planted.Add(new PlantedDefect(DefectKinds.UnqualifiedTool,
                    $"The passing result of {test[5..]} was produced by TIS test harness 1.3, which is not qualified",
                    Expected(("run", [run]), ("test", [test]), ("tool", [unqualified]))));
            runDay = runDay.AddDays(rng.Next(0, 2));
        }

        // Two new reports of the same problem as real fault 15, in other words: one triaged, one not.
        const string Related = "fault:15";
        const string Code = "sub:UserEntry.FailedAccessTokenRemoved(Stats.T)";
        var s1 = g.Node(ProcessLabels.ProblemReport, "fault:S1", ("number", "S1"), ("status", "open"), ("raised", "2004-02-10"),
            ("title", "Station misbehaves when a user pulls the card out after being refused entry"),
            ("text", "After entry is denied, taking the token out of the reader does not put the station back to waiting for the next user; the refused attempt is not cleaned up properly."));
        var s2 = g.Node(ProcessLabels.ProblemReport, "fault:S2", ("number", "S2"), ("status", "open"), ("raised", "2004-02-17"),
            ("title", "Token removal following a failed access attempt leaves user entry in the wrong state"),
            ("text", "If access fails and the user removes the token, the user entry state is not reset as expected and the next user is affected."));
        g.Edge(ProcessEdgeTypes.Mentions, s2, Code);
        planted.Add(new PlantedDefect(DefectKinds.NearDuplicateReports,
            "Reports S1 and S2 restate real fault 15 in other words, and only S2 is linked to code. Search by meaning finds S2 " +
            "from S1, but not fault 15, whose title is just a subprogram name; the graph gets there: S2 mentions that " +
            "subprogram, and so does fault 15",
            Expected(("reports", [s1, s2]), ("related", [Related]), ("code", [Code]))));

        return new ProcessDocument(seed, input.CodeGraphSha256, input.TraceGraphSha256,
            g.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal).ToList(),
            g.Edges.OrderBy(e => e.Type, StringComparer.Ordinal).ThenBy(e => e.From, StringComparer.Ordinal).ThenBy(e => e.To, StringComparer.Ordinal).ToList(),
            planted.OrderBy(p => p.Kind, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// Three subprograms of one package whose trace chains reach 2 requirements and 5 system tests together, as in the
    /// demo script; if no package has such a trio, the one closest to it. Combinations are tried in id order.
    /// </summary>
    private static (string Package, List<string> Subs, List<string> Requirements, List<string> Tests) PickImpactCommit(InputGraph input)
    {
        (int Score, string Package, List<string> Subs, List<string> Reqs, List<string> Tests)? best = null;
        var reqsOf = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        var testsOf = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var (package, subs) in input.Packages)
        {
            foreach (var s in subs)
            {
                reqsOf[s] = input.RequirementsOf(s);
                testsOf[s] = input.TestsOf(s);
            }
            var traced = subs.Where(s => reqsOf[s].Count > 0 || testsOf[s].Count > 0).ToList();
            for (var a = 0; a < traced.Count; a++)
                for (var b = a + 1; b < traced.Count; b++)
                    for (var c = b + 1; c < traced.Count; c++)
                    {
                        List<string> trio = [traced[a], traced[b], traced[c]];
                        var reqs = trio.SelectMany(s => reqsOf[s]).Distinct().Order(StringComparer.Ordinal).ToList();
                        var tests = trio.SelectMany(s => testsOf[s]).Distinct().Order(StringComparer.Ordinal).ToList();
                        var score = Math.Abs(reqs.Count - 2) * 10 + Math.Abs(tests.Count - 5);
                        if (best is null || score < best.Value.Score) best = (score, package, trio, reqs, tests);
                    }
        }
        if (best is not { } found) throw new InvalidOperationException("no package has three traced subprograms");
        return (found.Package, found.Subs, found.Reqs, found.Tests);
    }

    private static (string Id, DateOnly Date, string Author, List<string> Subs) Commit(
        Builder g, Random rng, DateOnly date, string author, List<string> subs, string message)
    {
        var sha = Convert.ToHexStringLower(Bytes(rng, 20));
        var id = g.Node(ProcessLabels.Commit, "commit:" + sha, ("sha", sha), ("date", Date(date)), ("message", message));
        g.Edge(ProcessEdgeTypes.Authored, PersonId(author), id);
        foreach (var sub in subs) g.Edge(ProcessEdgeTypes.Modifies, id, sub);
        return (id, date, author, subs);
    }

    private static byte[] Bytes(Random rng, int n)
    {
        var bytes = new byte[n];
        rng.NextBytes(bytes);
        return bytes;
    }

    private static T Pick<T>(Random rng, List<T> items) =>
        items.Count > 0 ? items[rng.Next(items.Count)] : throw new InvalidOperationException("nothing to pick from");

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Expected(params (string Key, List<string> Ids)[] sets) =>
        sets.ToDictionary(s => s.Key, s => (IReadOnlyList<string>)s.Ids.Order(StringComparer.Ordinal).ToList());

    private static string PersonId(string name) => "person:" + name.ToLowerInvariant().Replace(' ', '.');
    private static string Date(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>"pkg:Admin" -> "Admin", "sub:Admin.Init(T)" -> "Admin.Init".</summary>
    private static string Short(string id) => id.Split(':', 2)[1].Split('(')[0];

    private sealed class Builder
    {
        public List<GraphNode> Nodes { get; } = [];
        public List<GraphEdge> Edges { get; } = [];
        private static readonly IReadOnlyDictionary<string, object> NoProps = new Dictionary<string, object>();

        public string Node(string label, string id, params (string Key, object Value)[] props)
        {
            var map = props.ToDictionary(p => p.Key, p => p.Value);
            map["synthetic"] = true;
            Nodes.Add(new GraphNode(id, label, map));
            return id;
        }

        public void Edge(string type, string from, string to) => Edges.Add(new GraphEdge(type, from, to, NoProps));
    }
}
