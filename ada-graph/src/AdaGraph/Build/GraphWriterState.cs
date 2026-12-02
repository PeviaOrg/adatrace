using AdaGraph.Model;

namespace AdaGraph.Build;

/// <summary>
/// The graph while it's being built: nodes by id, edges by (type, from, to), so a repeated edge is added once.
/// <see cref="ToDocument"/> sorts everything into graph-v1's order.
/// </summary>
public sealed class GraphWriterState
{
    private readonly Dictionary<string, GraphNode> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Type, string From, string To), GraphEdge> _edges = [];

    public List<Unresolved> UnresolvedCalls { get; } = [];
    public List<Ambiguous> AmbiguousCalls { get; } = [];
    public List<Unresolved> UnresolvedNames { get; } = [];
    public List<ParseError> ParseErrors { get; } = [];
    public List<string> Warnings { get; } = [];

    public void AddNode(string id, string label, Dictionary<string, object> props)
    {
        if (!_nodes.TryAdd(id, new GraphNode(id, label, props)))
            throw new InvalidOperationException($"ada-graph bug: node {id} added twice");
    }

    public bool HasNode(string id) => _nodes.ContainsKey(id);

    /// <summary>Adds an edge, or returns the existing one with the same type and ends.</summary>
    public GraphEdge AddEdge(string type, string from, string to, Dictionary<string, object>? props = null)
    {
        if (_edges.TryGetValue((type, from, to), out var existing)) return existing;
        var edge = new GraphEdge(type, from, to, props ?? []);
        _edges[(type, from, to)] = edge;
        return edge;
    }

    public GraphDocument ToDocument(string toolVersion, GraphInput input) => new(
        toolVersion,
        input,
        _nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToList(),
        _edges.Values
            .OrderBy(e => e.From, StringComparer.Ordinal).ThenBy(e => e.Type, StringComparer.Ordinal).ThenBy(e => e.To, StringComparer.Ordinal)
            .ToList(),
        new GraphDiagnostics(BySite(UnresolvedCalls, u => u.Site), BySite(AmbiguousCalls, a => a.Site),
            BySite(UnresolvedNames, u => u.Site), BySite(ParseErrors, p => p.Site)),
        Warnings.ToList());

    /// <summary>Sorted by path (ordinal), then line and column numerically.</summary>
    private static List<T> BySite<T>(IEnumerable<T> items, Func<T, string> site) =>
        items.Select(i => (Item: i, Parts: SiteParts(site(i))))
            .OrderBy(x => x.Parts.Path, StringComparer.Ordinal).ThenBy(x => x.Parts.Line).ThenBy(x => x.Parts.Col)
            .Select(x => x.Item).ToList();

    private static (string Path, int Line, int Col) SiteParts(string site)
    {
        var colon2 = site.LastIndexOf(':');
        var colon1 = site.LastIndexOf(':', colon2 - 1);
        return (site[..colon1], int.Parse(site[(colon1 + 1)..colon2]), int.Parse(site[(colon2 + 1)..]));
    }
}
