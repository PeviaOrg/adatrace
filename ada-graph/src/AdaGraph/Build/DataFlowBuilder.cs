using AdaGraph.Ada;
using AdaGraph.Input;
using AdaGraph.Model;
using AdaGraph.Resolve;

namespace AdaGraph.Build;

/// <summary>
/// Package state and data flow. SPARK contracts are the primary source, because GNATprove has proved them:
/// <list type="bullet">
/// <item><c>Global</c>, <c>Refined_Global</c> (SPARK RM 6.1.4, 7.2.4): <c>Input</c> -> READS, <c>Output</c> -> WRITES,
/// <c>In_Out</c> -> both; <c>Proof_In</c> (ghost only) and <c>null</c> give nothing. A name or list without a mode is
/// <c>Input</c>.</item>
/// <item><c>Depends</c>, <c>Refined_Depends</c> (6.1.5, 7.2.5): FLOWS_TO from every input to every output, with
/// <c>=>+</c> adding the output to its own inputs; <c>F'Result</c> has no node and is skipped.</item>
/// <item><c>Refined_State</c> (7.2.2): CONSTITUENT_OF from each constituent to its abstract state.</item>
/// </list>
/// Subprograms with no Global or Refined_Global (SPARK computes those, so code often omits them) get READS and
/// WRITES from their bodies instead, marked <c>source: body</c>: assignment targets and package variables passed as
/// out or in out actuals are written; package variables in expressions are read; constants are not state.
/// Body effects are direct only: what callees touch is reached through CALLS.
/// </summary>
public sealed class DataFlowBuilder(
    Declarations declarations,
    StructureBuilder structure,
    ScopeTable scopes,
    IReadOnlyDictionary<AstNode, Entity> resolvedCalls,
    GraphWriterState graph)
{
    private const string ModeInput = "Input";
    private const string ModeOutput = "Output";
    private const string ModeInOut = "In_Out";
    private const string NullName = "null";

    private readonly HashSet<string> _withGlobal = new(StringComparer.Ordinal);
    private readonly Dictionary<(string From, string To), SortedSet<string>> _flows = [];

    public void Build()
    {
        foreach (var part in declarations.Subprograms) ReadContracts(part, structure.SubprogramId(part));
        foreach (var part in declarations.Packages) ReadRefinedState(part);

        foreach (var ((from, to), via) in _flows)
            graph.AddEdge(GraphEdgeTypes.FlowsTo, from, to, new() { [GraphProps.Via] = via.ToList() });

        foreach (var part in declarations.Subprograms.Where(p => p.IsCompletion))
        {
            var id = structure.SubprogramId(part);
            if (!_withGlobal.Contains(id)) ReadBody(part.Node, id);
        }
    }

    private void ReadContracts(SubprogramPart part, string subprogramId)
    {
        foreach (var (mark, value) in Aspects.Values(part.Node))
        {
            if (Aspects.Is(mark, AspectNames.Global) || Aspects.Is(mark, AspectNames.RefinedGlobal))
            {
                _withGlobal.Add(subprogramId);
                ReadGlobal(value, subprogramId);
            }
            else if (Aspects.Is(mark, AspectNames.Depends) || Aspects.Is(mark, AspectNames.RefinedDepends))
            {
                ReadDepends(value, subprogramId);
            }
        }
    }

    private void ReadGlobal(AstNode value, string subprogramId)
    {
        var associations = ContractNames.Associations(value);
        if (associations is null)
        {
            foreach (var name in ContractNames.Names(value)) Access(subprogramId, name, reads: true, writes: false);
            return;
        }
        foreach (var association in associations)
        {
            var mode = ContractNames.ChoiceText(association);
            var reads = Same(mode, ModeInput) || Same(mode, ModeInOut);
            var writes = Same(mode, ModeOutput) || Same(mode, ModeInOut);
            if (!reads && !writes) continue; // Proof_In: read by contracts only
            foreach (var name in ContractNames.Names(association.Value)) Access(subprogramId, name, reads, writes);
        }
    }

    private void Access(string subprogramId, AstNode name, bool reads, bool writes)
    {
        if (ResolveData(name, allowParameter: false) is not { } variable) return;
        var props = new Dictionary<string, object> { [GraphProps.Source] = GraphValues.SourceGlobal };
        if (reads) graph.AddEdge(GraphEdgeTypes.Reads, subprogramId, variable, props);
        if (writes) graph.AddEdge(GraphEdgeTypes.Writes, subprogramId, variable, new(props));
    }

    private void ReadDepends(AstNode value, string subprogramId)
    {
        foreach (var association in ContractNames.Associations(value) ?? [])
        {
            var outputs = association.Choices.SelectMany(ContractNames.Names).Select(n => ResolveData(n, allowParameter: true)).OfType<string>().ToList();
            var inputs = ContractNames.Names(association.Value).Select(n => ResolveData(n, allowParameter: true)).OfType<string>().ToList();
            foreach (var output in outputs)
            foreach (var input in association.Plus ? inputs.Append(output) : inputs)
            {
                if (!_flows.TryGetValue((input, output), out var via)) _flows[(input, output)] = via = new(StringComparer.Ordinal);
                via.Add(subprogramId);
            }
        }
    }

    /// <summary><c>Refined_State => (State => (A, B), Input => Child.Input)</c> on a package body.</summary>
    private void ReadRefinedState(PackagePart part)
    {
        foreach (var (mark, value) in Aspects.Values(part.Node).Where(a => Aspects.Is(a.Mark, AspectNames.RefinedState)))
        foreach (var association in ContractNames.Associations(value) ?? [])
        {
            var states = association.Choices.SelectMany(ContractNames.Names).Select(n => ResolveData(n, allowParameter: false)).OfType<string>().ToList();
            foreach (var constituent in ContractNames.Names(association.Value).Select(n => ResolveData(n, allowParameter: false)).OfType<string>())
            foreach (var state in states)
                graph.AddEdge(GraphEdgeTypes.ConstituentOf, constituent, state);
        }
    }

    /// <summary>
    /// The variable (or parameter) a contract name denotes; a diagnostic with the reason if none. A nested subprogram's
    /// contract may name its enclosing subprogram's locals and parameters (SPARK RM 6.1.4): those resolve, but are not
    /// package state, so they give no READS or WRITES and no diagnostic.
    /// </summary>
    private string? ResolveData(AstNode name, bool allowParameter)
    {
        var text = AstText.DottedName(name);
        if (Same(text, NullName)) return null; // `null => X` in the record-aggregate form
        var candidates = scopes.Resolve(text, name);
        var nearest = candidates.FirstOrDefault();
        if (nearest is not null && (nearest.Entity.Kind == EntityKind.Variable || (allowParameter && nearest.Entity.Kind == EntityKind.Parameter)))
            return nearest.Entity.Id;
        if (nearest?.Entity.Kind is EntityKind.Local or EntityKind.Parameter) return null;

        var reason = candidates.FirstOrDefault(c => c.Entity.Kind == EntityKind.ExternalUnit) is { } unit
            ? $"unit {unit.Entity.QName} is not in the input"
            : candidates.Any(c => c.Entity.Kind == EntityKind.ConcurrentUnit)
                ? "task or protected unit, which ada-graph does not map"
                : "no variable of that name in the input";
        graph.UnresolvedNames.Add(new Unresolved(Site(name), text, reason));
        return null;
    }

    /// <summary>Direct reads and writes of package variables in a body, for a subprogram without a Global contract.</summary>
    private void ReadBody(AstNode body, string subprogramId)
    {
        var outActuals = new HashSet<AstNode>();
        var pending = new Stack<AstNode>(body.Children.Reverse());
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (IsOwnScope(node)) continue;

            if (resolvedCalls.TryGetValue(node, out var callee)) RecordOutActuals(node, callee, subprogramId, outActuals);
            if (node.Kind == AdaKinds.AssignmentStatement)
            {
                var target = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.VariableName);
                if (target is not null) BodyAccess(subprogramId, RootName(target), GraphEdgeTypes.Writes);
            }
            foreach (var operand in AstText.Operands(node))
            {
                var name = RootName(operand);
                if (!outActuals.Contains(name)) BodyAccess(subprogramId, name, GraphEdgeTypes.Reads);
            }
            for (var i = node.Children.Count - 1; i >= 0; i--) pending.Push(node.Children[i]);
        }
    }

    /// <summary>A package variable passed for an out or in out formal is written; for an out formal it isn't read.</summary>
    private void RecordOutActuals(AstNode call, Entity callee, string subprogramId, HashSet<AstNode> outActuals)
    {
        var parameters = callee.Parameters ?? [];
        var actualPart = call.Children.FirstOrDefault(c => c.Kind == AdaKinds.ActualParameterPart);
        if (actualPart is null) return;

        var position = 0;
        foreach (var association in actualPart.Children.Where(c => c.Kind == AdaKinds.ParameterAssociation))
        {
            var choice = association.Children.FirstOrDefault(c => c.Kind == AdaKinds.ComponentChoiceList);
            var formal = choice is null
                ? parameters.ElementAtOrDefault(position++)
                : parameters.FirstOrDefault(p => GraphIds.NameKey(p.Name) == GraphIds.NameKey(AstText.Of(choice)));
            if (formal is null || !formal.Mode.Contains("out", StringComparison.Ordinal)) continue;

            var term = association.Children.LastOrDefault(c => c.Kind == AdaKinds.Expression)?.Children.SingleOrDefault();
            if (term is null || AstText.Operands(term).ToList() is not [var operand]) continue;
            var name = RootName(operand);
            BodyAccess(subprogramId, name, GraphEdgeTypes.Writes);
            if (formal.Mode == "out") outActuals.Add(name);
        }
    }

    private void BodyAccess(string subprogramId, AstNode name, string edgeType)
    {
        if (name.Kind is not (AdaKinds.Identifier or AdaKinds.SelectedComponent)) return;
        var text = AstText.DottedName(name);
        if (text.Contains('(') || text.Contains('\'')) return;
        var nearest = scopes.Resolve(text, name).FirstOrDefault();
        if (nearest is { Entity: { Kind: EntityKind.Variable, IsConstant: false } entity })
            graph.AddEdge(edgeType, subprogramId, entity.Id, new() { [GraphProps.Source] = GraphValues.SourceBody });
    }

    /// <summary>The object a name starts from: <c>Arr (I)</c> -> <c>Arr</c>, <c>Rec.F</c> stays (the resolver stops at Rec).</summary>
    private static AstNode RootName(AstNode name)
    {
        while (true)
        {
            if (name.Kind == AdaKinds.FunctionCall && name.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name) is { } called)
                name = called;
            else if (name.Kind == AdaKinds.SelectedComponent && name.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Prefix) is { Kind: AdaKinds.FunctionCall } prefix)
                name = prefix;
            else
                return name;
        }
    }

    /// <summary>Nested units and non-executable parts that the enclosing body's effects don't include.</summary>
    private static bool IsOwnScope(AstNode node) => node.Kind is
        AdaKinds.SubprogramBody or AdaKinds.SubprogramDeclaration or AdaKinds.ExpressionFunctionDeclaration
        or AdaKinds.NullProcedureDeclaration or AdaKinds.PackageBody or AdaKinds.PackageDeclaration
        or AdaKinds.GenericPackageDeclaration or AdaKinds.GenericSubprogramDeclaration or AdaKinds.BodyStub
        or AdaKinds.AspectSpecification or AdaKinds.Pragma or AdaKinds.ProcedureSpecification or AdaKinds.FunctionSpecification;

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Site(AstNode node) => GraphIds.Site(node.File.Path, node.Start.Line, node.Start.Col);
}
