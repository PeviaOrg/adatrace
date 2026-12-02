using System.Text.Json;
using System.Text.Json.Nodes;
using AdaAstgen.Tests;
using AdaGraph.Model;
using Json.Schema;

namespace AdaGraph.Tests;

/// <summary>The graph-v1 contract (docs/schema/graph-v1.schema.json) accepts a valid graph and rejects broken ones.</summary>
public sealed class GraphSchemaTests
{
    private static readonly string SamplePath =
        Path.Combine(RepoPaths.Root, "ada-graph", "tests", "AdaGraph.Tests", "samples", "sample.graph.json");

    [Fact]
    public void Sample_graph_is_valid()
    {
        var results = Evaluate(File.ReadAllText(SamplePath));

        Assert.True(results.IsValid, Errors(results));
    }

    [Fact]
    public void Rejects_another_schema_version()
    {
        Assert.False(EvaluateMutated(g => g["schemaVersion"] = 2).IsValid);
    }

    [Fact]
    public void Rejects_an_unknown_label()
    {
        Assert.False(EvaluateMutated(g => g["nodes"]![0]!["label"] = "Module").IsValid);
    }

    [Fact]
    public void Rejects_an_id_whose_prefix_does_not_match_its_label()
    {
        Assert.False(EvaluateMutated(g => g["nodes"]![0]!["id"] = "pkg:door.adb").IsValid);
    }

    [Fact]
    public void Rejects_a_node_missing_a_required_property()
    {
        Assert.False(EvaluateMutated(g => g["nodes"]![4]!["props"]!.AsObject().Remove("kind")).IsValid);
    }

    [Fact]
    public void Rejects_a_property_value_Cypher_cannot_store()
    {
        Assert.False(EvaluateMutated(g => g["nodes"]![3]!["props"]!["nested"] = new JsonObject { ["a"] = 1 }).IsValid);
        Assert.False(EvaluateMutated(g => g["nodes"]![3]!["props"]!["mixed"] = new JsonArray("a", 1)).IsValid);
    }

    [Fact]
    public void Rejects_a_call_edge_without_sites()
    {
        var calls = FindEdge("CALLS");
        Assert.False(EvaluateMutated(g => g["edges"]![calls]!["props"] = new JsonObject()).IsValid);
    }

    [Fact]
    public void Rejects_a_data_flow_edge_without_via()
    {
        var flows = FindEdge("FLOWS_TO");
        Assert.False(EvaluateMutated(g => g["edges"]![flows]!["props"] = new JsonObject()).IsValid);
    }

    [Fact]
    public void Schema_labels_match_the_label_constants()
    {
        var labels = SchemaEnum("node", "label");

        Assert.Equal(GraphLabels.All.Order(StringComparer.Ordinal), labels.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Schema_relationship_types_match_the_edge_type_constants()
    {
        var types = SchemaEnum("edge", "type");

        Assert.Equal(GraphEdgeTypes.All.Order(StringComparer.Ordinal), types.Order(StringComparer.Ordinal));
    }

    private static int FindEdge(string type)
    {
        var edges = JsonNode.Parse(File.ReadAllText(SamplePath))!["edges"]!.AsArray();
        return edges.Select((e, i) => (e, i)).First(x => (string)x.e!["type"]! == type).i;
    }

    private static IEnumerable<string> SchemaEnum(string def, string property)
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(RepoPaths.Schemas, "graph-v1.schema.json")))!;
        return schema["$defs"]![def]!["properties"]![property]!["enum"]!.AsArray().Select(v => (string)v!);
    }

    private static EvaluationResults EvaluateMutated(Action<JsonNode> mutate)
    {
        var graph = JsonNode.Parse(File.ReadAllText(SamplePath))!;
        mutate(graph);
        return Evaluate(graph.ToJsonString());
    }

    private static EvaluationResults Evaluate(string json)
    {
        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(RepoPaths.Schemas, "graph-v1.schema.json")),
            new BuildOptions { SchemaRegistry = new SchemaRegistry() });
        using var document = JsonDocument.Parse(json);
        return schema.Evaluate(document.RootElement.Clone(), new EvaluationOptions { OutputFormat = OutputFormat.List });
    }

    private static string Errors(EvaluationResults results) =>
        string.Join("\n", (results.Details ?? [])
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Key}: {e.Value}"))
            .Take(10));
}
