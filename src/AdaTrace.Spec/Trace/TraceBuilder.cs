using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AdaGraph.Model;
using AdaTrace.Spec.Documents;

namespace AdaTrace.Spec.Trace;

/// <summary>
/// Builds the trace graph (docs/schema/trace-v1.md) from a project's documents and ada-graph's code graph:
/// requirements, spec and design units, system tests and problem reports as nodes, and the links between them and
/// the code. Every link's target is matched case-insensitively to something a document defines; one that matches
/// nothing is a broken trace, kept with its reason, never corrected.
/// </summary>
public static partial class TraceBuilder
{
    public const string SrsFile = "41_1.pdf";
    public const string ProtectionProfileFile = "31_2.pdf";
    public const string SpecDirectory = "41_2_Formal_Functional_Specification";
    public const string DesignDirectory = "50_1_Formal_Design";
    public const string SystemTestFile = "63_1.pdf";
    public const string FaultLogFile = "6_0_FaultLog.pdf";

    public static TraceDocument Build(string docsDirectory, string codeGraphPath)
    {
        var code = CodeGraph.Read(codeGraphPath);
        var srs = SrsReader.Read(Path.Combine(docsDirectory, SrsFile));
        var sfrs = ProtectionProfileReader.Read(Path.Combine(docsDirectory, ProtectionProfileFile));
        var specUnits = ZTraceReader.ReadDirectory(Path.Combine(docsDirectory, SpecDirectory));
        var designUnits = ZTraceReader.ReadDirectory(Path.Combine(docsDirectory, DesignDirectory));
        var tests = SystemTestReader.Read(Path.Combine(docsDirectory, SystemTestFile));
        var faults = FaultLogReader.Read(Path.Combine(docsDirectory, FaultLogFile));

        var b = new Builder();
        foreach (var s in srs.Scenarios)
            b.Node(TraceIds.Requirement(s.Id), TraceLabels.Requirement, new()
                { [TraceProps.ReqId] = s.Id, [TraceProps.Kind] = RequirementKinds.Scenario, [TraceProps.Source] = SrsFile, [TraceProps.Title] = s.Text });
        foreach (var c in srs.Conditions)
        {
            b.Node(TraceIds.Requirement(c.Id), TraceLabels.Requirement, new()
            {
                [TraceProps.ReqId] = c.Id, [TraceProps.Kind] = RequirementKinds.Condition, [TraceProps.Source] = SrsFile,
                [TraceProps.Text] = c.Text, [TraceProps.Category] = c.Category!,
            });
            b.Edge(TraceEdgeTypes.PartOf, TraceIds.Requirement(c.Id), TraceIds.Requirement(SrsReader.ScenarioOf(c.Id)));
        }
        foreach (var r in sfrs)
            b.Node(TraceIds.Requirement(r.Id), TraceLabels.Requirement, new()
                { [TraceProps.ReqId] = r.Id, [TraceProps.Kind] = RequirementKinds.Sfr, [TraceProps.Source] = ProtectionProfileFile, [TraceProps.Text] = r.Text });
        foreach (var u in specUnits) b.Node(TraceIds.SpecUnit(u.UnitId), TraceLabels.SpecUnit, UnitProps(u, SpecDirectory));
        foreach (var u in designUnits) b.Node(TraceIds.DesignUnit(u.UnitId), TraceLabels.DesignUnit, UnitProps(u, DesignDirectory));
        foreach (var t in tests)
            b.Node(TraceIds.SystemTest(t.Id), TraceLabels.SystemTest, new()
                { [TraceProps.TestId] = t.Id, [TraceProps.Name] = t.Name, [TraceProps.Purpose] = t.Purpose });
        foreach (var f in faults)
        {
            var props = new Dictionary<string, object>
            {
                [TraceProps.Number] = f.Number, [TraceProps.Title] = f.Title, [TraceProps.Raised] = f.Raised,
                [TraceProps.Classification] = f.Classification, [TraceProps.Status] = f.Status,
            };
            if (f.Investigated is not null) props[TraceProps.Investigated] = f.Investigated;
            b.Node(TraceIds.ProblemReport(f.Number), TraceLabels.ProblemReport, props);
        }

        var requirements = Index(srs.Scenarios.Concat(srs.Conditions).Concat(sfrs).Select(r => r.Id), TraceIds.Requirement);
        var specs = Index(specUnits.Select(u => u.UnitId), TraceIds.SpecUnit);
        var designs = Index(designUnits.Select(u => u.UnitId), TraceIds.DesignUnit);

        // Code -> design, from the code's Traceto comments.
        foreach (var sub in code.Subprograms)
        foreach (var target in sub.TraceTo)
        {
            if (designs.TryGetValue(Key(target), out var design)) b.Edge(TraceEdgeTypes.TracesTo, sub.Id, design, new() { [TraceProps.Site] = sub.Site });
            else b.Broken(sub.Id, target, sub.Site, MissingReason(target));
        }

        // Design and spec units -> whatever their \traceto names: a spec unit, a requirement, or another design unit
        // (the design refines itself: an internal operation traces to the operations that use it).
        foreach (var (units, idOf) in new[] { (designUnits, (Func<string, string>)TraceIds.DesignUnit), (specUnits, TraceIds.SpecUnit) })
        foreach (var unit in units)
        foreach (var link in unit.TraceTo)
        {
            var site = $"{unit.File}:{link.Line}";
            var key = Key(link.Target);
            var target = specs.GetValueOrDefault(key) ?? designs.GetValueOrDefault(key) ?? requirements.GetValueOrDefault(key);
            if (target is not null) b.Edge(TraceEdgeTypes.TracesTo, idOf(unit.UnitId), target, new() { [TraceProps.Site] = site });
            else b.Broken(idOf(unit.UnitId), link.Target, site, MissingReason(link.Target));
        }

        // Tests -> design units they demonstrate.
        foreach (var test in tests)
        foreach (var unit in test.DesignUnits)
        {
            if (designs.TryGetValue(Key(unit), out var design)) b.Edge(TraceEdgeTypes.Verifies, TraceIds.SystemTest(test.Id), design);
            else b.Broken(TraceIds.SystemTest(test.Id), unit, SystemTestFile, $"not defined in the formal design ({DesignDirectory})");
        }

        // Problem reports -> what their titles name.
        var mentionTargets = MentionTargets(code, specUnits, designUnits);
        foreach (var fault in faults)
        foreach (var target in Mentions(fault.Title, mentionTargets))
            b.Edge(TraceEdgeTypes.Mentions, TraceIds.ProblemReport(fault.Number), target);

        var unparsed = srs.Duplicates.Select(d => new Unparsed(SrsFile, d, "defined twice; the first definition is kept"))
            .Concat(DuplicateUnits(specUnits, SpecDirectory)).Concat(DuplicateUnits(designUnits, DesignDirectory)).ToList();
        var documents = Directory.EnumerateFiles(docsDirectory, "*", SearchOption.AllDirectories)
            .Select(p => new SourceDocument(Path.GetRelativePath(docsDirectory, p).Replace('\\', '/'), Sha256(p)))
            .Where(d => d.Path.EndsWith(".pdf", StringComparison.Ordinal) || d.Path.EndsWith(".tex", StringComparison.Ordinal))
            .OrderBy(d => d.Path, StringComparer.Ordinal).ToList();
        return b.ToDocument(ToolVersion, Sha256(codeGraphPath), documents, unparsed);
    }

    private static string MissingReason(string target) =>
        target.StartsWith("FS.", StringComparison.OrdinalIgnoreCase) ? $"not defined in the formal specification ({SpecDirectory})"
        : target.StartsWith("FD.", StringComparison.OrdinalIgnoreCase) ? $"not defined in the formal design ({DesignDirectory})"
        : $"not a requirement of the SRS ({SrsFile}) or the Protection Profile ({ProtectionProfileFile})";

    /// <summary>A unit id defined by more than one traceunit block: the first definition is the node, all links are kept.</summary>
    private static IEnumerable<Unparsed> DuplicateUnits(IEnumerable<TraceUnit> units, string directory) =>
        units.GroupBy(u => Key(u.UnitId)).Where(g => g.Count() > 1)
            .Select(g => new Unparsed(directory, g.First().UnitId,
                $"defined {g.Count()} times ({string.Join(", ", g.Select(u => $"{u.File}:{u.Line}"))}); the first is the node"));

    public static string ToolVersion { get; } =
        typeof(TraceBuilder).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    private static Dictionary<string, object> UnitProps(TraceUnit u, string directory)
    {
        var props = new Dictionary<string, object>
        {
            [TraceProps.UnitId] = u.UnitId, [TraceProps.File] = $"{directory}/{u.File}", [TraceProps.Line] = u.Line,
        };
        if (u.Section is not null) props[TraceProps.Section] = u.Section;
        if (u.Description is not null) props[TraceProps.Description] = u.Description;
        return props;
    }

    /// <summary>Case-insensitive lookup from a document id to its node id; the first definition wins.</summary>
    private static Dictionary<string, string> Index(IEnumerable<string> ids, Func<string, string> nodeId)
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in ids) index.TryAdd(Key(id), nodeId(id));
        return index;
    }

    private static string Key(string id) => id.Trim().ToUpperInvariant();

    private sealed record MentionTarget(string Name, string NodeId, bool Dotted);

    /// <summary>
    /// What a title can name: subprograms and packages by qualified name, spec and design units by the name after
    /// their FS./FD. prefix, and all of them by their last component.
    /// </summary>
    private static List<MentionTarget> MentionTargets(CodeGraph code, IEnumerable<TraceUnit> specs, IEnumerable<TraceUnit> designs)
    {
        var targets = new List<MentionTarget>();
        foreach (var s in code.Subprograms) { targets.Add(new(s.QName, s.Id, true)); targets.Add(new(s.Name, s.Id, false)); }
        foreach (var p in code.Packages) targets.Add(new(p.QName, p.Id, p.QName.Contains('.')));
        foreach (var (units, idOf) in new[] { (specs, (Func<string, string>)TraceIds.SpecUnit), (designs, TraceIds.DesignUnit) })
        foreach (var u in units)
        {
            var name = u.UnitId[(u.UnitId.IndexOf('.') + 1)..];
            targets.Add(new(name, idOf(u.UnitId), true));
            targets.Add(new(name[(name.LastIndexOf('.') + 1)..], idOf(u.UnitId), false));
        }
        return targets;
    }

    /// <summary>
    /// Names in a title that are exactly one target of a kind: a dotted name compared case-insensitively
    /// (<c>AdminToken.GetRole</c>), a single word case-sensitively (<c>TokenAuthCertOk</c>). Ambiguous names give
    /// no edge.
    /// </summary>
    private static IEnumerable<string> Mentions(string title, List<MentionTarget> targets)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Match m in Name().Matches(title))
        {
            var word = m.Value;
            var dotted = word.Contains('.');
            var matches = targets.Where(t => t.Dotted == dotted &&
                (dotted ? string.Equals(t.Name, word, StringComparison.OrdinalIgnoreCase) : t.Name == word))
                .Select(t => t.NodeId).Distinct().ToList();
            foreach (var group in matches.GroupBy(id => id[..id.IndexOf(':')]).Where(g => g.Count() == 1))
                found.Add(group.Single());
        }
        return found;
    }

    private static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*")]
    private static partial Regex Name();

    /// <summary>Nodes, edges (one per type and ends) and broken traces while building; sorted on the way out.</summary>
    private sealed class Builder
    {
        private readonly Dictionary<string, GraphNode> _nodes = new(StringComparer.Ordinal);
        private readonly Dictionary<(string, string, string), GraphEdge> _edges = [];
        private readonly List<BrokenTrace> _broken = [];

        public void Node(string id, string label, Dictionary<string, object> props) => _nodes.TryAdd(id, new GraphNode(id, label, props));

        public void Edge(string type, string from, string to, Dictionary<string, object>? props = null) =>
            _edges.TryAdd((type, from, to), new GraphEdge(type, from, to, props ?? []));

        public void Broken(string from, string target, string site, string reason)
        {
            if (!_broken.Any(b => b.From == from && b.Target == target)) _broken.Add(new BrokenTrace(from, target, site, reason));
        }

        public TraceDocument ToDocument(string version, string codeGraphSha, IReadOnlyList<SourceDocument> documents, IReadOnlyList<Unparsed> unparsed) => new(
            version, codeGraphSha, documents,
            _nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToList(),
            _edges.Values.OrderBy(e => e.From, StringComparer.Ordinal).ThenBy(e => e.Type, StringComparer.Ordinal).ThenBy(e => e.To, StringComparer.Ordinal).ToList(),
            _broken.OrderBy(x => x.From, StringComparer.Ordinal).ThenBy(x => x.Target, StringComparer.Ordinal).ToList(),
            unparsed);
    }
}

/// <summary>The parts of ada-graph's graph-v1 JSON the trace builder needs: subprograms (with trace tags) and packages.</summary>
internal sealed record CodeGraph(IReadOnlyList<CodeGraph.Subprogram> Subprograms, IReadOnlyList<CodeGraph.Package> Packages)
{
    public sealed record Subprogram(string Id, string QName, string Name, string Site, IReadOnlyList<string> TraceTo);

    public sealed record Package(string Id, string QName);

    public static CodeGraph Read(string path)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        if (json.RootElement.GetProperty("schemaVersion").GetInt32() != 1)
            throw new InvalidDataException($"{path}: only graph-v1 (schemaVersion 1) is supported");
        var subprograms = new List<Subprogram>();
        var packages = new List<Package>();
        foreach (var node in json.RootElement.GetProperty("nodes").EnumerateArray())
        {
            var id = node.GetProperty("id").GetString()!;
            var props = node.GetProperty("props");
            switch (node.GetProperty("label").GetString())
            {
                case GraphLabels.Subprogram:
                    var traceTo = props.TryGetProperty(GraphProps.TraceTo, out var t) ? t.EnumerateArray().Select(x => x.GetString()!).ToList() : [];
                    subprograms.Add(new Subprogram(id, props.GetProperty(GraphProps.QName).GetString()!, props.GetProperty(GraphProps.Name).GetString()!,
                        $"{props.GetProperty(GraphProps.File).GetString()}:{props.GetProperty(GraphProps.Line).GetInt32()}", traceTo));
                    break;
                case GraphLabels.Package:
                    packages.Add(new Package(id, props.GetProperty(GraphProps.QName).GetString()!));
                    break;
            }
        }
        return new CodeGraph(subprograms, packages);
    }
}
