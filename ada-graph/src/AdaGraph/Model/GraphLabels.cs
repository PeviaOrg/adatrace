namespace AdaGraph.Model;

/// <summary>Node labels of graph-v1 (docs/schema/graph-v1.md, "Nodes"). The schema's label enum must list exactly these.</summary>
public static class GraphLabels
{
    public const string File = "File";
    public const string Package = "Package";
    public const string Subprogram = "Subprogram";
    public const string Parameter = "Parameter";
    public const string Variable = "Variable";
    public const string TypeDecl = "TypeDecl";

    public static IReadOnlyList<string> All { get; } = [File, Package, Subprogram, Parameter, Variable, TypeDecl];

    /// <summary>
    /// Extra label every node gets when loaded into a Cypher database, with an index on <c>id</c>, so edges can find
    /// their ends quickly. Not a graph-v1 label: it exists only in the loaded database.
    /// </summary>
    public const string LoadLabel = "AdaNode";
}
