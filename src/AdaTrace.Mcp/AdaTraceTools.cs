using System.ComponentModel;
using System.Text.Encodings.Web;
using System.Text.Json;
using AdaTrace.Search;
using AdaTrace.Tools;
using ModelContextProtocol.Server;
using Relate.Net;

namespace AdaTrace.Mcp;

/// <summary>The open store and the query embedder; each tool call gets its own connection.</summary>
public sealed class ToolHost(RelateDatabase db, Embedder embedder) : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Runs one tool and returns its result as JSON; a bad argument becomes an error message, not a crash.</summary>
    public string Run<T>(Func<TraceTools, T> tool)
    {
        try
        {
            using var conn = db.Connect();
            return JsonSerializer.Serialize(tool(new TraceTools(conn, embedder)), Json);
        }
        catch (Exception e) when (e is ArgumentException or RelateException)
        {
            return JsonSerializer.Serialize(new { error = e.Message }, Json);
        }
    }

    public void Dispose()
    {
        embedder.Dispose();
        db.Dispose();
    }
}

/// <summary>
/// The AdaTrace tools (docs/tools.md). Descriptions are written for the agent: what each answers, and that verdicts
/// come from graph links while search results are only candidates.
/// </summary>
[McpServerToolType]
public static class AdaTraceTools
{
    private const string Overview = """
        AdaTrace: certification traceability for Tokeneer ID Station (SPARK Ada, Common Criteria EAL5) as one graph.
        Real data: the code graph (Package, Subprogram, Variable, Parameter, File; CALLS, CONTAINS, READS, WRITES,
        FLOWS_TO from SPARK contracts), requirements (Requirement: 12 SRS scenarios, 127 conditions, 78 Protection
        Profile SFRs), the formal spec and design (SpecUnit, DesignUnit), 33 system tests (SystemTest), Tokeneer's
        fault log (ProblemReport 1-54), TRACES_TO links from code Traceto comments through design and spec to
        requirements, VERIFIES from tests to design units, MENTIONS from faults, and 81 broken trace links (BrokenTrace).
        Synthetic data (synthetic: true): Person, Commit (MODIFIES subprograms), Review (REVIEWED packages), Tool,
        TestRun (RUN_OF tests, PRODUCED_BY tools), ProblemReport S1 and S2. data/tokeneer/generated/ground-truth.md
        lists the defects planted in the synthetic data.
        Rules: verdicts come from graph links only. aiSummary (on code) and search results are AI-made aids for
        finding things, never evidence. Common Criteria terms: an SFR-enforcing package has code that traces to an SFR.
        """;

    [McpServerTool(Name = "overview", ReadOnly = true), Description("What the AdaTrace graph holds (real and synthetic), node counts per label, and how to use the tools. Call this first.")]
    public static string GetOverview(ToolHost host) => host.Run(t => new
    {
        about = Overview,
        nodes = t.Cypher("MATCH (n) RETURN labels(n)[0] AS label, count(*) AS count ORDER BY label").Rows,
    });

    [McpServerTool(Name = "search", ReadOnly = true), Description("Find nodes by meaning (local embedding model). Returns candidates with a similarity score, never verdicts: confirm in the graph with the other tools.")]
    public static string Search(ToolHost host,
        [Description("What to look for, in plain words")] string text,
        [Description("Optional node label: Subprogram, Package, Requirement, SpecUnit, DesignUnit, SystemTest or ProblemReport")] string? label = null,
        [Description("How many results, 1-100")] int limit = 10)
        => host.Run(t => t.Search(text, label, limit));

    [McpServerTool(Name = "trace_requirement", ReadOnly = true), Description("A requirement's whole trace: its parts, the spec and design units and code that trace to it, the system tests that verify it, their recorded runs and tools, and findings (no code, no test, unqualified evidence).")]
    public static string TraceRequirement(ToolHost host, [Description("Requirement id, e.g. req:FAU_GEN.1.1 or req:ScGainInitial")] string id)
        => host.Run(t => t.TraceRequirement(id));

    [McpServerTool(Name = "impact_of_commit", ReadOnly = true), Description("What a commit can affect: the subprograms it modifies, the requirements their trace chains reach, the system tests to rerun, callers (up to 2 hops) and their requirements, and reviews it outdates.")]
    public static string ImpactOfCommit(ToolHost host, [Description("Commit sha (a prefix of 7 or more characters) or commit id")] string commit)
        => host.Run(t => t.ImpactOfCommit(commit));

    [McpServerTool(Name = "review_integrity", ReadOnly = true), Description("Process checks on reviews: reviews closed before a later commit changed the reviewed code (stale), and reviews performed by an author of the reviewed code (not independent), flagged when the package is SFR-enforcing.")]
    public static string ReviewIntegrity(ToolHost host) => host.Run(t => t.ReviewIntegrity());

    [McpServerTool(Name = "unqualified_evidence", ReadOnly = true), Description("Test results produced by a tool that is not qualified, and the requirements whose verification evidence they are.")]
    public static string UnqualifiedEvidence(ToolHost host) => host.Run(t => t.UnqualifiedEvidence());

    [McpServerTool(Name = "similar_reports", ReadOnly = true), Description("Problem reports similar in meaning to the text, each with the units (code, design) it mentions and other reports on those same units. Use for 'has this problem been seen before?'.")]
    public static string SimilarReports(ToolHost host, [Description("A problem description")] string text, [Description("How many similar reports, 1-100")] int limit = 5)
        => host.Run(t => t.SimilarReports(text, limit));

    [McpServerTool(Name = "trace_gaps", ReadOnly = true), Description("Gaps in the trace: requirements no code traces to, requirements no system test reaches, SFR-enforcing code without trace links, and broken trace links (targets missing from the design or spec). Counts are complete; lists are capped at 50.")]
    public static string TraceGaps(ToolHost host) => host.Run(t => t.TraceGaps());

    [McpServerTool(Name = "classify_packages", ReadOnly = true), Description("Common Criteria module classes computed from the graph: SFR-enforcing (code traces to an SFR), SFR-supporting (called by enforcing code, directly or indirectly), non-interfering (the rest), plus data flows from non-interfering into enforcing state. A computed first cut for review, not a verdict.")]
    public static string ClassifyPackages(ToolHost host) => host.Run(t => t.ClassifyPackages());

    [McpServerTool(Name = "data_flow", ReadOnly = true), Description("Can one variable or parameter influence another? The shortest FLOWS_TO path (from SPARK Global/Depends contracts), with the subprograms each step goes through; null if there is none.")]
    public static string DataFlow(ToolHost host,
        [Description("Source: variable or parameter id (var:..., param:...) or qualified name")] string from,
        [Description("Target: variable or parameter id or qualified name")] string to)
        => host.Run(t => t.DataFlow(from, to));

    [McpServerTool(Name = "cypher", ReadOnly = true), Description("Run a read-only Cypher query on the store (Relate) for questions the other tools don't cover. At most 200 rows; embedding vectors are left out. Node ids are in the id property.")]
    public static string Cypher(ToolHost host, [Description("A read-only Cypher query")] string query)
        => host.Run(t => t.Cypher(query));
}
