using AdaGraph.Model;

namespace AdaTrace.Generate;

/// <summary>Node labels of process-v1 (docs/schema/process-v1.md).</summary>
public static class ProcessLabels
{
    public const string Person = "Person";
    public const string Commit = "Commit";
    public const string Review = "Review";
    public const string Tool = "Tool";
    public const string TestRun = "TestRun";
    public const string ProblemReport = "ProblemReport";
}

/// <summary>Relationship types of process-v1.</summary>
public static class ProcessEdgeTypes
{
    public const string Authored = "AUTHORED";       // Person -> Commit
    public const string Modifies = "MODIFIES";       // Commit -> Subprogram
    public const string Performed = "PERFORMED";     // Person -> Review | TestRun
    public const string Reviewed = "REVIEWED";       // Review -> Package
    public const string RunOf = "RUN_OF";            // TestRun -> SystemTest
    public const string ProducedBy = "PRODUCED_BY";  // TestRun -> Tool
    public const string Mentions = "MENTIONS";       // ProblemReport -> code or document unit
}

/// <summary>Kinds of planted defect; each has one entry in the ground truth.</summary>
public static class DefectKinds
{
    public const string StaleReview = "stale-review";
    public const string SelfReview = "self-review";
    public const string CommitImpact = "commit-impact";
    public const string UnqualifiedTool = "unqualified-tool";
    public const string NearDuplicateReports = "near-duplicate-reports";
}

/// <summary>A defect the generator planted, with what a correct query must return for it.</summary>
/// <param name="Expected">Named answer sets, e.g. "requirements" and "tests" for a commit's impact; ids sorted.</param>
public sealed record PlantedDefect(string Kind, string Summary, IReadOnlyDictionary<string, IReadOnlyList<string>> Expected);

/// <summary>The generated layer: nodes and edges (every node marked synthetic) plus the planted defects.</summary>
public sealed record ProcessDocument(
    int Seed,
    string CodeGraphSha256,
    string TraceGraphSha256,
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges,
    IReadOnlyList<PlantedDefect> Planted);
