using AdaGraph.Ada;
using AdaGraph.Input;
using AdaGraph.Model;

namespace AdaGraph.Build;

/// <summary>
/// Turns the collected parts into File, Package, Subprogram, Parameter and Variable nodes with CONTAINS edges.
/// Parts that are one entity are merged: a package's spec and body, a subprogram's declarations and body
/// (RM 6.3: the body completes the declaration), compared case-insensitively (RM 2.3).
/// </summary>
public sealed class StructureBuilder(GraphWriterState graph)
{
    private readonly Dictionary<string, string> _packageIds = new(StringComparer.Ordinal);       // name key -> id
    private readonly Dictionary<SubprogramPart, string> _subprogramIds = [];                       // part -> merged id
    private readonly Dictionary<string, List<string>> _subprogramIdsByQName = new(StringComparer.Ordinal);

    public void Build(AstRun run, Declarations declarations)
    {
        foreach (var file in run.Files) AddFile(file);

        var packages = declarations.Packages.GroupBy(p => GraphIds.NameKey(p.QName)).Select(Ordered).ToList();
        foreach (var parts in packages) _packageIds[GraphIds.NameKey(parts[0].QName)] = GraphIds.Package(Canonical(parts).QName);

        var subprograms = declarations.Subprograms.GroupBy(MergeKey).Select(Ordered).ToList();
        foreach (var parts in subprograms)
        {
            var id = GraphIds.Subprogram(Canonical(parts).FullName);
            foreach (var part in parts) _subprogramIds[part] = id;
            var key = GraphIds.NameKey(parts[0].QName);
            if (!_subprogramIdsByQName.TryGetValue(key, out var ids)) _subprogramIdsByQName[key] = ids = [];
            ids.Add(id);
        }

        foreach (var parts in packages) AddPackage(parts);
        foreach (var parts in subprograms) AddSubprogram(parts);
        foreach (var parts in declarations.Variables.GroupBy(v => GraphIds.NameKey(v.QName)).Select(g => g.ToList())) AddVariable(parts);
    }

    /// <summary>Source file -> File; its ERROR and MISSING nodes become parse-error diagnostics.</summary>
    private void AddFile(AstFile file)
    {
        graph.AddNode(GraphIds.File(file.Path), GraphLabels.File, new()
        {
            [GraphProps.Path] = file.Path,
            [GraphProps.Sha256] = file.Sha256,
            [GraphProps.LineCount] = file.LineCount,
            [GraphProps.ErrorCount] = file.ErrorCount + file.MissingCount,
        });
        foreach (var node in file.Root.Descendants().Where(n => n.IsError || n.IsMissing))
            graph.ParseErrors.Add(new ParseError(Site(node), node.IsMissing ? GraphValues.ParseMissing : GraphValues.ParseError));
    }

    /// <summary>
    /// Package spec and body (RM 7.1, 7.2) -> one Package, located at the spec when there is one. Spelling, aspects and
    /// documentation come from the spec, else the body. A library unit is contained by every file holding a part.
    /// </summary>
    private void AddPackage(List<PackagePart> parts)
    {
        var spec = parts.FirstOrDefault(p => !p.IsBody);
        var body = parts.FirstOrDefault(p => p.IsBody);
        var main = spec ?? body!;
        var id = GraphIds.Package(main.QName);

        var props = Located(main.Node);
        props[GraphProps.QName] = main.QName;
        if (spec is not null && body is not null)
        {
            props[GraphProps.BodyFile] = body.Node.File.Path;
            props[GraphProps.BodyLine] = body.Node.Start.Line;
        }
        if (parts.Any(p => p.IsGeneric)) props[GraphProps.IsGeneric] = true;
        SetFirst(props, GraphProps.SparkMode, parts.Select(p => p.SparkMode));
        SetFirst(props, GraphProps.Doc, parts.Select(p => p.Doc?.Text));
        graph.AddNode(id, GraphLabels.Package, props);

        graph.AddEdge(GraphEdgeTypes.Contains, OwnerId(main.Owner), id);
        foreach (var part in parts.Where(p => p.IsLibraryUnit)) graph.AddEdge(GraphEdgeTypes.Contains, GraphIds.File(part.Node.File.Path), id);
    }

    /// <summary>
    /// Subprogram declarations and body -> one Subprogram, like ada2cpg's MethodMergePass. Located at the body (else the
    /// first declaration, and then external). Name, parameters and owner come from the first declaration, else the body;
    /// aspects, documentation and trace tags from the declarations first, then the body. Two bodies are a warning.
    /// </summary>
    private void AddSubprogram(List<SubprogramPart> parts)
    {
        var bodies = parts.Where(p => p.IsCompletion).ToList();
        var declarations = parts.Where(p => !p.IsCompletion).ToList();
        var canonical = Canonical(parts);
        var located = bodies.FirstOrDefault() ?? declarations[0];
        var id = _subprogramIds[canonical];
        if (bodies.Count > 1)
            graph.Warnings.Add($"{bodies.Count} bodies for {canonical.FullName}: {string.Join(", ", bodies.Select(b => Site(b.Node)))}; kept the first");

        var props = Located(located.Node);
        props[GraphProps.QName] = canonical.QName;
        props[GraphProps.Name] = canonical.Name;
        props[GraphProps.Kind] = canonical.IsFunction ? GraphValues.Function : GraphValues.Procedure;
        props[GraphProps.EndLine] = located.Node.End.Line;
        props[GraphProps.SourceHash] = AstText.Hash(located.Node);
        if (located.IsCompletion && declarations.Count > 0)
        {
            props[GraphProps.SpecFile] = declarations[0].Node.File.Path;
            props[GraphProps.SpecLine] = declarations[0].Node.Start.Line;
        }
        if (!located.IsCompletion) props[GraphProps.IsExternal] = true;
        if (canonical.ResultType is not null) props[GraphProps.Signature] = canonical.ResultType;

        var contractOrder = declarations.Concat(bodies).ToList();
        foreach (var (aspect, prop) in AspectProps)
            SetFirst(props, prop, contractOrder.Select(p => p.Aspects.GetValueOrDefault(aspect)));
        SetFirst(props, GraphProps.Doc, contractOrder.Select(p => p.Doc?.Text));
        SetFirst(props, GraphProps.TraceUnit, contractOrder.Select(p => p.Doc?.TraceUnit));
        var traceTo = contractOrder.SelectMany(p => p.Doc?.TraceTo ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (traceTo.Count > 0) props[GraphProps.TraceTo] = traceTo;
        graph.AddNode(id, GraphLabels.Subprogram, props);

        graph.AddEdge(GraphEdgeTypes.Contains, OwnerId(canonical.Owner), id);
        foreach (var part in parts.Where(p => p.IsLibraryUnit)) graph.AddEdge(GraphEdgeTypes.Contains, GraphIds.File(part.Node.File.Path), id);

        var index = 0;
        foreach (var parameter in canonical.Parameters)
        {
            var parameterId = GraphIds.Parameter(canonical.FullName, parameter.Name);
            graph.AddNode(parameterId, GraphLabels.Parameter, new()
            {
                [GraphProps.Name] = parameter.Name,
                [GraphProps.Mode] = parameter.Mode,
                [GraphProps.Type] = parameter.Type,
                [GraphProps.Index] = ++index,
            });
            graph.AddEdge(GraphEdgeTypes.Contains, id, parameterId);
        }
    }

    /// <summary>
    /// Package-level object, constant, named number or abstract state -> Variable, located at its first declaration.
    /// A deferred constant and its completion in the private part (RM 7.4) are one variable; any other repeat is a warning.
    /// </summary>
    private void AddVariable(List<VariablePart> parts)
    {
        var variable = parts[0];
        var isDeferredConstant = parts.Count == 2 && parts.All(p => p.Kind == GraphValues.VariableConstant) &&
                                 parts[0].NameNode.File == parts[1].NameNode.File;
        if (parts.Count > 1 && !isDeferredConstant)
            graph.Warnings.Add($"{variable.QName} declared {parts.Count} times: {string.Join(", ", parts.Select(p => Site(p.NameNode)))}; kept the first");

        var id = GraphIds.Variable(variable.QName);
        var props = Located(variable.NameNode);
        props[GraphProps.QName] = variable.QName;
        props[GraphProps.Kind] = variable.Kind;
        if (variable.Type is not null) props[GraphProps.Type] = variable.Type;
        graph.AddNode(id, GraphLabels.Variable, props);
        graph.AddEdge(GraphEdgeTypes.Contains, _packageIds[GraphIds.NameKey(variable.PackageQName)], id);
    }

    private static readonly (string Aspect, string Prop)[] AspectProps =
    [
        (AspectNames.Pre, GraphProps.Pre),
        (AspectNames.Post, GraphProps.Post),
        (AspectNames.Global, GraphProps.Global),
        (AspectNames.Depends, GraphProps.Depends),
        (AspectNames.RefinedGlobal, GraphProps.RefinedGlobal),
        (AspectNames.RefinedDepends, GraphProps.RefinedDepends),
        (AspectNames.SparkMode, GraphProps.SparkMode),
    ];

    /// <summary>The id of the merged Package for a qualified name, if the input declares it.</summary>
    public string? PackageId(string qname) => _packageIds.GetValueOrDefault(GraphIds.NameKey(qname));

    /// <summary>The id of the merged Subprogram a declaration or body belongs to.</summary>
    public string SubprogramId(SubprogramPart part) => _subprogramIds[part];

    /// <summary>The id of the node that contains a declaration with this owner: a File, Package or Subprogram.</summary>
    public string OwnerId(Owner owner) => owner switch
    {
        OwnerFile f => GraphIds.File(f.Path),
        OwnerPackage p => _packageIds[GraphIds.NameKey(p.QName)],
        OwnerSubprogram s => _subprogramIds[s.Part],
        OwnerByName n when _packageIds.TryGetValue(GraphIds.NameKey(n.QName), out var package) => package,
        OwnerByName n when _subprogramIdsByQName.TryGetValue(GraphIds.NameKey(n.QName), out var subs) && subs.Count == 1 => subs[0],
        OwnerByName n => GraphIds.File(n.FallbackPath),
        _ => throw new InvalidOperationException($"unknown owner {owner}"),
    };

    private static string MergeKey(SubprogramPart part) => GraphIds.SubprogramMergeKey(part.QName, part.Parameters.Select(p => p.Type));

    /// <summary>The part whose spelling names the entity: the first declaration, else the first body.</summary>
    private static T Canonical<T>(List<T> parts) where T : class => parts[0];

    /// <summary>Declarations (specs) before bodies, then by file and line, so the first part is the canonical one.</summary>
    private static List<PackagePart> Ordered(IGrouping<string, PackagePart> group) =>
        group.OrderBy(p => p.IsBody).ThenBy(p => p.Node.File.Path, StringComparer.Ordinal).ThenBy(p => p.Node.Start.Byte).ToList();

    private static List<SubprogramPart> Ordered(IGrouping<string, SubprogramPart> group) =>
        group.OrderBy(p => p.IsCompletion).ThenBy(p => p.Node.File.Path, StringComparer.Ordinal).ThenBy(p => p.Node.Start.Byte).ToList();

    private static Dictionary<string, object> Located(AstNode node) => new()
    {
        [GraphProps.File] = node.File.Path,
        [GraphProps.Line] = node.Start.Line,
    };

    private static void SetFirst(Dictionary<string, object> props, string prop, IEnumerable<string?> candidates)
    {
        var value = candidates.FirstOrDefault(v => v is not null);
        if (value is not null) props[prop] = value;
    }

    private static string Site(AstNode node) => GraphIds.Site(node.File.Path, node.Start.Line, node.Start.Col);
}
