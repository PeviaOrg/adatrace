using System.Text;
using System.Text.Json;
using AdaAstgen.Tests;
using AdaGraph.Input;
using AdaGraph.Model;
using AdaGraph.Output;
using Json.Schema;

namespace AdaGraph.Tests;

/// <summary>The graph of tests/fixtures: built once per class.</summary>
public sealed class FixtureGraph
{
    public FixtureGraph()
    {
        Run = GraphRun.OfDirectory(RepoPaths.Fixtures);
        Json = GraphJsonWriter.Write(Run.Graph);
    }

    internal GraphRun Run { get; }
    public byte[] Json { get; }
}

/// <summary>Every fixture converts; the result matches its golden file, the schema, and ada2cpg's subprogram names.</summary>
public sealed class FixtureGraphTests(FixtureGraph fixtures) : IClassFixture<FixtureGraph>
{
    [Fact]
    public void Fixtures_graph_matches_golden()
    {
        GraphGolden.Check("fixtures.graph.json", fixtures.Json);
    }

    [Fact]
    public void Fixtures_graph_conforms_to_the_schema()
    {
        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(RepoPaths.Schemas, "graph-v1.schema.json")),
            new BuildOptions { SchemaRegistry = new SchemaRegistry() });
        using var document = JsonDocument.Parse(fixtures.Json);
        var results = schema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });

        var errors = (results.Details ?? []).Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")).Take(10);
        Assert.True(results.IsValid, string.Join("\n", errors));
    }

    [Fact]
    public void Output_is_deterministic()
    {
        Assert.Equal(fixtures.Json, GraphJsonWriter.Write(GraphRun.OfDirectory(RepoPaths.Fixtures).Graph));
    }

    [Fact]
    public void Output_is_utf8_without_bom_with_lf_line_endings()
    {
        Assert.False(fixtures.Json.AsSpan().StartsWith(Encoding.UTF8.Preamble));
        Assert.DoesNotContain((byte)'\r', fixtures.Json);
        Assert.Equal((byte)'\n', fixtures.Json[^1]);
    }

    [Fact]
    public void Subprogram_full_names_equal_ada2cpg_method_full_names()
    {
        // ada2cpg's METHOD.FULL_NAMEs for the fixtures, copied from joern-ada's tools/joern-check.expected (the Joern
        // frontend ada-graph keeps names compatible with); '<...>' ones are synthetic.
        var ada2cpg = File.ReadAllLines(Path.Combine(RepoPaths.Root, "ada-graph", "tests", "AdaGraph.Tests", "ada2cpg-method-full-names.expected"))
            .Where(l => l.Length > 0 && !l.Contains('<')).Order(StringComparer.Ordinal);
        var adaGraph = fixtures.Run.Nodes(GraphLabels.Subprogram).Select(n => n.Id["sub:".Length..]).Order(StringComparer.Ordinal);

        Assert.Equal(ada2cpg, adaGraph);
    }

    [Fact]
    public void Every_contained_node_and_edge_end_exists()
    {
        var ids = fixtures.Run.Graph.Nodes.Select(n => n.Id).ToHashSet();

        Assert.All(fixtures.Run.Graph.Edges, e => Assert.True(ids.Contains(e.From) && ids.Contains(e.To), $"{e.Type} {e.From} -> {e.To}"));
        Assert.All(fixtures.Run.Graph.Nodes.Where(n => n.Label != GraphLabels.File),
            n => Assert.Contains(fixtures.Run.Graph.Edges, e => e.Type == GraphEdgeTypes.Contains && e.To == n.Id));
    }

    [Fact]
    public void Syntax_errors_are_reported_with_their_site_and_do_not_stop_the_build()
    {
        var g = GraphRun.OfDirectory(RepoPaths.InvalidFixtures);

        Assert.NotEmpty(g.Graph.Diagnostics.ParseErrors);
        Assert.All(g.Graph.Diagnostics.ParseErrors, e => Assert.StartsWith("broken_syntax.adb:", e.Site));
        Assert.True(g.Node("file:broken_syntax.adb").Int(GraphProps.ErrorCount) > 0);
    }
}

/// <summary>Rebuilt text equals ada2cpg's normalizeSpace of the exact source slice, for every node of every fixture.</summary>
public sealed class AstTextTests(FixtureAstOutput fixtures) : IClassFixture<FixtureAstOutput>
{
    [Fact]
    public void Normalized_text_of_every_node_equals_the_whitespace_collapsed_source()
    {
        var run = AstReader.Read(fixtures.OutputDir);
        foreach (var file in run.Files)
        {
            var bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Fixtures, file.Path));
            foreach (var node in file.Root.Descendants().Prepend(file.Root))
            {
                var slice = Encoding.UTF8.GetString(bytes, node.Start.Byte, node.End.Byte - node.Start.Byte);
                var expected = string.Join(' ', slice.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                Assert.True(expected == Ada.AstText.Of(node), $"{node.Id}: expected '{expected}', got '{Ada.AstText.Of(node)}'");
            }
        }
    }
}
