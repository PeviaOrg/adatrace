using AdaGraph.Ada;
using AdaGraph.Build;
using AdaGraph.Input;
using AdaGraph.Model;

namespace AdaGraph.Resolve;

/// <summary>
/// Name resolution without type information: what a name written at a site may denote (RM 8). Built from the
/// collected declarations after merging, so a package's spec and body are one region, as are a subprogram's.
/// Simplifications, all on the lenient side: private parts count as visible, child units are visible in their
/// parent's region without a with clause, and overloads are not resolved here (callers filter by arity).
/// </summary>
public sealed class ScopeTable
{
    private const int UseDistance = 100;
    private const int WithDistance = 200;
    private const int MaxAliasDepth = 8;

    private readonly Dictionary<string, Region> _regions = new(StringComparer.Ordinal);
    private readonly Dictionary<AstNode, Region> _regionByNode = [];
    private readonly Dictionary<string, Entity> _libraryUnits = new(StringComparer.Ordinal); // name key -> unit

    public ScopeTable(Declarations declarations, StructureBuilder structure)
    {
        var packages = declarations.Packages.GroupBy(p => GraphIds.NameKey(p.QName)).Select(g => g.OrderBy(p => p.IsBody).ToList()).ToList();
        var subprograms = declarations.Subprograms.GroupBy(structure.SubprogramId).ToList();

        // Regions first (parents may be declared after children), then what's declared in them.
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var parts in packages) owners[structure.PackageId(parts[0].QName)!] = structure.OwnerId(parts[0].Owner);
        foreach (var group in subprograms) owners[group.Key] = structure.OwnerId(Canonical(group).Owner);

        foreach (var parts in packages)
        {
            var region = GetOrCreateRegion(structure.PackageId(parts[0].QName)!, SimpleName(parts[0].QName), owners, isPackage: true);
            foreach (var part in parts)
            {
                _regionByNode[part.Node] = region;
                region.Withs.AddRange(part.Context.Withs);
                region.Uses.AddRange(part.Context.Uses);
            }
            var entity = new Entity(EntityKind.Package, region.Id, parts[0].QName, SimpleName(parts[0].QName)) { RegionId = region.Id };
            DeclareInOwner(owners[region.Id], entity.Name, entity);
            if (parts.Any(p => p.IsLibraryUnit) || parts[0].Owner is OwnerByName) _libraryUnits.TryAdd(GraphIds.NameKey(parts[0].QName), entity);
        }

        foreach (var group in subprograms)
        {
            var canonical = Canonical(group);
            var region = GetOrCreateRegion(group.Key, canonical.Name, owners, isPackage: false);
            foreach (var part in group)
            {
                _regionByNode[part.Node] = region;
                region.Withs.AddRange(part.Context.Withs);
                region.Uses.AddRange(part.Context.Uses);
            }
            var entity = new Entity(EntityKind.Subprogram, group.Key, canonical.QName, canonical.Name) { Parameters = canonical.Parameters, IsFunction = canonical.IsFunction };
            DeclareInOwner(owners[group.Key], canonical.Name, entity);
            if (group.Any(p => p.IsLibraryUnit)) _libraryUnits.TryAdd(GraphIds.NameKey(canonical.QName), entity);

            foreach (var parameter in canonical.Parameters)
                region.Declare(parameter.Name, new Entity(EntityKind.Parameter, GraphIds.Parameter(canonical.FullName, parameter.Name),
                    $"{canonical.QName}.{parameter.Name}", parameter.Name));
        }

        foreach (var variable in declarations.Variables)
        {
            var id = structure.PackageId(variable.PackageQName);
            if (id is not null && _regions.TryGetValue(id, out var region))
                region.Declare(SimpleName(variable.QName), new Entity(EntityKind.Variable, GraphIds.Variable(variable.QName), variable.QName, SimpleName(variable.QName))
                {
                    IsConstant = variable.Kind == GraphValues.VariableConstant,
                });
        }

        foreach (var local in declarations.Locals)
            if (_regions.TryGetValue(structure.SubprogramId(local.Subprogram), out var region))
                region.Declare(local.Name, new Entity(EntityKind.Local, "local:" + local.QName, local.QName, local.Name));

        foreach (var type in declarations.Types)
            if (_regions.TryGetValue(structure.OwnerId(type.Owner), out var region))
                region.Declare(type.Name, new Entity(EntityKind.Type, "type:" + type.QName, type.QName, type.Name));

        foreach (var unit in declarations.ConcurrentUnits)
            if (_regions.TryGetValue(structure.OwnerId(unit.Owner), out var region))
                region.Declare(unit.Name, new Entity(EntityKind.ConcurrentUnit, "concurrent:" + unit.QName, unit.QName, unit.Name));

        foreach (var formal in declarations.Formals)
        {
            if (!_regions.TryGetValue(structure.OwnerId(formal.Owner), out var region)) continue;
            var (kind, prefix) = formal.Kind switch
            {
                FormalKind.Subprogram => (EntityKind.GenericFormal, "formal:"),
                FormalKind.Object => (EntityKind.Local, "local:"),
                _ => (EntityKind.Type, "type:"),
            };
            region.Declare(formal.Name, new Entity(kind, prefix + formal.QName, formal.QName, formal.Name));
        }

        foreach (var alias in declarations.Aliases)
            if (_regions.TryGetValue(structure.OwnerId(alias.Owner), out var region))
                region.Declare(alias.Name, new Entity(EntityKind.Instance, "alias:" + alias.QName, alias.QName, alias.Name) { Alias = alias, AliasRegion = region });

        foreach (var use in declarations.UseClauses)
            RegionAt(use.Node)?.Uses.Add(use.PackageName);
    }

    /// <summary>
    /// The candidates for <paramref name="name"/> (a simple or dotted name, as written) at <paramref name="site"/>,
    /// nearest first, then by id. Empty if the name denotes nothing ada-graph knows.
    /// </summary>
    public IReadOnlyList<Candidate> Resolve(string name, AstNode site) => Resolve(name, RegionAt(site));

    public IReadOnlyList<Candidate> Resolve(string name, Region? region) =>
        ResolveDotted(Components(name), region, includeUses: true, aliasDepth: 0)
            .GroupBy(c => c.Entity.Id).Select(g => g.MinBy(c => c.Distance)!)
            .OrderBy(c => c.Distance).ThenBy(c => c.Entity.Id, StringComparer.Ordinal)
            .ToList();

    /// <summary>The innermost region enclosing a site, or null at library level (context clauses, unknown code).</summary>
    public Region? RegionAt(AstNode site)
    {
        for (var node = site; node is not null; node = node.Parent)
            if (_regionByNode.TryGetValue(node, out var region)) return region;
        return null;
    }

    private List<Candidate> ResolveDotted(IReadOnlyList<string> components, Region? region, bool includeUses, int aliasDepth)
    {
        if (components.Count == 0) return [];
        var withs = region?.Chain().SelectMany(r => r.Withs).ToList() ?? [];
        var current = Expand(Lookup(components[0], region, withs, includeUses), aliasDepth);

        for (var i = 1; i < components.Count && current.Count > 0; i++)
        {
            var next = new List<Candidate>();
            foreach (var candidate in current)
            {
                var entity = candidate.Entity;
                switch (entity.Kind)
                {
                    case EntityKind.Package when entity.RegionId is not null:
                        next.AddRange(_regions[entity.RegionId].Declared(components[i])
                            .Select(e => new Candidate(e, candidate.Distance) { ViaInstance = candidate.ViaInstance }));
                        break;
                    case EntityKind.ExternalUnit:
                        var longer = $"{entity.QName}.{components[i]}";
                        // Stay external while the name is (a prefix of) a withed unit; past that it's a declaration in it.
                        next.Add(withs.Any(w => IsPrefixOf(longer, w))
                            ? candidate with { Entity = entity with { QName = longer, Name = components[i], Id = "unit:" + longer } }
                            : candidate);
                        break;
                    case EntityKind.Variable or EntityKind.Parameter or EntityKind.Local or EntityKind.Type:
                        next.Add(candidate with { IsSelectedComponent = true }); // Rec.Field denotes part of Rec
                        break;
                    case EntityKind.Instance or EntityKind.ConcurrentUnit:
                        next.Add(candidate); // a declaration in something ada-graph doesn't map
                        break;
                }
            }
            // A selected component or an external name stops descending; drop duplicates that stayed in place.
            current = Expand(next, aliasDepth).Distinct().ToList();
        }
        return current;
    }

    /// <summary>Direct visibility (enclosing regions), then use-visibility, then library units through with clauses.</summary>
    private List<Candidate> Lookup(string name, Region? region, List<string> withs, bool includeUses)
    {
        var result = new List<Candidate>();
        var distance = 0;
        foreach (var r in region?.Chain() ?? [])
        {
            result.AddRange(r.Declared(name).Select(e => new Candidate(e, distance)));
            if (r.IsPackage && Same(r.SimpleName, name) && _regions.ContainsKey(r.Id))
                result.Add(new Candidate(PackageEntity(r), distance));
            distance++;
        }

        if (includeUses && region is not null)
        {
            foreach (var r in region.Chain())
                foreach (var use in r.Uses)
                    foreach (var package in ResolveDotted(Components(use), r, includeUses: false, 0).Where(c => c.Entity.RegionId is not null))
                        result.AddRange(_regions[package.Entity.RegionId!].Declared(name).Select(e => new Candidate(e, UseDistance + package.Distance)));
        }

        foreach (var with in withs.Where(w => Same(Components(w)[0], name)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            result.Add(_libraryUnits.TryGetValue(GraphIds.NameKey(name), out var unit)
                ? new Candidate(unit, WithDistance)
                : new Candidate(new Entity(EntityKind.ExternalUnit, "unit:" + name, name, name), WithDistance));
        }
        return result;
    }

    /// <summary>Replaces renamings and instances by what they denote, resolved where they're declared (RM 8.5, 12.3).</summary>
    private List<Candidate> Expand(List<Candidate> candidates, int depth)
    {
        if (depth > MaxAliasDepth || candidates.All(c => c.Entity.Alias is null)) return candidates;
        var result = new List<Candidate>();
        foreach (var candidate in candidates)
        {
            var alias = candidate.Entity.Alias;
            if (alias is null)
            {
                result.Add(candidate);
                continue;
            }
            var targets = ResolveDotted(Components(alias.Target), candidate.Entity.AliasRegion, includeUses: true, depth + 1)
                .Where(t => t.Entity.Kind is not EntityKind.ExternalUnit)
                .Where(t => alias.Kind == AliasKind.Package ? t.Entity.Kind == EntityKind.Package : t.Entity.Kind == EntityKind.Subprogram)
                .ToList();
            if (targets.Count == 0)
            {
                // The denoted entity isn't in the input: say what it instantiates or renames.
                result.Add(candidate with { Entity = new Entity(EntityKind.Instance, "instance:" + alias.QName, alias.QName, alias.Name) { Target = alias.Target } });
                continue;
            }
            result.AddRange(targets.Select(t => new Candidate(t.Entity, candidate.Distance) { ViaInstance = alias.IsInstance || t.ViaInstance }));
        }
        return result;
    }

    private Region GetOrCreateRegion(string id, string simpleName, Dictionary<string, string> owners, bool isPackage)
    {
        if (_regions.TryGetValue(id, out var existing)) return existing;
        var ownerId = owners[id];
        var parent = owners.ContainsKey(ownerId) && ownerId != id
            ? GetOrCreateRegion(ownerId, OwnerSimpleName(ownerId), owners, ownerId.StartsWith("pkg:", StringComparison.Ordinal))
            : null;
        var region = new Region(id, simpleName, parent, isPackage);
        _regions[id] = region;
        return region;
    }

    private void DeclareInOwner(string ownerId, string name, Entity entity)
    {
        if (_regions.TryGetValue(ownerId, out var owner)) owner.Declare(name, entity);
    }

    private Entity PackageEntity(Region region) =>
        new(EntityKind.Package, region.Id, region.Id["pkg:".Length..], region.SimpleName) { RegionId = region.Id };

    private static string OwnerSimpleName(string ownerId)
    {
        var name = ownerId[(ownerId.IndexOf(':') + 1)..];
        var paren = name.IndexOf('(');
        return SimpleName(paren < 0 ? name : name[..paren]);
    }

    private static SubprogramPart Canonical(IEnumerable<SubprogramPart> parts) =>
        parts.OrderBy(p => p.IsCompletion).ThenBy(p => p.Node.File.Path, StringComparer.Ordinal).ThenBy(p => p.Node.Start.Byte).First();

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsPrefixOf(string name, string unit) =>
        Same(name, unit) || unit.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase);

    /// <summary>The components of a dotted name; a quoted operator symbol is one component.</summary>
    private static IReadOnlyList<string> Components(string name)
    {
        var result = new List<string>();
        var start = 0;
        var inQuotes = false;
        var compact = name.Replace(" ", "", StringComparison.Ordinal);
        for (var i = 0; i < compact.Length; i++)
        {
            if (compact[i] == '"') inQuotes = !inQuotes;
            else if (compact[i] == '.' && !inQuotes)
            {
                result.Add(compact[start..i]);
                start = i + 1;
            }
        }
        result.Add(compact[start..]);
        return result.Where(c => c.Length > 0).ToList();
    }

    private static string SimpleName(string qname) => Components(qname)[^1];
}
