namespace AdaTrace.Tools;

// Results of the AdaTrace tools. Ids are the store's node ids (docs/store.md); every list is sorted.

/// <summary>What the graph holds: the description of its layers and rules, and node and relationship counts.</summary>
public sealed record Overview(string About, IReadOnlyList<LabelCount> Nodes, long Relationships);

public sealed record LabelCount(string Label, long Count);

/// <summary>A search hit: a candidate to check in the graph, never a verdict.</summary>
public sealed record SearchHit(string Id, string Label, double Score, string Text);

/// <summary>A unit on a trace chain, with its label.</summary>
public sealed record Unit(string Id, string Label);

/// <summary>A system test, with each recorded run and the tool that produced it.</summary>
public sealed record TestEvidence(string Test, IReadOnlyList<RunEvidence> Runs);

public sealed record RunEvidence(string Run, string Verdict, string Date, string Tool, bool ToolQualified);

/// <summary>Where a requirement stands: what refines and implements it, what tests it, and how good the evidence is.</summary>
public sealed record RequirementTrace(
    string Id, string Kind, string Text,
    IReadOnlyList<string> Parts,
    IReadOnlyList<Unit> SpecAndDesign,
    IReadOnlyList<string> Code,
    IReadOnlyList<TestEvidence> Tests,
    IReadOnlyList<string> Findings);

/// <summary>What one commit can affect.</summary>
public sealed record CommitImpact(
    string Commit, string Date, string Author, string Message,
    IReadOnlyList<string> Modified,
    IReadOnlyList<string> Requirements,
    IReadOnlyList<string> TestsToRerun,
    IReadOnlyList<string> Callers,
    IReadOnlyList<string> RequirementsViaCallers,
    IReadOnlyList<string> ReviewsInvalidated);

public sealed record StaleReview(string Review, string Package, string ClosedAt, IReadOnlyList<string> LaterCommits);

public sealed record SelfReview(string Review, string Person, string Package, bool SfrEnforcing, IReadOnlyList<string> CommitsByReviewer);

public sealed record ReviewIntegrity(IReadOnlyList<StaleReview> Stale, IReadOnlyList<SelfReview> NotIndependent);

/// <summary>A test result produced by a tool that isn't qualified, and the requirements whose evidence it weakens.</summary>
public sealed record UnqualifiedEvidence(string Run, string Test, string Tool, IReadOnlyList<string> Requirements);

/// <summary>A problem report like the query, the units it mentions, and other reports on those units.</summary>
public sealed record SimilarReport(string Id, string Title, double Score, bool Synthetic, IReadOnlyList<string> Mentions, IReadOnlyList<string> OtherReportsOnSameUnits);

public sealed record BrokenTraceLink(string From, string Target, string Reason, string Site);

/// <summary>Trace gaps, each list capped; the counts are complete.</summary>
public sealed record TraceGaps(
    int RequirementsWithoutCode, IReadOnlyList<string> RequirementsWithoutCodeSample,
    int RequirementsWithoutTests, IReadOnlyList<string> RequirementsWithoutTestsSample,
    int UntracedEnforcingCode, IReadOnlyList<string> UntracedEnforcingCodeSample,
    int BrokenTraces, IReadOnlyList<BrokenTraceLink> BrokenTracesSample);

/// <summary>Common Criteria module classes (ADV_TDS), computed from the graph.</summary>
public sealed record PackageClasses(
    IReadOnlyList<string> SfrEnforcing, IReadOnlyList<string> SfrSupporting, IReadOnlyList<string> NonInterfering,
    IReadOnlyList<Flow> FlowsIntoEnforcingFromNonInterfering);

public sealed record Flow(string From, string To, IReadOnlyList<string> Via);

/// <summary>A data-flow path between two variables or parameters, with the subprograms each step goes through.</summary>
public sealed record DataFlowPath(string From, string To, IReadOnlyList<Flow> Steps);

/// <summary>Rows of a read-only Cypher query.</summary>
public sealed record CypherRows(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, bool Truncated);
