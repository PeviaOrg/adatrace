using AdaTrace.Search;
using AdaTrace.Store;
using Relate.Net;

namespace AdaTrace.Tools;

/// <summary>
/// The questions AdaTrace answers, each one a few Cypher queries over the store. Verdicts come only from graph
/// links (trace links, tests, reviews, commits, tools); semantic search only proposes candidates.
/// </summary>
public sealed class TraceTools(RelateConnection conn, Embedder embedder)
{
    private const string Chain = "TRACES_TO*1..8";
    private const int MaxSample = 50;
    public const int MaxCypherRows = 200;

    /// <summary>What the graph holds and the rules for reading it; given to the agent first, and printed by the CLI.</summary>
    public const string About = """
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

    /// <summary>The layers and rules (<see cref="About"/>), with node counts per label and the relationship count.</summary>
    public Overview Overview()
    {
        var nodes = conn.Query("MATCH (n) RETURN labels(n)[0] AS label, count(*) AS count ORDER BY label")
            .Select(r => new LabelCount(r.Get<string>(0)!, r.Get<long>(1))).ToList();
        return new Overview(About, nodes, conn.Query("MATCH ()-[r]->() RETURN count(r)").Scalar<long>());
    }

    /// <summary>Nodes whose meaning is closest to the text, optionally of one label. Candidates, not evidence.</summary>
    public IReadOnlyList<SearchHit> Search(string text, string? label = null, int limit = 10)
    {
        var filter = label is null ? "" : "WHERE n.searchLabel = $label ";
        return conn.Query($"""
            MATCH (n:Searchable)
            SEARCH n IN (VECTOR INDEX {StoreBuilder.VectorIndex} FOR $q {filter}LIMIT {Limit(limit)})
            SCORE AS score
            RETURN n.id, n.searchLabel, score, n.searchText ORDER BY score DESC, n.id
            """, new { q = Vector(text), label })
            .Select(r => new SearchHit(r.Get<string>(0)!, r.Get<string>(1)!, r.Get<double>(2), r.Get<string>(3)!)).ToList();
    }

    /// <summary>A requirement's whole trace: spec and design units, code, system tests and their evidence, with findings.</summary>
    public RequirementTrace TraceRequirement(string id)
    {
        var req = conn.Query("MATCH (r:Requirement {id: $id}) RETURN r.kind, coalesce(r.text, r.title, '')", new { id }).SingleOrDefault()
                  ?? throw new ArgumentException($"no requirement {id}");
        var parts = Ids("MATCH (c:Requirement)-[:PART_OF]->(:Requirement {id: $id}) RETURN c.id", new { id });
        var targets = parts.Append(id).ToList();

        var units = conn.Query($$"""
            UNWIND $targets AS t MATCH (u)-[:{{Chain}}]->(:Requirement {id: t})
            WHERE u:SpecUnit OR u:DesignUnit
            RETURN DISTINCT u.id, CASE WHEN u:SpecUnit THEN 'SpecUnit' ELSE 'DesignUnit' END
            """, new { targets }).Select(r => new Unit(r.Get<string>(0)!, r.Get<string>(1)!)).OrderBy(u => u.Id, StringComparer.Ordinal).ToList();
        var code = Ids($"UNWIND $targets AS t MATCH (s:Subprogram)-[:{Chain}]->(:Requirement {{id: t}}) RETURN DISTINCT s.id", new { targets });
        var tests = Ids($$"""
            UNWIND $targets AS t MATCH (test:SystemTest)-[:VERIFIES]->(u)
            WHERE u.id = t OR EXISTS { MATCH (u)-[:{{Chain}}]->(:Requirement {id: t}) }
            RETURN DISTINCT test.id
            """, new { targets });
        var evidence = Evidence(tests);

        var findings = new List<string>();
        if (code.Count == 0) findings.Add("No code traces to this requirement (directly or through the spec and design).");
        if (tests.Count == 0) findings.Add("No system test verifies a unit on this requirement's trace chain.");
        foreach (var run in evidence.SelectMany(e => e.Runs).Where(r => !r.ToolQualified))
            findings.Add($"Test run {run.Run} was produced by {run.Tool}, which is not qualified.");
        foreach (var t in evidence.Where(e => e.Runs.Count == 0))
            findings.Add($"System test {t.Test} has no recorded run.");

        return new RequirementTrace(id, req.Get<string>(0)!, req.Get<string>(1)!, parts, units, code, evidence, findings);
    }

    /// <summary>What a commit can affect: requirements and tests through its subprograms' trace chains, callers, and reviews it outdates.</summary>
    public CommitImpact ImpactOfCommit(string commit)
    {
        var matches = conn.Query("""
            MATCH (c:Commit)<-[:AUTHORED]-(p:Person) WHERE c.id = $commit OR c.sha STARTS WITH $commit
            RETURN c.id, c.date, p.name, c.message
            """, new { commit }).ToList();
        if (matches.Count != 1) throw new ArgumentException(matches.Count == 0 ? $"no commit {commit}" : $"{commit} matches {matches.Count} commits");
        var c = matches[0];
        var id = c.Get<string>(0)!;
        var p = new { id };

        var modified = Ids("MATCH (:Commit {id: $id})-[:MODIFIES]->(s:Subprogram) RETURN s.id", p);
        var reqs = Ids($"MATCH (:Commit {{id: $id}})-[:MODIFIES]->(:Subprogram)-[:{Chain}]->(r:Requirement) RETURN DISTINCT r.id", p);
        var tests = Ids($$"""
            MATCH (:Commit {id: $id})-[:MODIFIES]->(s:Subprogram)-[:{{Chain}}]->(u)<-[:VERIFIES]-(t:SystemTest)
            RETURN DISTINCT t.id
            """, p);
        var callers = Ids("""
            MATCH (c:Commit {id: $id})-[:MODIFIES]->(:Subprogram)<-[:CALLS*1..2]-(caller:Subprogram)
            WHERE NOT (c)-[:MODIFIES]->(caller)
            RETURN DISTINCT caller.id
            """, p);
        var viaCallers = Ids($"UNWIND $callers AS cid MATCH (:Subprogram {{id: cid}})-[:{Chain}]->(r:Requirement) RETURN DISTINCT r.id", new { callers })
            .Except(reqs).ToList();
        var reviews = Ids("""
            MATCH (c:Commit {id: $id})-[:MODIFIES]->(:Subprogram)<-[:CONTAINS]-(:Package)<-[:REVIEWED]-(r:Review)
            WHERE r.closedAt < c.date
            RETURN DISTINCT r.id
            """, p);

        return new CommitImpact(id, c.Get<string>(1)!, c.Get<string>(2)!, c.Get<string>(3)!, modified, reqs, tests, callers, viaCallers, reviews);
    }

    /// <summary>Reviews that no longer cover the code they approved, and reviews by the author of the reviewed code.</summary>
    public ReviewIntegrity ReviewIntegrity()
    {
        var stale = conn.Query("""
            MATCH (r:Review)-[:REVIEWED]->(p:Package)-[:CONTAINS]->(:Subprogram)<-[:MODIFIES]-(c:Commit)
            WHERE c.date > r.closedAt
            RETURN r.id, p.id, r.closedAt, collect(DISTINCT c.id)
            """).Select(r => new StaleReview(r.Get<string>(0)!, r.Get<string>(1)!, r.Get<string>(2)!, Sorted(r.Get<List<string>>(3)!)))
            .OrderBy(s => s.Review, StringComparer.Ordinal).ToList();

        var enforcing = SfrEnforcingPackages();
        var self = conn.Query("""
            MATCH (person:Person)-[:PERFORMED]->(r:Review)-[:REVIEWED]->(p:Package)-[:CONTAINS]->(:Subprogram)<-[:MODIFIES]-(c:Commit)<-[:AUTHORED]-(person)
            RETURN r.id, person.name, p.id, collect(DISTINCT c.id)
            """).Select(r => new SelfReview(r.Get<string>(0)!, r.Get<string>(1)!, r.Get<string>(2)!, enforcing.Contains(r.Get<string>(2)!), Sorted(r.Get<List<string>>(3)!)))
            .OrderBy(s => s.Review, StringComparer.Ordinal).ToList();

        return new ReviewIntegrity(stale, self);
    }

    /// <summary>Test results produced by unqualified tools, and the requirements whose verification evidence they are.</summary>
    public IReadOnlyList<UnqualifiedEvidence> UnqualifiedEvidence() =>
        conn.Query($$"""
            MATCH (run:TestRun)-[:PRODUCED_BY]->(tool:Tool {qualified: false}), (run)-[:RUN_OF]->(t:SystemTest)
            OPTIONAL MATCH (t)-[:VERIFIES]->(u)
            OPTIONAL MATCH (u)-[:{{Chain}}]->(r:Requirement)
            RETURN run.id, t.id, tool.name + ' ' + tool.version, collect(DISTINCT r.id)
            """).Select(r => new UnqualifiedEvidence(r.Get<string>(0)!, r.Get<string>(1)!, r.Get<string>(2)!, Sorted(r.Get<List<string>>(3)!)))
            .OrderBy(u => u.Run, StringComparer.Ordinal).ToList();

    /// <summary>Problem reports like the text, by meaning, each with the units it mentions and other reports on those units.</summary>
    public IReadOnlyList<SimilarReport> SimilarReports(string text, int limit = 5) =>
        conn.Query($"""
            MATCH (n:Searchable)
            SEARCH n IN (VECTOR INDEX {StoreBuilder.VectorIndex} FOR $q WHERE n.searchLabel = 'ProblemReport' LIMIT {Limit(limit)})
            SCORE AS score
            OPTIONAL MATCH (n)-[:MENTIONS]->(x)
            OPTIONAL MATCH (x)<-[:MENTIONS]-(other:ProblemReport) WHERE other <> n
            RETURN n.id, n.title, score, coalesce(n.synthetic, false), collect(DISTINCT x.id), collect(DISTINCT other.id)
            """, new { q = Vector(text) })
            .Select(r => new SimilarReport(r.Get<string>(0)!, r.Get<string>(1)!, r.Get<double>(2), r.Get<bool>(3),
                Sorted(r.Get<List<string>>(4)!), Sorted(r.Get<List<string>>(5)!)))
            .OrderByDescending(s => s.Score).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();

    /// <summary>Requirements without code or tests, SFR-enforcing code without trace links, and broken trace links.</summary>
    public TraceGaps TraceGaps()
    {
        var requirements = Ids("MATCH (r:Requirement) WHERE r.kind <> 'scenario' RETURN r.id");
        var withCode = Ids($"MATCH (:Subprogram)-[:{Chain}]->(r:Requirement) RETURN DISTINCT r.id").ToHashSet();
        var withTests = Ids($"""
            MATCH (:SystemTest)-[:VERIFIES]->(u)
            OPTIONAL MATCH (u)-[:{Chain}]->(r:Requirement)
            WITH collect(DISTINCT u.id) + collect(DISTINCT r.id) AS ids UNWIND ids AS id RETURN DISTINCT id
            """).ToHashSet();
        var noCode = requirements.Where(r => !withCode.Contains(r)).ToList();
        var noTests = requirements.Where(r => !withTests.Contains(r)).ToList();

        var enforcing = SfrEnforcingPackages();
        var untraced = Ids("""
            UNWIND $packages AS pid MATCH (:Package {id: pid})-[:CONTAINS]->(s:Subprogram)
            WHERE NOT (s)-[:TRACES_TO]->() AND NOT (s)-[:HAS_BROKEN_TRACE]->()
            RETURN DISTINCT s.id
            """, new { packages = enforcing.ToList() });

        var broken = conn.Query("MATCH (u)-[:HAS_BROKEN_TRACE]->(b:BrokenTrace) RETURN u.id, b.target, b.reason, b.site")
            .Select(r => new BrokenTraceLink(r.Get<string>(0)!, r.Get<string>(1)!, r.Get<string>(2)!, r.Get<string>(3)!))
            .OrderBy(b => b.Target, StringComparer.Ordinal).ThenBy(b => b.From, StringComparer.Ordinal).ToList();

        return new TraceGaps(noCode.Count, noCode.Take(MaxSample).ToList(), noTests.Count, noTests.Take(MaxSample).ToList(),
            untraced.Count, untraced.Take(MaxSample).ToList(), broken.Count, broken.Take(MaxSample).ToList());
    }

    /// <summary>
    /// Common Criteria ADV_TDS classes from the graph: SFR-enforcing packages trace to an SFR; SFR-supporting ones are
    /// called by enforcing code, directly or through other calls; the rest are non-interfering. A computed first cut for an
    /// evaluator to review, not a verdict. Also data flows into enforcing state from non-interfering state.
    /// </summary>
    public PackageClasses ClassifyPackages()
    {
        var all = Ids("MATCH (p:Package) RETURN p.id");
        var enforcing = SfrEnforcingPackages();
        var supporting = Ids("""
            UNWIND $packages AS pid
            MATCH (:Package {id: pid})-[:CONTAINS]->(:Subprogram)-[:CALLS*1..12]->(:Subprogram)<-[:CONTAINS]-(q:Package)
            RETURN DISTINCT q.id
            """, new { packages = enforcing.ToList() }).Where(q => !enforcing.Contains(q)).ToHashSet();
        var nonInterfering = all.Where(p => !enforcing.Contains(p) && !supporting.Contains(p)).ToHashSet();

        var flows = conn.Query("""
            MATCH (p:Package)-[:CONTAINS]->(a:Variable)-[f:FLOWS_TO]->(b:Variable)<-[:CONTAINS]-(q:Package)
            WHERE p <> q
            RETURN p.id, q.id, a.id, b.id, coalesce(f.via, [])
            """).Where(r => nonInterfering.Contains(r.Get<string>(0)!) && enforcing.Contains(r.Get<string>(1)!))
            .Select(r => new Flow(r.Get<string>(2)!, r.Get<string>(3)!, Sorted(r.Get<List<string>>(4)!)))
            .OrderBy(f => f.From, StringComparer.Ordinal).ThenBy(f => f.To, StringComparer.Ordinal).ToList();

        return new PackageClasses(Sorted(enforcing), Sorted(supporting), Sorted(nonInterfering), flows);
    }

    /// <summary>The shortest data-flow path (SPARK Depends contracts) from one variable or parameter to another, if any.</summary>
    public DataFlowPath? DataFlow(string from, string to)
    {
        var a = ResolveData(from);
        var b = ResolveData(to);
        var path = conn.Query("""
            MATCH (a {id: $a}), (b {id: $b})
            MATCH p = shortestPath((a)-[:FLOWS_TO*..30]->(b))
            RETURN [n IN nodes(p) | n.id], [r IN relationships(p) | coalesce(r.via, [])]
            """, new { a, b }).FirstOrDefault();
        if (path is null) return null;
        var ids = path.Get<List<string>>(0)!;
        var via = path.Get<List<List<string>>>(1)!;
        return new DataFlowPath(a, b, ids.Zip(ids.Skip(1), (x, y) => (x, y)).Select((s, i) => new Flow(s.x, s.y, Sorted(via[i]))).ToList());
    }

    /// <summary>Any read-only Cypher query, with optional parameters, at most <see cref="MaxCypherRows"/> rows.</summary>
    public CypherRows Cypher(string query, object? parameters = null)
    {
        var result = conn.Query(query, parameters);
        var rows = result.Take(MaxCypherRows).Select(r => (IReadOnlyList<object?>)r.Values.Select(Plain).ToList()).ToList();
        return new CypherRows(result.Columns.ToList(), rows, result.Count > MaxCypherRows);
    }

    // --- helpers ---

    private HashSet<string> SfrEnforcingPackages() =>
        Ids($"MATCH (p:Package)-[:CONTAINS]->(:Subprogram)-[:{Chain}]->(:Requirement {{kind: 'sfr'}}) RETURN DISTINCT p.id").ToHashSet();

    private string ResolveData(string name)
    {
        var ids = Ids("MATCH (n) WHERE (n:Variable OR n:Parameter) AND (n.id = $name OR n.qname = $name) RETURN n.id", new { name });
        return ids.Count switch
        {
            1 => ids[0],
            0 => throw new ArgumentException($"no variable or parameter {name}"),
            _ => throw new ArgumentException($"{name} is ambiguous: {string.Join(", ", ids.Take(5))}"),
        };
    }

    private List<string> Ids(string cypher, object? parameters = null) =>
        conn.Query(cypher, parameters).Select(r => r.Get<string>(0)!).Distinct().Order(StringComparer.Ordinal).ToList();

    private IReadOnlyList<TestEvidence> Evidence(IReadOnlyList<string> tests)
    {
        var runs = conn.Query("""
            UNWIND $tests AS tid
            MATCH (run:TestRun)-[:RUN_OF]->(:SystemTest {id: tid}), (run)-[:PRODUCED_BY]->(tool:Tool)
            RETURN tid, run.id, run.verdict, run.date, tool.name + ' ' + tool.version, tool.qualified
            """, new { tests = tests.ToList() })
            .Select(r => (Test: r.Get<string>(0)!, Run: new RunEvidence(r.Get<string>(1)!, r.Get<string>(2)!, r.Get<string>(3)!, r.Get<string>(4)!, r.Get<bool>(5))))
            .ToLookup(x => x.Test, x => x.Run);
        return tests.Select(t => new TestEvidence(t, runs[t].OrderBy(r => r.Run, StringComparer.Ordinal).ToList())).ToList();
    }

    private CypherVector Vector(string text) => CypherVector.FromSingles(embedder.EmbedQuery(text));

    private static int Limit(int limit) => Math.Clamp(limit, 1, 100);

    private static List<string> Sorted(IEnumerable<string> items) => items.Distinct().Order(StringComparer.Ordinal).ToList();

    /// <summary>Graph values as plain JSON-friendly values for the Cypher tool.</summary>
    private static object? Plain(object? value) => value switch
    {
        Node n => new Dictionary<string, object?>(n.Properties.Where(p => p.Key != "embedding").Select(p => KeyValuePair.Create(p.Key, Plain(p.Value)))) { ["_labels"] = n.Labels },
        Relationship r => new Dictionary<string, object?>(r.Properties.Select(p => KeyValuePair.Create(p.Key, Plain(p.Value)))) { ["_type"] = r.Type },
        CypherVector v => $"vector[{v.Dimension}]",
        string s => s,
        IEnumerable<object?> list => list.Select(Plain).ToList(),
        _ => value,
    };
}
