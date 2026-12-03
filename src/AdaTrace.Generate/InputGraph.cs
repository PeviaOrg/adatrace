using System.Security.Cryptography;
using System.Text.Json;

namespace AdaTrace.Generate;

/// <summary>
/// What the generator needs from the real graphs: packages and their subprograms (code graph), and the trace chain
/// from code through design and spec to requirements and the system tests that verify design units (trace graph).
/// </summary>
public sealed class InputGraph
{
    private readonly Dictionary<string, List<string>> tracesTo;
    private readonly Dictionary<string, List<string>> verifiedBy;

    private InputGraph(
        SortedDictionary<string, List<string>> packages, Dictionary<string, List<string>> tracesTo, Dictionary<string, List<string>> verifiedBy,
        Dictionary<string, string> requirementKinds, List<string> systemTests, HashSet<string> traceNodes, string codeSha, string traceSha)
    {
        Packages = packages;
        this.tracesTo = tracesTo;
        this.verifiedBy = verifiedBy;
        RequirementKinds = requirementKinds;
        SystemTests = systemTests;
        TraceNodes = traceNodes;
        CodeGraphSha256 = codeSha;
        TraceGraphSha256 = traceSha;
    }

    /// <summary>Package id to the ids of the subprograms it directly contains (packages without any left out), by id.</summary>
    public SortedDictionary<string, List<string>> Packages { get; }

    public IReadOnlyDictionary<string, string> RequirementKinds { get; }
    public IReadOnlyList<string> SystemTests { get; }
    public IReadOnlySet<string> TraceNodes { get; }
    public string CodeGraphSha256 { get; }
    public string TraceGraphSha256 { get; }

    public static InputGraph Load(string codeGraphPath, string traceGraphPath)
    {
        var codeBytes = File.ReadAllBytes(codeGraphPath);
        var traceBytes = File.ReadAllBytes(traceGraphPath);
        using var code = JsonDocument.Parse(codeBytes);
        using var trace = JsonDocument.Parse(traceBytes);

        var packages = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var e in Edges(code, "CONTAINS").Where(e => e.From.StartsWith("pkg:", StringComparison.Ordinal) && e.To.StartsWith("sub:", StringComparison.Ordinal)))
            (packages.TryGetValue(e.From, out var subs) ? subs : packages[e.From] = []).Add(e.To);
        foreach (var subs in packages.Values) subs.Sort(StringComparer.Ordinal);

        var tracesTo = Edges(trace, "TRACES_TO").GroupBy(e => e.From).ToDictionary(g => g.Key, g => g.Select(e => e.To).ToList());
        var verifiedBy = Edges(trace, "VERIFIES").GroupBy(e => e.To).ToDictionary(g => g.Key, g => g.Select(e => e.From).Order(StringComparer.Ordinal).ToList());
        var nodes = trace.RootElement.GetProperty("nodes").EnumerateArray().ToList();
        var kinds = nodes.Where(n => n.GetProperty("label").GetString() == "Requirement")
            .ToDictionary(n => n.GetProperty("id").GetString()!, n => n.GetProperty("props").GetProperty("kind").GetString()!);
        var tests = nodes.Where(n => n.GetProperty("label").GetString() == "SystemTest").Select(n => n.GetProperty("id").GetString()!)
            .Order(StringComparer.Ordinal).ToList();
        var ids = nodes.Select(n => n.GetProperty("id").GetString()!).ToHashSet(StringComparer.Ordinal);

        return new InputGraph(packages, tracesTo, verifiedBy, kinds, tests, ids, Sha(codeBytes), Sha(traceBytes));
    }

    /// <summary>Everything a unit's trace links lead to, transitively (design, spec, requirements).</summary>
    public IReadOnlySet<string> Reach(string from)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>([from]);
        while (queue.TryDequeue(out var node))
        {
            if (!tracesTo.TryGetValue(node, out var targets)) continue;
            foreach (var t in targets.Where(seen.Add)) queue.Enqueue(t);
        }
        return seen;
    }

    /// <summary>Requirements a subprogram's trace chain reaches.</summary>
    public IReadOnlySet<string> RequirementsOf(string sub) => Reach(sub).Where(RequirementKinds.ContainsKey).ToHashSet(StringComparer.Ordinal);

    /// <summary>System tests verifying any unit a subprogram's trace chain reaches.</summary>
    public IReadOnlySet<string> TestsOf(string sub) =>
        Reach(sub).SelectMany(u => verifiedBy.TryGetValue(u, out var tests) ? tests : []).ToHashSet(StringComparer.Ordinal);

    /// <summary>SFR-enforcing (Common Criteria ADV_TDS): some subprogram in the package traces to a security requirement.</summary>
    public bool IsSfrEnforcing(string package) =>
        Packages[package].Any(s => RequirementsOf(s).Any(r => RequirementKinds[r] == "sfr"));

    private static IEnumerable<(string From, string To)> Edges(JsonDocument graph, string type) =>
        graph.RootElement.GetProperty("edges").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == type)
            .Select(e => (e.GetProperty("from").GetString()!, e.GetProperty("to").GetString()!));

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
