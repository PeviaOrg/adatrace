namespace AdaGraph.Model;

/// <summary>
/// A node. Property values are what Cypher can store: <see cref="string"/>, <see cref="int"/>, <see cref="bool"/>,
/// or an <see cref="IReadOnlyList{T}"/> of strings or of ints (docs/schema/graph-v1.md, "Shape").
/// </summary>
public sealed record GraphNode(string Id, string Label, IReadOnlyDictionary<string, object> Props);

public sealed record GraphEdge(string Type, string From, string To, IReadOnlyDictionary<string, object> Props);

public sealed record Unresolved(string Site, string Name, string Reason);

public sealed record Ambiguous(string Site, string Name, IReadOnlyList<string> Candidates);

public sealed record ParseError(string Site, string Kind);

public sealed record GraphDiagnostics(
    IReadOnlyList<Unresolved> UnresolvedCalls,
    IReadOnlyList<Ambiguous> AmbiguousCalls,
    IReadOnlyList<Unresolved> UnresolvedNames,
    IReadOnlyList<ParseError> ParseErrors);

public sealed record GraphInput(string AstgenVersion, string GrammarCommit, int Files);

/// <summary>
/// A whole graph, in the order graph-v1 writes it: nodes by id, edges by (from, type, to), ordinal.
/// <see cref="Warnings"/> are for the log (e.g. two bodies for one subprogram); they're not part of the contract.
/// </summary>
public sealed record GraphDocument(
    string ToolVersion,
    GraphInput Input,
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges,
    GraphDiagnostics Diagnostics,
    IReadOnlyList<string> Warnings);
