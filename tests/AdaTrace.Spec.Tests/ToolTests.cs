using AdaTrace.Generate;
using AdaTrace.Tools;

namespace AdaTrace.Spec.Tests;

/// <summary>Tools over a fresh store, shared by the tool tests.</summary>
public sealed class TokeneerTools : IDisposable
{
    public TokeneerStore Store { get; } = new();
    public TokeneerEmbeddings Embeddings { get; } = new();
    public TraceTools Tools { get; }

    public TokeneerTools() => Tools = new TraceTools(Store.Conn, Embeddings.Embedder);

    public void Dispose()
    {
        Store.Dispose();
        Embeddings.Dispose();
    }
}

/// <summary>
/// The tools (docs/tools.md) against the ground truth: every planted defect is found by the tool for its question,
/// exactly, and the real Tokeneer findings come out as documented.
/// </summary>
public sealed class ToolTests(TokeneerTools t) : IClassFixture<TokeneerTools>
{
    [Fact]
    public void Commit_impact_finds_the_planted_requirements_and_tests()
    {
        var planted = TokeneerPlanted.Expected(DefectKinds.CommitImpact);
        var sha = planted["commit"][0]["commit:".Length..][..7];

        var impact = t.Tools.ImpactOfCommit(sha);

        Assert.Equal(planted["commit"][0], impact.Commit);
        Assert.Equal(planted["subprograms"], impact.Modified);
        Assert.Equal(planted["requirements"], impact.Requirements);
        Assert.Equal(planted["tests"], impact.TestsToRerun);
        Assert.NotEmpty(impact.Callers);
        Assert.Empty(impact.ReviewsInvalidated); // the impact commit landed before its package's review closed
    }

    [Fact]
    public void Review_integrity_finds_exactly_the_stale_and_the_self_review()
    {
        var stale = TokeneerPlanted.Expected(DefectKinds.StaleReview);
        var self = TokeneerPlanted.Expected(DefectKinds.SelfReview);

        var result = t.Tools.ReviewIntegrity();

        var s = Assert.Single(result.Stale);
        Assert.Equal(stale["review"][0], s.Review);
        Assert.Equal(stale["commits"], s.LaterCommits);
        var n = Assert.Single(result.NotIndependent);
        Assert.Equal((self["review"][0], self["package"][0]), (n.Review, n.Package));
        Assert.Equal(self["commits"], n.CommitsByReviewer);
        Assert.True(n.SfrEnforcing);
    }

    [Fact]
    public void Unqualified_evidence_names_the_run_and_the_requirements_it_supports()
    {
        var planted = TokeneerPlanted.Expected(DefectKinds.UnqualifiedTool);

        var u = Assert.Single(t.Tools.UnqualifiedEvidence());

        Assert.Equal((planted["run"][0], planted["test"][0], "TIS test harness 1.3"), (u.Run, u.Test, u.Tool));
        Assert.NotEmpty(u.Requirements);
    }

    [Fact]
    public void Similar_reports_reach_the_real_fault_through_the_code()
    {
        var planted = TokeneerPlanted.Expected(DefectKinds.NearDuplicateReports);
        var text = t.Embeddings.Texts.Single(x => x.Id == "fault:S1").Text;

        var reports = t.Tools.SimilarReports(text, 3);

        Assert.Equal(["fault:S1", "fault:S2"], reports.Take(2).Select(r => r.Id));
        var s2 = reports[1];
        Assert.Equal(planted["code"], s2.Mentions);
        Assert.Equal(planted["related"], s2.OtherReportsOnSameUnits);
    }

    [Fact]
    public void A_requirement_trace_reports_code_tests_and_weak_evidence()
    {
        // FAU_ARP.1.1 is one of the commit-impact requirements: traced to code and tested.
        var trace = t.Tools.TraceRequirement("req:FAU_ARP.1.1");

        Assert.Equal("sfr", trace.Kind);
        Assert.NotEmpty(trace.Code);
        Assert.NotEmpty(trace.SpecAndDesign);
        Assert.NotEmpty(trace.Tests);
        Assert.All(trace.Tests, e => Assert.Single(e.Runs));
    }

    [Fact]
    public void A_requirement_verified_through_the_unqualified_run_says_so()
    {
        var planted = TokeneerPlanted.Expected(DefectKinds.UnqualifiedTool);
        var requirement = Assert.Single(t.Tools.UnqualifiedEvidence()).Requirements[0];

        var trace = t.Tools.TraceRequirement(requirement);

        Assert.Contains(trace.Findings, f => f.Contains(planted["run"][0], StringComparison.Ordinal) && f.Contains("not qualified", StringComparison.Ordinal));
    }

    [Fact]
    public void Trace_gaps_include_Tokeneers_real_broken_links()
    {
        var gaps = t.Tools.TraceGaps();

        Assert.Equal(81, gaps.BrokenTraces);
        Assert.Contains(gaps.BrokenTracesSample, b => b.Target.StartsWith("FD.CongfigData", StringComparison.Ordinal));
        Assert.True(gaps.RequirementsWithoutCode > 0 && gaps.RequirementsWithoutTests > 0);
        Assert.InRange(gaps.RequirementsWithoutCode, 1, 205);
    }

    [Fact]
    public void Packages_are_classified_by_traversal()
    {
        var classes = t.Tools.ClassifyPackages();

        Assert.Contains("pkg:KeyStore", classes.SfrEnforcing);
        Assert.Equal(63, classes.SfrEnforcing.Count + classes.SfrSupporting.Count + classes.NonInterfering.Count);
        Assert.Empty(classes.SfrEnforcing.Intersect(classes.SfrSupporting));
    }

    [Fact]
    public void Search_proposes_candidates_by_meaning()
    {
        var hits = t.Tools.Search("residual information is cleared when a user token is removed", "Subprogram", 5);

        Assert.Equal(5, hits.Count);
        Assert.All(hits, h => Assert.Equal("Subprogram", h.Label));
        Assert.Contains(hits, h => h.Id.StartsWith("sub:UserToken.", StringComparison.Ordinal) || h.Id.StartsWith("sub:UserEntry.", StringComparison.Ordinal));
    }

    [Fact]
    public void Cypher_runs_read_queries_and_strips_vectors()
    {
        var rows = t.Tools.Cypher("MATCH (r:Requirement {id: 'req:FAU_GEN.1.1'}) RETURN r, r.kind");

        Assert.Equal(["r", "r.kind"], rows.Columns);
        var node = Assert.IsType<Dictionary<string, object?>>(rows.Rows.Single()[0]);
        Assert.False(node.ContainsKey("embedding"));
        Assert.Equal("sfr", rows.Rows.Single()[1]);
    }
}
