using AdaGraph.Build;

namespace AdaGraph.Resolve;

public enum EntityKind
{
    Package,
    Subprogram,
    Variable,
    Parameter,

    /// <summary>An object declared in a subprogram, or a generic formal object: no graph node, but it hides outer names.</summary>
    Local,

    /// <summary>A task or protected unit (RM 9): not mapped, so calls of its entries and operations have no target.</summary>
    ConcurrentUnit,

    /// <summary>A generic formal subprogram (RM 12.6): bound at instantiation, so a call to it has no target.</summary>
    GenericFormal,

    /// <summary>A type or subtype: no graph node; <c>T (X)</c> is a conversion.</summary>
    Type,

    /// <summary>An instance of a generic that isn't in the input (e.g. <c>Ada.Unchecked_Conversion</c>).</summary>
    Instance,

    /// <summary>A unit named in a with clause that isn't in the input (e.g. <c>Ada.Text_IO</c>).</summary>
    ExternalUnit,
}

/// <summary>
/// Something a name can denote. <see cref="Id"/> is the graph node id for packages, subprograms, variables and
/// parameters; for the other kinds it's a descriptive id that is not a node.
/// </summary>
public sealed record Entity(EntityKind Kind, string Id, string QName, string Name)
{
    /// <summary>A subprogram's parameters, for matching calls by arity (3.3).</summary>
    public IReadOnlyList<ParameterInfo>? Parameters { get; init; }

    /// <summary>A subprogram that is a function (called in expressions) rather than a procedure (called by statements).</summary>
    public bool IsFunction { get; init; }

    /// <summary>A variable that is a constant or named number: reading it is not reading state.</summary>
    public bool IsConstant { get; init; }

    /// <summary>For <see cref="EntityKind.Instance"/>: the generic it instantiates, as written.</summary>
    public string? Target { get; init; }

    /// <summary>For a package: the id of its region, to look up names declared in it.</summary>
    internal string? RegionId { get; init; }

    /// <summary>For a renaming or instance (internal; never returned): what it denotes, resolved on use.</summary>
    internal AliasPart? Alias { get; init; }

    internal Region? AliasRegion { get; init; }

    public bool IsNode => Kind is EntityKind.Package or EntityKind.Subprogram or EntityKind.Variable or EntityKind.Parameter;
}

/// <summary>
/// One meaning of a name at a site. <see cref="Distance"/> ranks candidates: 0 for the innermost region, one more
/// per enclosing region, then use-visible (100+) and library units through with clauses (200). Callers choose
/// among overloads by arity first and then by distance, which approximates hiding (RM 8.3).
/// </summary>
public sealed record Candidate(Entity Entity, int Distance)
{
    /// <summary>Reached through an instance of a generic in the input: the generic's own declaration.</summary>
    public bool ViaInstance { get; init; }

    /// <summary>The name selects into this object (<c>Rec.Field</c>): it denotes part of the entity.</summary>
    public bool IsSelectedComponent { get; init; }
}
