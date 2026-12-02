namespace AdaGraph.Model;

/// <summary>Relationship types of graph-v1 (docs/schema/graph-v1.md, "Relationships"). The schema's type enum must list exactly these.</summary>
public static class GraphEdgeTypes
{
    public const string Contains = "CONTAINS";
    public const string Calls = "CALLS";
    public const string Reads = "READS";
    public const string Writes = "WRITES";
    public const string FlowsTo = "FLOWS_TO";
    public const string ConstituentOf = "CONSTITUENT_OF";

    public static IReadOnlyList<string> All { get; } = [Contains, Calls, Reads, Writes, FlowsTo, ConstituentOf];
}
