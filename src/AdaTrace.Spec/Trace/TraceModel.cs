using AdaGraph.Model;

namespace AdaTrace.Spec.Trace;

/// <summary>Node labels of trace-v1 (docs/schema/trace-v1.md). The schema's label enum must list exactly these.</summary>
public static class TraceLabels
{
    public const string Requirement = "Requirement";
    public const string SpecUnit = "SpecUnit";
    public const string DesignUnit = "DesignUnit";
    public const string SystemTest = "SystemTest";
    public const string ProblemReport = "ProblemReport";

    public static IReadOnlyList<string> All { get; } = [Requirement, SpecUnit, DesignUnit, SystemTest, ProblemReport];
}

/// <summary>Relationship types of trace-v1.</summary>
public static class TraceEdgeTypes
{
    public const string TracesTo = "TRACES_TO";
    public const string PartOf = "PART_OF";
    public const string Verifies = "VERIFIES";
    public const string Mentions = "MENTIONS";

    public static IReadOnlyList<string> All { get; } = [TracesTo, PartOf, Verifies, Mentions];
}

/// <summary>Property names of trace-v1.</summary>
public static class TraceProps
{
    public const string ReqId = "reqId";
    public const string Kind = "kind";
    public const string Source = "source";
    public const string Text = "text";
    public const string Title = "title";
    public const string Category = "category";
    public const string UnitId = "unitId";
    public const string File = "file";
    public const string Line = "line";
    public const string Section = "section";
    public const string Description = "description";
    public const string TestId = "testId";
    public const string Name = "name";
    public const string Purpose = "purpose";
    public const string Number = "number";
    public const string Raised = "raised";
    public const string Investigated = "investigated";
    public const string Classification = "classification";
    public const string Status = "status";
    public const string Site = "site";
}

/// <summary>Every trace-v1 id format, in one place.</summary>
public static class TraceIds
{
    public static string Requirement(string reqId) => "req:" + reqId;
    public static string SpecUnit(string unitId) => "spec:" + unitId;
    public static string DesignUnit(string unitId) => "design:" + unitId;
    public static string SystemTest(string testId) => "test:" + testId;
    public static string ProblemReport(int number) => "fault:" + number;
}

/// <summary>Requirement kinds.</summary>
public static class RequirementKinds
{
    public const string Scenario = "scenario";
    public const string Condition = "condition";
    public const string Sfr = "sfr";
}

/// <summary>A trace link whose target is defined nowhere. A real defect of the project's trace: kept, never corrected.</summary>
public sealed record BrokenTrace(string From, string Target, string Site, string Reason);

/// <summary>Document text that looked like a requirement, test or report but couldn't be used as one.</summary>
public sealed record Unparsed(string Document, string Text, string Reason);

public sealed record SourceDocument(string Path, string Sha256);

/// <summary>A whole trace graph, sorted as trace-v1 writes it. Node and edge records are graph-v1's.</summary>
public sealed record TraceDocument(
    string ToolVersion,
    string CodeGraphSha256,
    IReadOnlyList<SourceDocument> Documents,
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges,
    IReadOnlyList<BrokenTrace> BrokenTraces,
    IReadOnlyList<Unparsed> Unparsed);
