using AdaGraph.Ada;
using AdaGraph.Input;
using AdaGraph.Model;
using AdaGraph.Resolve;

namespace AdaGraph.Build;

/// <summary>
/// CALLS edges (RM 6.4): from the innermost subprogram enclosing a call site to the one subprogram the call denotes.
/// <list type="bullet">
/// <item>Call sites are procedure call statements, <c>F (Args)</c> in expressions, and bare names in expressions that
/// denote a parameterless function (<c>Latch.IsLocked</c>).</item>
/// <item>A statement calls a procedure, an expression a function; the actuals must fit the parameters (count, names,
/// defaults). Among the fitting subprograms the nearest scope wins; a tie is an ambiguous call with no edge.</item>
/// <item>Not calls: attribute references (<c>T'Pos (X)</c>), indexing, conversions and selected components (the nearest
/// declaration is an object or a type), assignment targets.</item>
/// <item>Skipped: calls in aspects (contracts) and pragmas, which are proof-time rather than run-time, and calls during
/// package elaboration, which have no calling subprogram.</item>
/// </list>
/// Calls that certainly are calls (a statement, or a name with actuals) but resolve to no subprogram in the input are
/// reported with the reason; bare names that resolve to nothing are mostly objects and enumeration literals, so not.
/// </summary>
public sealed class CallBuilder(ScopeTable scopes, GraphWriterState graph)
{
    private readonly Dictionary<(string Caller, string Callee), List<AstNode>> _sites = [];
    private readonly Dictionary<AstNode, Entity> _resolved = [];

    /// <summary>Every call site that got an edge, with the subprogram it calls (for out-parameter writes, 3.4).</summary>
    public IReadOnlyDictionary<AstNode, Entity> ResolvedCalls => _resolved;

    public void Build(AstRun run)
    {
        foreach (var file in run.Files) Visit(file.Root);

        foreach (var ((caller, callee), sites) in _sites)
        {
            var ordered = sites.OrderBy(s => s.Start.Byte).Select(Site).ToList();
            graph.AddEdge(GraphEdgeTypes.Calls, caller, callee, new() { [GraphProps.Sites] = ordered });
        }
    }

    private void Visit(AstNode root)
    {
        var pending = new Stack<AstNode>([root]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Kind is AdaKinds.AspectSpecification or AdaKinds.Pragma or AdaKinds.WithClause or AdaKinds.UseClause) continue;

            if (CallSiteOf(node) is { } call) Resolve(call);
            for (var i = node.Children.Count - 1; i >= 0; i--) pending.Push(node.Children[i]);
        }
    }

    private sealed record CallSite(AstNode Site, string Name, IReadOnlyList<string?> Actuals, bool IsFunction, bool IsCertain);

    /// <summary>The call a node makes, if it's a call site; null for everything else.</summary>
    private static CallSite? CallSiteOf(AstNode node)
    {
        switch (node.Kind)
        {
            case AdaKinds.ProcedureCallStatement:
            {
                var (name, actuals) = NameAndActuals(node);
                return name is null ? null : new CallSite(node, name, actuals, IsFunction: false, IsCertain: true);
            }
            case AdaKinds.FunctionCall when IsInExpression(node):
            {
                var (name, actuals) = NameAndActuals(node);
                return name is null ? null : new CallSite(node, name, actuals, IsFunction: true, IsCertain: true);
            }
            case AdaKinds.Identifier or AdaKinds.SelectedComponent when AstText.IsOperand(node):
                var bareName = AstText.DottedName(node);
                return IsPlainName(bareName) ? new CallSite(node, bareName, [], IsFunction: true, IsCertain: false) : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// A name with actuals is evaluated as an expression when it's a term, or the prefix of a selected component
    /// (<c>F (X).Field</c>). Elsewhere the same shape is a generic actual part (<c>is new G (T)</c>), a constrained
    /// subtype (<c>String (1 .. 10)</c>) or an assignment target, none of them calls.
    /// </summary>
    private static bool IsInExpression(AstNode node) =>
        AstText.IsOperand(node) ||
        (node.Field == AdaKinds.Fields.Prefix && node.Parent?.Kind == AdaKinds.SelectedComponent);

    /// <summary>
    /// The called name and the actuals (null for positional, else the formal's name) of a call statement or function
    /// call. Null name for an attribute reference (<c>Character'Pos (C)</c>) or a call of a call's result.
    /// </summary>
    private static (string? Name, IReadOnlyList<string?> Actuals) NameAndActuals(AstNode call)
    {
        var nameParts = call.Children.Where(c => c.Field == AdaKinds.Fields.Name).ToList();
        var actualPart = call.Children.FirstOrDefault(c => c.Kind == AdaKinds.ActualParameterPart);
        if (nameParts.Count == 1 && nameParts[0].Kind == AdaKinds.FunctionCall && actualPart is null)
            return NameAndActuals(nameParts[0]); // `P (X);` parsed as a statement around a call
        if (nameParts.Count != 1 || nameParts[0].Kind is not (AdaKinds.Identifier or AdaKinds.SelectedComponent)) return (null, []);

        var name = AstText.DottedName(nameParts[0]);
        if (!IsPlainName(name)) return (null, []); // `Table (I).Text (1 .. 2)`: a slice of a component, not a called name
        var actuals = actualPart?.Children.Where(c => c.Kind == AdaKinds.ParameterAssociation).Select(FormalName).ToList() ?? [];
        return (name, actuals);
    }

    /// <summary>An identifier or expanded name, not containing an indexed or called prefix or an attribute.</summary>
    private static bool IsPlainName(string name) => !name.Contains('(') && !name.Contains('\'');

    private static string? FormalName(AstNode association)
    {
        var choice = association.Children.FirstOrDefault(c => c.Kind == AdaKinds.ComponentChoiceList);
        return choice is null ? null : AstText.Of(choice);
    }

    private void Resolve(CallSite call)
    {
        var region = scopes.RegionAt(call.Site);
        var caller = region?.Chain().FirstOrDefault(r => !r.IsPackage);
        if (caller is null) return; // package elaboration: no calling subprogram

        var candidates = scopes.Resolve(call.Name, region);
        var fitting = candidates
            .Where(c => c.Entity.Kind == EntityKind.Subprogram && c.Entity.IsFunction == call.IsFunction && Fits(c.Entity, call.Actuals))
            .ToList();
        var blockers = candidates.Where(c => c.Entity.Kind is EntityKind.Variable or EntityKind.Parameter or EntityKind.Local or EntityKind.Type);

        if (fitting.Count == 0)
        {
            if (call.IsCertain && !blockers.Any()) ReportUnresolved(call, candidates);
            return;
        }

        var nearest = fitting.Min(c => c.Distance);
        if (blockers.Any(b => b.Distance < nearest)) return; // hidden by an object or type: indexing or conversion

        var bestEntities = fitting.Where(c => c.Distance == nearest).Select(c => c.Entity).DistinctBy(e => e.Id).ToList();
        var best = bestEntities.Select(e => e.Id).Order(StringComparer.Ordinal).ToList();
        if (best.Count == 1)
        {
            if (!_sites.TryGetValue((caller.Id, best[0]), out var sites)) _sites[(caller.Id, best[0])] = sites = [];
            sites.Add(call.Site);
            _resolved[call.Site] = bestEntities[0];
        }
        else
        {
            graph.AmbiguousCalls.Add(new Ambiguous(Site(call.Site), call.Name, best));
        }
    }

    private void ReportUnresolved(CallSite call, IReadOnlyList<Candidate> candidates)
    {
        string? reason;
        if (candidates.FirstOrDefault(c => c.Entity.Kind == EntityKind.ConcurrentUnit) is { } concurrent)
            reason = $"operation of task or protected unit {concurrent.Entity.Name}, which ada-graph does not map";
        else if (candidates.Any(c => c.Entity.Kind == EntityKind.GenericFormal))
            reason = "generic formal subprogram, bound at instantiation";
        else if (candidates.Any(c => c.Entity.Kind == EntityKind.Subprogram))
            reason = "no subprogram of that name matches the call's kind and arguments";
        else if (candidates.FirstOrDefault(c => c.Entity.Kind == EntityKind.Instance) is { } instance)
            reason = $"instance of {instance.Entity.Target}, a generic not in the input";
        else if (candidates.FirstOrDefault(c => c.Entity.Kind == EntityKind.ExternalUnit) is { } unit)
            reason = $"unit {unit.Entity.QName} is not in the input";
        else if (StandardNames.Types.Contains(call.Name))
            reason = null; // conversion to a Standard type
        else
            reason = "no declaration found";

        if (reason is not null) graph.UnresolvedCalls.Add(new Unresolved(Site(call.Site), call.Name, reason));
    }

    /// <summary>
    /// Whether actuals fit a subprogram's parameters (RM 6.4.1): positional ones first, named ones naming remaining
    /// parameters, and every parameter not given an actual has a default.
    /// </summary>
    private static bool Fits(Entity subprogram, IReadOnlyList<string?> actuals)
    {
        var parameters = subprogram.Parameters ?? [];
        var positional = actuals.TakeWhile(a => a is null).Count();
        if (positional > parameters.Count) return false;

        var named = actuals.Skip(positional).ToList();
        if (named.Any(n => n is null)) return false;
        var remaining = parameters.Skip(positional).ToList();
        if (named.Any(n => !remaining.Any(p => GraphIds.NameKey(p.Name) == GraphIds.NameKey(n!)))) return false;

        return remaining.All(p => p.HasDefault || named.Any(n => GraphIds.NameKey(n!) == GraphIds.NameKey(p.Name)));
    }

    private static string Site(AstNode node) => GraphIds.Site(node.File.Path, node.Start.Line, node.Start.Col);
}
