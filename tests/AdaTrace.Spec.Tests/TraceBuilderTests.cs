using System.Text.Json;
using AdaAstgen.Tests;
using AdaGraph.Model;
using AdaTrace.Spec.Trace;
using Json.Schema;

namespace AdaTrace.Spec.Tests;

/// <summary>Tokeneer's trace graph, built once from data/tokeneer.</summary>
public sealed class TokeneerTrace
{
    public TokeneerTrace()
    {
        var data = Path.Combine(RepoPaths.Root, "data", "tokeneer");
        Document = TraceBuilder.Build(Path.Combine(data, "docs"), Path.Combine(data, "generated", "code.graph.json"));
        Json = TraceJsonWriter.Write(Document);
    }

    public TraceDocument Document { get; }
    public byte[] Json { get; }
}

/// <summary>The trace graph (docs/schema/trace-v1.md): requirements to code through the formal spec and design.</summary>
public sealed class TraceBuilderTests(TokeneerTrace trace) : IClassFixture<TokeneerTrace>
{
    private IEnumerable<GraphNode> Nodes(string label) => trace.Document.Nodes.Where(n => n.Label == label);
    private IEnumerable<GraphEdge> Edges(string type) => trace.Document.Edges.Where(e => e.Type == type);

    [Fact]
    public void Nodes_come_from_every_document()
    {
        Assert.Equal(12 + 127 + 78, Nodes(TraceLabels.Requirement).Count());
        Assert.Equal(115, Nodes(TraceLabels.SpecUnit).Count());
        Assert.Equal(167, Nodes(TraceLabels.DesignUnit).Count());
        Assert.Equal(33, Nodes(TraceLabels.SystemTest).Count());
        Assert.Equal(54, Nodes(TraceLabels.ProblemReport).Count());
    }

    [Fact]
    public void Requirement_nodes_carry_text_kind_and_source()
    {
        var audit = trace.Document.Nodes.Single(n => n.Id == "req:ScGainInitial.Ass.ValidStart");
        Assert.Equal("The ID Station has valid start-up data.", audit.Props[TraceProps.Text]);
        Assert.Equal("condition", audit.Props[TraceProps.Kind]);
        Assert.Equal("41_1.pdf", audit.Props[TraceProps.Source]);
        Assert.Equal("sfr", trace.Document.Nodes.Single(n => n.Id == "req:FAU_GEN.1.2").Props[TraceProps.Kind]);
        // Table 7's vertical column headers (rotated text) used to leak into this requirement's text.
        Assert.EndsWith("as listed in table 7.", (string)trace.Document.Nodes.Single(n => n.Id == "req:FMT_MOF.1.1").Props[TraceProps.Text], StringComparison.Ordinal);
        Assert.Contains(Edges(TraceEdgeTypes.PartOf), e => e.From == "req:ScGainInitial.Ass.ValidStart" && e.To == "req:ScGainInitial");
    }

    [Fact]
    public void Code_traces_to_the_design_through_its_Traceto_comments()
    {
        Assert.Contains(Edges(TraceEdgeTypes.TracesTo),
            e => e.From == "sub:Door.UpdateDoorAlarm()" && e.To == "design:FD.Latch.UpdateInternalAlarm");
        Assert.True(Edges(TraceEdgeTypes.TracesTo).Count(e => e.From.StartsWith("sub:", StringComparison.Ordinal)) > 150);
    }

    [Fact]
    public void Design_traces_to_spec_and_spec_to_requirements()
    {
        Assert.Contains(Edges(TraceEdgeTypes.TracesTo), e => e.From == "design:FD.UserEntry.UserTokenTorn" && e.To == "spec:FS.UserEntry.UserTokenTorn");
        Assert.Contains(Edges(TraceEdgeTypes.TracesTo), e => e.From == "design:FD.UserEntry.BioCheckRequired" && e.To == "req:FDP_RIP.2.1");
        Assert.Contains(Edges(TraceEdgeTypes.TracesTo), e => e.From == "spec:FS.UserEntry.UserTokenTorn" && e.To == "req:ScGainInitial.Suc.Audit");
    }

    [Fact]
    public void Design_units_may_trace_to_other_design_units()
    {
        // The formal design refines itself: an internal operation traces to the operations that use it.
        Assert.Contains(Edges(TraceEdgeTypes.TracesTo), e => e.From == "design:FD.Latch.UpdateInternalAlarm" && e.To == "design:FD.Door.LockDoor");
        Assert.DoesNotContain(trace.Document.BrokenTraces, b => b.Target == "FD.Door.LockDoor");
        Assert.Contains(trace.Document.BrokenTraces, b => b.Target == "FS.External.TISUserEntryOp"); // the spec has no such unit
    }

    [Fact]
    public void Code_reaches_requirements_through_the_whole_chain()
    {
        // Validation (joern-ada docs/tokeneer-spec-validation.md) found 64 code units that reach a requirement.
        var next = Edges(TraceEdgeTypes.TracesTo).GroupBy(e => e.From).ToDictionary(g => g.Key, g => g.Select(e => e.To).ToList());
        bool ReachesRequirement(string from, int depth) =>
            depth < 6 && next.TryGetValue(from, out var tos) && tos.Any(t => t.StartsWith("req:", StringComparison.Ordinal) || ReachesRequirement(t, depth + 1));

        var reaching = next.Keys.Where(k => k.StartsWith("sub:", StringComparison.Ordinal)).Count(s => ReachesRequirement(s, 0));
        Assert.InRange(reaching, 55, 80);
    }

    [Fact]
    public void Tests_verify_design_units_and_faults_mention_what_they_name()
    {
        Assert.Contains(Edges(TraceEdgeTypes.Verifies), e => e.From == "test:ST.Enrolment.1.FailedBadData1" && e.To == "design:FD.TIS.TISStartup");
        Assert.Contains(Edges(TraceEdgeTypes.Mentions), e => e.From == "fault:14" && e.To == "sub:AdminToken.GetRole()");
    }

    [Fact]
    public void Broken_traces_are_kept_with_a_reason_never_corrected()
    {
        var broken = trace.Document.BrokenTraces;

        Assert.Contains(broken, b => b.Target == "FD.CongfigData.State" && b.From.StartsWith("sub:", StringComparison.Ordinal));
        Assert.DoesNotContain(Edges(TraceEdgeTypes.TracesTo), e => e.To.Contains("CongfigData", StringComparison.Ordinal));
        Assert.All(broken, b => Assert.False(string.IsNullOrWhiteSpace(b.Reason)));
    }

    [Fact]
    public void Output_conforms_to_the_schema_and_every_edge_end_exists_or_is_a_code_node()
    {
        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(RepoPaths.Schemas, "trace-v1.schema.json")),
            new BuildOptions { SchemaRegistry = new SchemaRegistry() });
        using var json = JsonDocument.Parse(trace.Json);
        var results = schema.Evaluate(json.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        Assert.True(results.IsValid, string.Join("\n", (results.Details ?? []).Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")).Take(10)));

        var ids = trace.Document.Nodes.Select(n => n.Id).ToHashSet();
        Assert.All(trace.Document.Edges, e =>
        {
            Assert.True(ids.Contains(e.From) || e.From.StartsWith("sub:", StringComparison.Ordinal), e.From);
            Assert.True(ids.Contains(e.To) || e.To.StartsWith("sub:", StringComparison.Ordinal) || e.To.StartsWith("pkg:", StringComparison.Ordinal), e.To);
        });
    }

    [Fact]
    public void Committed_trace_graph_is_current()
    {
        // data/tokeneer/generated/trace.json must be what the extractor produces from the committed documents.
        var committed = File.ReadAllBytes(Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated", "trace.json"));
        Assert.True(committed.AsSpan().SequenceEqual(trace.Json),
            FirstDifference(committed, trace.Json) + "\nRegenerate: dotnet run --project src/AdaTrace.Cli -- extract-spec --project data/tokeneer");
    }

    private static string FirstDifference(byte[] committed, byte[] built)
    {
        var a = System.Text.Encoding.UTF8.GetString(committed).Split('\n');
        var b = System.Text.Encoding.UTF8.GetString(built).Split('\n');
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var (x, y) = (i < a.Length ? a[i] : "(end)", i < b.Length ? b[i] : "(end)");
            if (x != y) return $"line {i + 1} differs ({a.Length} vs {b.Length} lines)\ncommitted: {x[..Math.Min(400, x.Length)]}\nbuilt:     {y[..Math.Min(400, y.Length)]}";
        }
        return "identical lines";
    }
}
