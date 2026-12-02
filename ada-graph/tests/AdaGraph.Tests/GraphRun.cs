using AdaAstgen.Tests;
using AdaGraph.Build;
using AdaGraph.Input;
using AdaGraph.Model;

namespace AdaGraph.Tests;

/// <summary>Builds a graph from inline Ada sources through the real ada-astgen, and queries it.</summary>
internal sealed class GraphRun
{
    private GraphRun(GraphDocument graph) => Graph = graph;

    public GraphDocument Graph { get; }

    /// <summary>Sources as (file name, text). Fails the test if ada-astgen reports syntax errors, unless allowed.</summary>
    public static GraphRun Of(params (string Name, string Text)[] sources) => Of(allowSyntaxErrors: false, sources);

    public static GraphRun Of(bool allowSyntaxErrors, params (string Name, string Text)[] sources)
    {
        using var dir = new TempDirectory();
        foreach (var (name, text) in sources) dir.Write(Path.Combine("src", name), text);
        var astgen = AstgenRun.Execute(dir.Combine("src"), "-o", dir.Combine("out"));
        if (!allowSyntaxErrors) Assert.True(astgen.ExitCode == 0, "ada-astgen: " + astgen.Stderr);
        return new GraphRun(GraphBuilder.Build(AstReader.Read(astgen.OutputDir)));
    }

    public static GraphRun OfDirectory(string sourceDir)
    {
        using var dir = new TempDirectory();
        var astgen = AstgenRun.Execute(sourceDir, "-o", dir.Combine("out"));
        return new GraphRun(GraphBuilder.Build(AstReader.Read(astgen.OutputDir)));
    }

    public GraphNode Node(string id) =>
        Graph.Nodes.SingleOrDefault(n => n.Id == id)
        ?? throw new Xunit.Sdk.XunitException($"no node {id}; nodes are:\n  {string.Join("\n  ", Graph.Nodes.Select(n => n.Id))}");

    public bool HasNode(string id) => Graph.Nodes.Any(n => n.Id == id);

    public IEnumerable<GraphNode> Nodes(string label) => Graph.Nodes.Where(n => n.Label == label);

    public IEnumerable<string> Ids(string label) => Nodes(label).Select(n => n.Id);

    public IEnumerable<GraphEdge> Edges(string type) => Graph.Edges.Where(e => e.Type == type);

    public bool HasEdge(string type, string from, string to) =>
        Graph.Edges.Any(e => e.Type == type && e.From == from && e.To == to);

    /// <summary>The ids an edge of this type leads to from <paramref name="from"/>, in graph order.</summary>
    public IEnumerable<string> Targets(string type, string from) =>
        Graph.Edges.Where(e => e.Type == type && e.From == from).Select(e => e.To);

    public IEnumerable<string> Sources(string type, string to) =>
        Graph.Edges.Where(e => e.Type == type && e.To == to).Select(e => e.From);
}

internal static class GraphNodeExtensions
{
    public static string Str(this GraphNode node, string prop) =>
        node.Props.TryGetValue(prop, out var v) ? (string)v : throw new Xunit.Sdk.XunitException($"{node.Id} has no '{prop}'");

    public static int Int(this GraphNode node, string prop) =>
        node.Props.TryGetValue(prop, out var v) ? (int)v : throw new Xunit.Sdk.XunitException($"{node.Id} has no '{prop}'");

    public static bool Bool(this GraphNode node, string prop) => node.Props.TryGetValue(prop, out var v) && (bool)v;

    public static IReadOnlyList<string> Strings(this GraphNode node, string prop) =>
        node.Props.TryGetValue(prop, out var v) ? (IReadOnlyList<string>)v : [];

    public static bool Has(this GraphNode node, string prop) => node.Props.ContainsKey(prop);
}
