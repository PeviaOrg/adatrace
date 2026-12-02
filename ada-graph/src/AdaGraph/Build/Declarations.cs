using AdaGraph.Ada;
using AdaGraph.Input;

namespace AdaGraph.Build;

/// <summary>Where a declaration belongs, resolved to a node id once all files are collected.</summary>
public abstract record Owner;

/// <summary>A library unit without a parent unit: owned by its file.</summary>
public sealed record OwnerFile(string Path) : Owner;

/// <summary>Declared in a package's region.</summary>
public sealed record OwnerPackage(string QName) : Owner;

/// <summary>Declared in a subprogram's declarative part.</summary>
public sealed record OwnerSubprogram(SubprogramPart Part) : Owner;

/// <summary>
/// Named by its parent unit: a child library unit (<c>Tokeneer.Door</c> belongs to <c>Tokeneer</c>) or a subunit
/// (<c>separate (P)</c>). Resolves to that package, else to the one subprogram with that name, else to the file.
/// </summary>
public sealed record OwnerByName(string QName, string FallbackPath) : Owner;

/// <summary>One spec or body of a package, as found in one file.</summary>
public sealed record PackagePart(
    string QName,
    AstNode Node,
    bool IsBody,
    bool IsGeneric,
    bool IsLibraryUnit,
    Owner Owner,
    string? SparkMode,
    DocBlock? Doc,
    UnitContext Context);

public sealed record ParameterInfo(string Name, string Mode, string Type, bool HasDefault);

/// <summary>A compilation unit's context clauses (RM 10.1.2): the units it withs and the packages it uses, as written.</summary>
public sealed record UnitContext(IReadOnlyList<string> Withs, IReadOnlyList<string> Uses)
{
    public static UnitContext None { get; } = new([], []);
}

/// <summary>One declaration or body of a subprogram, as found in one file.</summary>
public sealed record SubprogramPart(
    string QName,
    string Name,
    string FullName,
    bool IsFunction,
    AstNode Node,
    bool IsCompletion,
    bool IsLibraryUnit,
    Owner Owner,
    IReadOnlyList<ParameterInfo> Parameters,
    string? ResultType,
    IReadOnlyDictionary<string, string> Aspects,
    DocBlock? Doc,
    UnitContext Context);

/// <summary>A package-level object, constant, named number or abstract state.</summary>
public sealed record VariablePart(string QName, string Kind, string? Type, AstNode NameNode, string PackageQName);

/// <summary>An object or named number declared in a subprogram: not a graph node, but it hides outer names (RM 8.3).</summary>
public sealed record LocalPart(string QName, string Name, SubprogramPart Subprogram);

/// <summary>A type or subtype declaration: not a graph node, but <c>T (X)</c> must be known as a conversion, not a call.</summary>
public sealed record TypePart(string QName, string Name, Owner Owner);

/// <summary>A task or protected unit (RM 9.1, 9.4): not mapped, but calls into it must not look like unknown names.</summary>
public sealed record ConcurrentUnitPart(string QName, string Name, Owner Owner);

public enum FormalKind { Subprogram, Object, Type }

/// <summary>A generic formal (RM 12.1): bound at instantiation, so calls to a formal subprogram have no target.</summary>
public sealed record FormalPart(string QName, string Name, FormalKind Kind, Owner Owner);

public enum AliasKind { Package, Subprogram }

/// <summary>
/// A renaming (RM 8.5) or generic instantiation (RM 12.3): a new name for <see cref="Target"/> (as written),
/// resolved where it's declared. Not a graph node; names through it resolve to what it denotes.
/// </summary>
public sealed record AliasPart(string QName, string Name, string Target, AliasKind Kind, bool IsInstance, Owner Owner, AstNode Node);

/// <summary>A use clause inside a declarative region (RM 8.4); library-level ones are in <see cref="UnitContext"/>.</summary>
public sealed record UseClausePart(string PackageName, AstNode Node);

/// <summary>Everything collected from all files, before merging.</summary>
public sealed class Declarations
{
    public List<PackagePart> Packages { get; } = [];
    public List<SubprogramPart> Subprograms { get; } = [];
    public List<VariablePart> Variables { get; } = [];
    public List<LocalPart> Locals { get; } = [];
    public List<AliasPart> Aliases { get; } = [];
    public List<UseClausePart> UseClauses { get; } = [];
    public List<TypePart> Types { get; } = [];
    public List<FormalPart> Formals { get; } = [];
    public List<ConcurrentUnitPart> ConcurrentUnits { get; } = [];
}
