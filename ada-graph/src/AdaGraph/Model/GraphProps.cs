namespace AdaGraph.Model;

/// <summary>Property names of graph-v1 nodes and relationships (docs/schema/graph-v1.md). All of them, in one place.</summary>
public static class GraphProps
{
    // Shared
    public const string QName = "qname";
    public const string Name = "name";
    public const string Kind = "kind";
    public const string File = "file";
    public const string Line = "line";
    public const string Type = "type";
    public const string Doc = "doc";
    public const string SparkMode = "sparkMode";

    // File
    public const string Path = "path";
    public const string Sha256 = "sha256";
    public const string LineCount = "lineCount";
    public const string ErrorCount = "errorCount";

    // Package
    public const string BodyFile = "bodyFile";
    public const string BodyLine = "bodyLine";
    public const string IsGeneric = "isGeneric";

    // Subprogram
    public const string EndLine = "endLine";
    public const string SpecFile = "specFile";
    public const string SpecLine = "specLine";
    public const string Signature = "signature";
    public const string Pre = "pre";
    public const string Post = "post";
    public const string Global = "global";
    public const string Depends = "depends";
    public const string RefinedGlobal = "refinedGlobal";
    public const string RefinedDepends = "refinedDepends";
    public const string TraceUnit = "traceUnit";
    public const string TraceTo = "traceTo";
    public const string SourceHash = "sourceHash";
    public const string IsExternal = "isExternal";

    // Parameter
    public const string Mode = "mode";
    public const string Index = "index";

    // Relationships
    public const string Sites = "sites";
    public const string Source = "source";
    public const string Via = "via";
}

/// <summary>Enumerated property values of graph-v1.</summary>
public static class GraphValues
{
    public const string Procedure = "procedure";
    public const string Function = "function";

    public const string ModeIn = "in";

    public const string VariableObject = "object";
    public const string VariableConstant = "constant";
    public const string VariableAbstractState = "abstract_state";

    public const string SourceGlobal = "global";
    public const string SourceBody = "body";

    public const string ParseError = "ERROR";
    public const string ParseMissing = "MISSING";
}
