using AdaGraph.Model;

namespace AdaGraph.Resolve;

/// <summary>
/// A declarative region (RM 8.1): a package (spec and body together) or a subprogram. Holds what's declared
/// directly in it, its enclosing region, and the with and use clauses that apply in it.
/// </summary>
public sealed class Region(string id, string simpleName, Region? parent, bool isPackage)
{
    private readonly Dictionary<string, List<Entity>> _declarations = new(StringComparer.Ordinal);

    /// <summary>The graph id of the package or subprogram.</summary>
    public string Id { get; } = id;

    /// <summary>The region's own simple name, by which code inside it can name it (<c>Door</c> in <c>Door.X</c>).</summary>
    public string SimpleName { get; } = simpleName;

    public Region? Parent { get; } = parent;
    public bool IsPackage { get; } = isPackage;

    /// <summary>Library units named in the context clauses of the unit's spec and body (RM 10.1.2).</summary>
    public List<string> Withs { get; } = [];

    /// <summary>Packages named in use clauses that apply in this region (RM 8.4).</summary>
    public List<string> Uses { get; } = [];

    public void Declare(string name, Entity entity)
    {
        var key = GraphIds.NameKey(name);
        if (!_declarations.TryGetValue(key, out var list)) _declarations[key] = list = [];
        if (!list.Any(e => e.Id == entity.Id)) list.Add(entity);
    }

    public IReadOnlyList<Entity> Declared(string name) =>
        _declarations.TryGetValue(GraphIds.NameKey(name), out var list) ? list : [];

    /// <summary>This region and its enclosing regions, innermost first.</summary>
    public IEnumerable<Region> Chain()
    {
        for (var r = this; r is not null; r = r.Parent) yield return r;
    }

    public override string ToString() => Id;
}
