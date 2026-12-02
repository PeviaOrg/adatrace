using AdaGraph.Ada;
using AdaGraph.Input;
using AdaGraph.Model;

namespace AdaGraph.Build;

/// <summary>
/// Walks one file's tree and collects its packages, subprograms and package-level state, each with its
/// qualified name and owner. Merging specs with bodies across files happens later, in <see cref="StructureBuilder"/>.
/// Constructs ada-graph doesn't map (types, renamings, instantiations, tasks, statements) are skipped here;
/// ada2cpg's coverage report already counts them.
/// </summary>
public sealed class DeclarationCollector
{
    private const string UnknownType = "ANY"; // ada2cpg's Defines.Any, for a parameter whose subtype the parser lost

    private readonly AstFile _file;
    private readonly DocComments _docs;
    private readonly Declarations _into;

    private DeclarationCollector(AstFile file, Declarations into)
    {
        _file = file;
        _docs = new DocComments(file);
        _into = into;
    }

    public static void Collect(AstFile file, Declarations into) => new DeclarationCollector(file, into).CollectUnits();

    /// <summary>
    /// A compilation (RM 10.1.1) is a sequence of compilation units. tree-sitter-ada puts each context clause in its
    /// own compilation_unit, so a library unit's documentation is the comment block above its context clauses.
    /// </summary>
    private void CollectUnits()
    {
        int? contextStart = null;
        var withs = new List<string>();
        var uses = new List<string>();
        foreach (var unit in _file.Root.Children.Where(c => c.Kind == AdaKinds.CompilationUnit))
        {
            var item = unit.Children.FirstOrDefault(c => c.Named && c.Kind != AdaKinds.Comment);
            if (item is null) continue;
            if (item.Kind is AdaKinds.WithClause or AdaKinds.UseClause)
            {
                contextStart ??= unit.Start.Line;
                (item.Kind == AdaKinds.WithClause ? withs : uses).AddRange(ClauseNames(item));
                continue;
            }

            var docLine = contextStart;
            var context = new UnitContext(withs.ToList(), uses.ToList());
            contextStart = null;
            withs.Clear();
            uses.Clear();
            if (item.Kind == AdaKinds.Subunit)
            {
                // `separate (Parent) <proper body>` (RM 10.1.3): the body is declared in Parent's scope.
                var parentName = item.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.ParentUnitName);
                var scope = parentName is null ? "" : AstText.DottedName(parentName);
                foreach (var body in item.Children.Where(c => c.Named && c.Field != AdaKinds.Fields.ParentUnitName))
                    Declare(body, scope, new OwnerByName(scope, _file.Path), isLibraryUnit: false, docLine, context);
            }
            else
            {
                Declare(item, "", null, isLibraryUnit: true, docLine, context);
            }
        }
    }

    /// <summary>
    /// One declaration in a declarative region (RM 3.11), in <paramref name="scope"/> (empty at library level).
    /// <paramref name="context"/> is the compilation unit's context clauses, for a library unit or subunit.
    /// </summary>
    private void Declare(AstNode node, string scope, Owner? owner, bool isLibraryUnit, int? docLine = null, UnitContext? context = null)
    {
        context ??= UnitContext.None;
        switch (node.Kind)
        {
            case AdaKinds.PackageDeclaration:
            case AdaKinds.PackageBody:
                DeclarePackage(node, scope, owner, isLibraryUnit, isGeneric: false, docLine, context);
                break;
            case AdaKinds.GenericPackageDeclaration:
                // A generic package is a package (RM 12.1); its generic formal part isn't mapped.
                foreach (var package in node.Children.Where(c => c.Kind == AdaKinds.PackageDeclaration))
                {
                    DeclarePackage(package, scope, owner, isLibraryUnit, isGeneric: true, docLine ?? node.Start.Line, context);
                    var packageName = package.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
                    if (packageName is not null)
                    {
                        var qname = Qualify(scope, AstText.DottedName(packageName));
                        DeclareFormals(node, qname, new OwnerPackage(qname));
                    }
                }
                break;
            case AdaKinds.SubprogramBody or AdaKinds.SubprogramDeclaration or AdaKinds.GenericSubprogramDeclaration
                or AdaKinds.ExpressionFunctionDeclaration or AdaKinds.NullProcedureDeclaration:
                DeclareSubprogram(node, node, scope, owner, isLibraryUnit, docLine, context);
                break;
            case AdaKinds.BodyStub:
                // `procedure P is separate;` declares P like a spec; the body is a subunit (RM 10.1.3).
                foreach (var stub in node.Children.Where(c => c.Kind == AdaKinds.SubprogramBodyStub))
                    DeclareSubprogram(stub, node, scope, owner, isLibraryUnit, docLine, context);
                break;
            case AdaKinds.ObjectDeclaration when node.Children.Any(c => c.Kind is AdaKinds.SingleTaskDeclaration or AdaKinds.SingleProtectedDeclaration):
                // `task T is ...` and `protected P is ...` parse as an object declaration around the unit.
                foreach (var unit in node.Children.Where(c => c.Kind is AdaKinds.SingleTaskDeclaration or AdaKinds.SingleProtectedDeclaration))
                    Declare(unit, scope, owner, isLibraryUnit);
                break;
            case AdaKinds.ObjectDeclaration or AdaKinds.NumberDeclaration when owner is OwnerPackage package:
                DeclareVariables(node, package.QName);
                break;
            case AdaKinds.ObjectDeclaration or AdaKinds.NumberDeclaration when owner is OwnerSubprogram subprogram:
                foreach (var name in DeclaredNames(node))
                    _into.Locals.Add(new LocalPart(Qualify(scope, AstText.Of(name)), AstText.Of(name), subprogram.Part));
                break;
            case AdaKinds.FullTypeDeclaration or AdaKinds.SubtypeDeclaration or AdaKinds.PrivateTypeDeclaration
                or AdaKinds.IncompleteTypeDeclaration or AdaKinds.PrivateExtensionDeclaration when owner is not null:
                var typeName = node.Children.FirstOrDefault(c => c.Kind == AdaKinds.Identifier && c.Field is null);
                if (typeName is not null)
                    _into.Types.Add(new TypePart(Qualify(scope, AstText.Of(typeName)), AstText.Of(typeName), owner));
                break;
            case AdaKinds.SingleTaskDeclaration or AdaKinds.TaskTypeDeclaration or AdaKinds.SingleProtectedDeclaration
                or AdaKinds.ProtectedTypeDeclaration when owner is not null:
                var unitName = node.Children.FirstOrDefault(c => c.Kind == AdaKinds.Identifier);
                if (unitName is not null)
                    _into.ConcurrentUnits.Add(new ConcurrentUnitPart(Qualify(scope, AstText.Of(unitName)), AstText.Of(unitName), owner));
                break;
            case AdaKinds.UseClause:
                _into.UseClauses.AddRange(ClauseNames(node).Select(name => new UseClausePart(name, node)));
                break;
            case AdaKinds.PackageRenamingDeclaration or AdaKinds.SubprogramRenamingDeclaration or AdaKinds.GenericInstantiation
                when owner is not null:
                DeclareAlias(node, scope, owner);
                break;
        }
    }

    /// <summary>
    /// Renaming (RM 8.5: <c>package D renames Door;</c>, <c>procedure Shut renames Door.Close;</c>) or instantiation
    /// (RM 12.3: <c>package Int_IO is new Integer_IO (Integer);</c>) -> an alias for the target name.
    /// </summary>
    private void DeclareAlias(AstNode node, string scope, Owner owner)
    {
        AstNode? name, target;
        AliasKind kind;
        switch (node.Kind)
        {
            case AdaKinds.PackageRenamingDeclaration:
                name = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
                target = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.PackageName);
                kind = AliasKind.Package;
                break;
            case AdaKinds.SubprogramRenamingDeclaration:
                var spec = node.Children.FirstOrDefault(c => c.Kind is AdaKinds.ProcedureSpecification or AdaKinds.FunctionSpecification);
                name = spec?.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
                target = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.CallableEntityName);
                kind = AliasKind.Subprogram;
                break;
            default: // generic_instantiation
                name = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
                target = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.GenericName);
                // `G (Actuals)` parses as a function call; the generic is its name.
                if (target?.Kind == AdaKinds.FunctionCall) target = target.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
                kind = node.Children.Any(c => c.Kind == AdaKinds.PackageToken) ? AliasKind.Package : AliasKind.Subprogram;
                break;
        }
        if (name is null || target is null) return;
        var simple = AstText.DottedName(name);
        _into.Aliases.Add(new AliasPart(Qualify(scope, simple), simple, AstText.DottedName(target), kind,
            node.Kind == AdaKinds.GenericInstantiation, owner, node));
    }

    /// <summary>The unit or package names of a with or use clause; a <c>use type</c> clause names no package (RM 8.4).</summary>
    private static IEnumerable<string> ClauseNames(AstNode clause) =>
        clause.Children.Any(c => c.Field == AdaKinds.Fields.IsType)
            ? []
            : clause.Children.Where(c => c.Named && c.Kind != AdaKinds.Comment && c.Field is null).Select(AstText.DottedName);

    /// <summary>Package spec or body (RM 7.1, 7.2): name, aspects, documentation, then every declaration in its region.</summary>
    private void DeclarePackage(AstNode node, string scope, Owner? owner, bool isLibraryUnit, bool isGeneric, int? docLine, UnitContext context)
    {
        var nameNode = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
        if (nameNode is null) return; // only in erroneous code
        var name = AstText.DottedName(nameNode);
        var qname = Qualify(scope, name);
        var aspects = Aspects.Of(node);

        _into.Packages.Add(new PackagePart(
            qname,
            node,
            IsBody: node.Kind == AdaKinds.PackageBody,
            isGeneric,
            isLibraryUnit,
            owner ?? LibraryOwner(name),
            SparkModeOf(aspects),
            DocFor(node, docLine),
            context));

        foreach (var state in Aspects.AbstractStateNames(node))
            _into.Variables.Add(new VariablePart(Qualify(qname, AstText.Of(state)), GraphValues.VariableAbstractState, null, state, qname));

        var inner = new OwnerPackage(qname);
        foreach (var child in RegionChildren(node))
        {
            if (child.Kind == AdaKinds.NonEmptyDeclarativePart)
                foreach (var declaration in child.Children) Declare(declaration, qname, inner, isLibraryUnit: false);
            else
                Declare(child, qname, inner, isLibraryUnit: false);
        }
    }

    /// <summary>
    /// Subprogram (RM 6.1, 6.3). <paramref name="node"/> holds the specification; <paramref name="declaration"/> is
    /// where its documentation sits (the same node, except for a body stub). Full name as ada2cpg:
    /// <c>&lt;qname&gt;(&lt;parameter subtypes&gt;)</c>.
    /// </summary>
    private void DeclareSubprogram(AstNode node, AstNode declaration, string scope, Owner? owner, bool isLibraryUnit, int? docLine,
        UnitContext context)
    {
        var spec = node.Children.FirstOrDefault(c => c.Kind is AdaKinds.ProcedureSpecification or AdaKinds.FunctionSpecification);
        var nameNode = spec?.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
        if (spec is null || nameNode is null) return; // only in erroneous code

        var unitName = AstText.DottedName(nameNode);
        var qname = Qualify(scope, unitName);
        var parameters = Parameters(spec);
        var aspects = Aspects.Of(node)
            .Where(a => a.Value is not null || Aspects.Is(a.Key, AspectNames.SparkMode))
            .ToDictionary(a => a.Key, a => a.Value ?? AspectNames.SparkModeDefault, StringComparer.OrdinalIgnoreCase);

        var part = new SubprogramPart(
            qname,
            SimpleName(unitName),
            GraphIds.SubprogramFullName(qname, parameters.Select(p => p.Type)),
            spec.Kind == AdaKinds.FunctionSpecification,
            node,
            IsCompletion: node.Kind is AdaKinds.SubprogramBody or AdaKinds.ExpressionFunctionDeclaration or AdaKinds.NullProcedureDeclaration,
            isLibraryUnit,
            owner ?? LibraryOwner(unitName),
            parameters,
            ResultType(spec),
            aspects,
            DocFor(declaration, docLine),
            context);
        _into.Subprograms.Add(part);
        if (node.Kind == AdaKinds.GenericSubprogramDeclaration) DeclareFormals(node, Qualify(scope, unitName), new OwnerSubprogram(part));

        var innerScope = Qualify(scope, unitName);
        var inner = new OwnerSubprogram(part);
        foreach (var region in node.Children.Where(c => c.Kind == AdaKinds.NonEmptyDeclarativePart))
            foreach (var declarationInBody in region.Children) Declare(declarationInBody, innerScope, inner, isLibraryUnit: false);
        DeclareBlockLocals(node, innerScope, inner);
    }

    /// <summary>The formals of a generic declaration (RM 12.1): subprograms, objects and types, visible in the generic.</summary>
    private void DeclareFormals(AstNode generic, string scope, Owner owner)
    {
        foreach (var formalPart in generic.Children.Where(c => c.Kind == AdaKinds.GenericFormalPart))
        foreach (var formal in formalPart.Children)
        {
            switch (formal.Kind)
            {
                case AdaKinds.FormalSubprogramDeclaration:
                    var spec = formal.Descendants().FirstOrDefault(c => c.Kind is AdaKinds.ProcedureSpecification or AdaKinds.FunctionSpecification);
                    var name = spec?.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.Name);
                    if (name is not null) AddFormal(AstText.DottedName(name), FormalKind.Subprogram);
                    break;
                case AdaKinds.FormalObjectDeclaration:
                    foreach (var objectName in formal.Children.Where(c => c.Kind == AdaKinds.Identifier && c.Field == AdaKinds.Fields.Name))
                        AddFormal(AstText.Of(objectName), FormalKind.Object);
                    break;
                case AdaKinds.FormalCompleteTypeDeclaration or AdaKinds.FormalIncompleteTypeDeclaration:
                    var typeName = formal.Children.FirstOrDefault(c => c.Kind == AdaKinds.Identifier);
                    if (typeName is not null) AddFormal(AstText.Of(typeName), FormalKind.Type);
                    break;
            }
        }

        void AddFormal(string name, FormalKind kind) => _into.Formals.Add(new FormalPart(Qualify(scope, name), name, kind, owner));
    }

    /// <summary>
    /// Declarations in <c>declare</c> blocks (RM 5.6) of a subprogram body. They belong to the block, but are counted as
    /// the subprogram's: they only matter for hiding outer names, and a block can't be named from outside.
    /// </summary>
    private void DeclareBlockLocals(AstNode subprogram, string scope, OwnerSubprogram owner)
    {
        var pending = new Stack<AstNode>(subprogram.Children.Where(c => c.Kind == AdaKinds.HandledSequenceOfStatements));
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in node.Children)
            {
                if (child.Kind == AdaKinds.NonEmptyDeclarativePart && node.Kind == AdaKinds.BlockStatement)
                    foreach (var declaration in child.Children) Declare(declaration, scope, owner, isLibraryUnit: false);
                else
                    pending.Push(child);
            }
        }
    }

    /// <summary>
    /// Parameters (RM 6.1), one per name, exactly as ada2cpg reads them: mode as written (<c>in</c> when omitted,
    /// also for access parameters), subtype as written up to a default or aspect.
    /// </summary>
    private static List<ParameterInfo> Parameters(AstNode spec)
    {
        var result = new List<ParameterInfo>();
        var formalPart = spec.Children.FirstOrDefault(c => c.Kind == AdaKinds.FormalPart);
        if (formalPart is null) return result;

        foreach (var declaration in formalPart.Children.Where(c => c.Kind == AdaKinds.ParameterSpecification))
        {
            var children = declaration.Children.ToList();
            var colon = children.FindIndex(c => c.Kind == AdaKinds.ColonToken);
            var names = (colon < 0 ? children : children[..colon]).Where(c => c.Kind == AdaKinds.Identifier);
            var afterColon = colon < 0 ? [] : children[(colon + 1)..].Where(c => c.Kind != AdaKinds.Comment).ToList();

            var modeNode = afterColon.FirstOrDefault(c => c.Kind == AdaKinds.NonEmptyMode);
            var mode = modeNode is null ? GraphValues.ModeIn : AstText.Of(modeNode);
            var typeNodes = afterColon
                .Where(c => c != modeNode && c.Kind != AdaKinds.AliasedToken)
                .TakeWhile(c => c.Kind != AdaKinds.AssignToken && c.Kind != AdaKinds.AspectSpecification)
                .ToList();
            var subtype = typeNodes.Count == 0 ? UnknownType : AstText.Between(typeNodes[0], typeNodes[^1]);

            var hasDefault = afterColon.Any(c => c.Kind == AdaKinds.AssignToken);
            result.AddRange(names.Select(n => new ParameterInfo(AstText.Of(n), mode, subtype, hasDefault)));
        }
        return result;
    }

    /// <summary>A function's result subtype as written (<c>Natural</c>, <c>not null access T</c>); null for a procedure.</summary>
    private static string? ResultType(AstNode spec)
    {
        var profile = spec.Children.FirstOrDefault(c => c.Kind == AdaKinds.ResultProfile);
        if (profile is null) return null;
        var type = profile.Children.SkipWhile(c => c.Kind != AdaKinds.ReturnToken).Skip(1).Where(c => c.Kind != AdaKinds.Comment).ToList();
        return type.Count == 0 ? UnknownType : AstText.Between(type[0], type[^1]);
    }

    /// <summary>Objects (RM 3.3.1) and named numbers (RM 3.3.2) of a package: one variable per name.</summary>
    private void DeclareVariables(AstNode node, string packageQName)
    {
        var isConstant = node.Kind == AdaKinds.NumberDeclaration || node.Children.Any(c => c.Kind == AdaKinds.ConstantToken);
        var kind = isConstant ? GraphValues.VariableConstant : GraphValues.VariableObject;
        var subtypeMark = node.Children.FirstOrDefault(c => c.Field == AdaKinds.Fields.SubtypeMark);
        var type = subtypeMark is null ? null : AstText.Of(subtypeMark);

        foreach (var name in DeclaredNames(node))
            _into.Variables.Add(new VariablePart(Qualify(packageQName, AstText.Of(name)), kind, type, name, packageQName));
    }

    /// <summary>The names an object or number declaration declares (<c>A, B : T</c> declares two).</summary>
    private static IEnumerable<AstNode> DeclaredNames(AstNode node) =>
        node.Kind == AdaKinds.NumberDeclaration
            ? node.Children.TakeWhile(c => c.Kind != AdaKinds.ColonToken).Where(c => c.Kind == AdaKinds.Identifier)
            : node.Children.Where(c => c.Kind == AdaKinds.Identifier && c.Field == AdaKinds.Fields.Name);

    private DocBlock? DocFor(AstNode declaration, int? contextStartLine) =>
        _docs.Above(declaration.Start.Line) ?? (contextStartLine is { } line ? _docs.Above(line) : null);

    /// <summary>A library unit's owner: its parent unit for a child (<c>Tokeneer.Door</c>), else its file.</summary>
    private Owner LibraryOwner(string dottedName)
    {
        var lastDot = LastDotOutsideQuotes(dottedName);
        return lastDot < 0 ? new OwnerFile(_file.Path) : new OwnerByName(dottedName[..lastDot], _file.Path);
    }

    private static string? SparkModeOf(Dictionary<string, string?> aspects) =>
        aspects.TryGetValue(AspectNames.SparkMode, out var mode) ? mode ?? AspectNames.SparkModeDefault : null;

    /// <summary>The children making up a package's region: everything except names, keywords and comments.</summary>
    private static IEnumerable<AstNode> RegionChildren(AstNode node) =>
        node.Children.Where(c => c.Named && c.Kind != AdaKinds.Comment && c.Field is not (AdaKinds.Fields.Name or AdaKinds.Fields.EndName));

    private static string Qualify(string scope, string name) => scope.Length == 0 ? name : $"{scope}.{name}";

    /// <summary>The last component of a dotted name; an operator symbol (<c>"+"</c>) is one component.</summary>
    private static string SimpleName(string dottedName)
    {
        var lastDot = LastDotOutsideQuotes(dottedName);
        return lastDot < 0 ? dottedName : dottedName[(lastDot + 1)..];
    }

    private static int LastDotOutsideQuotes(string name)
    {
        var inQuotes = false;
        var last = -1;
        for (var i = 0; i < name.Length; i++)
        {
            if (name[i] == '"') inQuotes = !inQuotes;
            else if (name[i] == '.' && !inQuotes) last = i;
        }
        return last;
    }
}
