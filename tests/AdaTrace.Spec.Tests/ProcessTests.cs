using System.Text.Json;
using AdaAstgen.Tests;
using AdaTrace.Generate;

namespace AdaTrace.Spec.Tests;

/// <summary>Tokeneer's inputs to the generator, loaded once.</summary>
public sealed class TokeneerProcess
{
    public static readonly string Generated = Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated");
    public InputGraph Input { get; } = InputGraph.Load(Path.Combine(Generated, "code.graph.json"), Path.Combine(Generated, "trace.json"));
    public ProcessDocument Seed42 { get; }

    public TokeneerProcess() => Seed42 = ProcessGenerator.Generate(Input);
}

/// <summary>
/// The synthetic process layer (docs/schema/process-v1.md). The defect checks here are written independently of the
/// generator: each scans the generated JSON by brute force and must find exactly the planted instance, for several
/// seeds, so "the agent found every planted defect" can't be satisfied by accident or by a lucky seed.
/// </summary>
public sealed class ProcessTests(TokeneerProcess tokeneer) : IClassFixture<TokeneerProcess>
{
    public static TheoryData<int> Seeds => [42, 1, 7, 2026];

    [Fact]
    public void Committed_process_layer_and_ground_truth_are_current()
    {
        Assert.True(File.ReadAllBytes(Path.Combine(TokeneerProcess.Generated, "process.json")).AsSpan().SequenceEqual(ProcessJsonWriter.Write(tokeneer.Seed42)),
            "Regenerate: dotnet run --project src/AdaTrace.Cli -- generate --project data/tokeneer");
        Assert.True(File.ReadAllBytes(Path.Combine(TokeneerProcess.Generated, "ground-truth.md")).AsSpan().SequenceEqual(GroundTruthReport.Write(tokeneer.Seed42)));
    }

    [Fact]
    public void The_same_seed_gives_the_same_bytes_and_another_seed_differs()
    {
        Assert.Equal(ProcessJsonWriter.Write(tokeneer.Seed42), ProcessJsonWriter.Write(ProcessGenerator.Generate(tokeneer.Input)));
        Assert.NotEqual(ProcessJsonWriter.Write(tokeneer.Seed42), ProcessJsonWriter.Write(ProcessGenerator.Generate(tokeneer.Input, 7)));
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Every_node_is_synthetic_and_every_edge_joins_known_nodes(int seed)
    {
        var p = Parse(seed);
        var code = CodeIds();

        Assert.All(p.Nodes.Values, n => Assert.True(n.Props.GetProperty("synthetic").GetBoolean(), n.Id));
        Assert.DoesNotContain(p.Nodes.Keys, id => code.Contains(id) || tokeneer.Input.TraceNodes.Contains(id));
        Assert.All(p.Edges, e =>
        {
            Assert.True(p.Nodes.ContainsKey(e.From), e.From);
            Assert.True(p.Nodes.ContainsKey(e.To) || code.Contains(e.To) || tokeneer.Input.TraceNodes.Contains(e.To), e.To);
        });
        Assert.Equal(5, p.Planted.Count);
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Exactly_one_review_is_stale(int seed)
    {
        // A review is stale when a commit changes code in the reviewed package after the review closed.
        var p = Parse(seed);
        var found = (from review in p.Label("Review")
                     from package in p.Out(review.Id, "REVIEWED")
                     from sub in tokeneer.Input.Packages[package]
                     from commit in p.In(sub, "MODIFIES")
                     where string.CompareOrdinal(p.Nodes[commit].Str("date"), review.Str("closedAt")) > 0
                     select (Review: review.Id, Commit: commit)).Distinct().ToList();

        var planted = p.Planted.Single(d => d.Kind == DefectKinds.StaleReview);
        Assert.Equal(planted.Expected["review"], found.Select(f => f.Review).Distinct());
        Assert.Equal(planted.Expected["commits"], found.Select(f => f.Commit).Distinct().Order(StringComparer.Ordinal));
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Exactly_one_review_lacks_independence_and_it_is_of_SFR_enforcing_code(int seed)
    {
        // Independence: nobody reviews a package containing code they committed.
        var p = Parse(seed);
        var found = (from review in p.Label("Review")
                     from reviewer in p.In(review.Id, "PERFORMED")
                     from package in p.Out(review.Id, "REVIEWED")
                     from commit in p.Out(reviewer, "AUTHORED")
                     where p.Out(commit, "MODIFIES").Any(tokeneer.Input.Packages[package].Contains)
                     select (Review: review.Id, Person: reviewer, Package: package)).Distinct().ToList();

        var planted = p.Planted.Single(d => d.Kind == DefectKinds.SelfReview);
        var single = Assert.Single(found);
        Assert.Equal((planted.Expected["review"][0], planted.Expected["person"][0], planted.Expected["package"][0]), single);
        Assert.True(ReachesSfr(single.Package));
    }

    [Theory, MemberData(nameof(Seeds))]
    public void Exactly_one_test_result_comes_from_an_unqualified_tool(int seed)
    {
        var p = Parse(seed);
        var found = p.Label("TestRun").Where(run => p.Out(run.Id, "PRODUCED_BY").Any(t => !p.Nodes[t].Props.GetProperty("qualified").GetBoolean())).ToList();

        var planted = p.Planted.Single(d => d.Kind == DefectKinds.UnqualifiedTool);
        Assert.Equal(planted.Expected["run"], found.Select(r => r.Id));
        Assert.Equal(planted.Expected["test"], p.Out(found[0].Id, "RUN_OF"));
    }

    [Fact]
    public void The_impact_commit_reaches_two_requirements_and_five_tests_through_the_trace_chain()
    {
        // Recomputed here from trace.json, not from the generator's InputGraph.
        var p = Parse(42);
        var planted = p.Planted.Single(d => d.Kind == DefectKinds.CommitImpact);
        var subs = p.Out(planted.Expected["commit"][0], "MODIFIES").ToList();
        var (reqs, tests) = TraceReach(subs);

        Assert.Equal(planted.Expected["subprograms"], subs.Order(StringComparer.Ordinal));
        Assert.Equal(planted.Expected["requirements"], reqs);
        Assert.Equal(planted.Expected["tests"], tests);
        Assert.Equal((2, 5), (reqs.Count, tests.Count));
    }

    [Fact]
    public void Synthetic_reports_restate_a_real_fault_and_only_one_is_linked_to_code()
    {
        var p = Parse(42);
        var planted = p.Planted.Single(d => d.Kind == DefectKinds.NearDuplicateReports);

        Assert.Equal(["fault:S1", "fault:S2"], planted.Expected["reports"]);
        Assert.Empty(p.Out("fault:S1", "MENTIONS"));
        Assert.Equal(planted.Expected["code"], p.Out("fault:S2", "MENTIONS"));
        Assert.Contains("fault:15", tokeneer.Input.TraceNodes);
    }

    // --- independent helpers over the JSON ---

    private sealed record Node(string Id, string Label, JsonElement Props)
    {
        public string Str(string name) => Props.GetProperty(name).GetString()!;
    }

    private sealed record Planted(string Kind, Dictionary<string, List<string>> Expected);

    private sealed record Parsed(Dictionary<string, Node> Nodes, List<(string Type, string From, string To)> Edges, List<Planted> Planted)
    {
        public IEnumerable<Node> Label(string label) => Nodes.Values.Where(n => n.Label == label).OrderBy(n => n.Id, StringComparer.Ordinal);
        public IEnumerable<string> Out(string from, string type) => Edges.Where(e => e.Type == type && e.From == from).Select(e => e.To);
        public IEnumerable<string> In(string to, string type) => Edges.Where(e => e.Type == type && e.To == to).Select(e => e.From);
    }

    private Parsed Parse(int seed)
    {
        var doc = seed == 42 ? tokeneer.Seed42 : ProcessGenerator.Generate(tokeneer.Input, seed);
        var root = JsonDocument.Parse(ProcessJsonWriter.Write(doc)).RootElement;
        var nodes = root.GetProperty("nodes").EnumerateArray()
            .Select(n => new Node(n.GetProperty("id").GetString()!, n.GetProperty("label").GetString()!, n.GetProperty("props")))
            .ToDictionary(n => n.Id);
        var edges = root.GetProperty("edges").EnumerateArray()
            .Select(e => (e.GetProperty("type").GetString()!, e.GetProperty("from").GetString()!, e.GetProperty("to").GetString()!)).ToList();
        var planted = root.GetProperty("planted").EnumerateArray().Select(d => new Planted(d.GetProperty("kind").GetString()!,
            d.GetProperty("expected").EnumerateObject().ToDictionary(x => x.Name, x => x.Value.EnumerateArray().Select(v => v.GetString()!).ToList()))).ToList();
        return new Parsed(nodes, edges, planted);
    }

    private static HashSet<string> CodeIds()
    {
        using var code = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TokeneerProcess.Generated, "code.graph.json")));
        return code.RootElement.GetProperty("nodes").EnumerateArray().Select(n => n.GetProperty("id").GetString()!).ToHashSet();
    }

    private static (List<string> Requirements, List<string> Tests) TraceReach(IEnumerable<string> subs)
    {
        using var trace = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TokeneerProcess.Generated, "trace.json")));
        var edges = trace.RootElement.GetProperty("edges").EnumerateArray()
            .Select(e => (Type: e.GetProperty("type").GetString()!, From: e.GetProperty("from").GetString()!, To: e.GetProperty("to").GetString()!)).ToList();
        var reached = new HashSet<string>();
        var frontier = new Queue<string>(subs);
        while (frontier.TryDequeue(out var n))
            foreach (var e in edges.Where(e => e.Type == "TRACES_TO" && e.From == n))
                if (reached.Add(e.To)) frontier.Enqueue(e.To);
        var reqs = reached.Where(r => r.StartsWith("req:", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        var tests = edges.Where(e => e.Type == "VERIFIES" && reached.Contains(e.To)).Select(e => e.From).Distinct().Order(StringComparer.Ordinal).ToList();
        return (reqs, tests);
    }

    private bool ReachesSfr(string package)
    {
        using var trace = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TokeneerProcess.Generated, "trace.json")));
        var sfrs = trace.RootElement.GetProperty("nodes").EnumerateArray()
            .Where(n => n.GetProperty("label").GetString() == "Requirement" && n.GetProperty("props").GetProperty("kind").GetString() == "sfr")
            .Select(n => n.GetProperty("id").GetString()!).ToHashSet();
        return tokeneer.Input.Packages[package].Any(s => TraceReach([s]).Requirements.Any(sfrs.Contains));
    }
}
