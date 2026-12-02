namespace AdaGraph.Ada;

/// <summary>
/// tree-sitter-ada node kinds, field names and tokens that ada-graph reads
/// (ada-astgen/native/tree-sitter-ada/node-types.json). Same names as ada2cpg's AdaNodeKinds.
/// </summary>
public static class AdaKinds
{
    // Compilation structure
    public const string Compilation = "compilation";
    public const string CompilationUnit = "compilation_unit";
    public const string Subunit = "subunit";
    public const string WithClause = "with_clause";
    public const string UseClause = "use_clause";
    public const string Comment = "comment";

    // Packages
    public const string PackageDeclaration = "package_declaration";
    public const string PackageBody = "package_body";
    public const string GenericPackageDeclaration = "generic_package_declaration";

    // Subprograms
    public const string SubprogramDeclaration = "subprogram_declaration";
    public const string SubprogramBody = "subprogram_body";
    public const string SubprogramBodyStub = "subprogram_body_stub";
    public const string BodyStub = "body_stub";
    public const string ExpressionFunctionDeclaration = "expression_function_declaration";
    public const string NullProcedureDeclaration = "null_procedure_declaration";
    public const string GenericSubprogramDeclaration = "generic_subprogram_declaration";
    public const string ProcedureSpecification = "procedure_specification";
    public const string FunctionSpecification = "function_specification";

    // Parameters and results
    public const string FormalPart = "formal_part";
    public const string ParameterSpecification = "parameter_specification";
    public const string NonEmptyMode = "non_empty_mode";
    public const string ResultProfile = "result_profile";
    public const string Identifier = "identifier";

    // Declarative regions
    public const string NonEmptyDeclarativePart = "non_empty_declarative_part";
    public const string ObjectDeclaration = "object_declaration";
    public const string NumberDeclaration = "number_declaration";

    // Types (RM 3.2.1, 3.2.2, 7.3): recorded for name resolution only, so `T (X)` is known as a conversion
    public const string FullTypeDeclaration = "full_type_declaration";
    public const string SubtypeDeclaration = "subtype_declaration";
    public const string PrivateTypeDeclaration = "private_type_declaration";
    public const string IncompleteTypeDeclaration = "incomplete_type_declaration";
    public const string PrivateExtensionDeclaration = "private_extension_declaration";

    // Statements and expressions (RM 5, 6.4)
    public const string HandledSequenceOfStatements = "handled_sequence_of_statements";
    public const string BlockStatement = "block_statement";
    public const string ProcedureCallStatement = "procedure_call_statement";
    public const string AssignmentStatement = "assignment_statement";
    public const string ActualParameterPart = "actual_parameter_part";
    public const string ParameterAssociation = "parameter_association";
    public const string ComponentChoiceList = "component_choice_list";
    public const string Term = "term";
    public const string Expression = "expression";
    public const string FactorPrefix = "factor_"; // factor_not, factor_abs, factor_power
    public const string SelectedComponent = "selected_component";
    public const string Tick = "tick";
    public const string AttributeDesignator = "attribute_designator";
    public const string Pragma = "pragma_g";

    // Tasks and protected units (RM 9): not mapped, but their names must be known
    public const string SingleTaskDeclaration = "single_task_declaration";
    public const string TaskTypeDeclaration = "task_type_declaration";
    public const string SingleProtectedDeclaration = "single_protected_declaration";
    public const string ProtectedTypeDeclaration = "protected_type_declaration";

    // Generic formals (RM 12.4 - 12.6)
    public const string GenericFormalPart = "generic_formal_part";
    public const string FormalSubprogramDeclaration = "formal_subprogram_declaration";
    public const string FormalObjectDeclaration = "formal_object_declaration";
    public const string FormalCompleteTypeDeclaration = "formal_complete_type_declaration";
    public const string FormalIncompleteTypeDeclaration = "formal_incomplete_type_declaration";

    // Renamings and instantiations (RM 8.5, 12.3)
    public const string PackageRenamingDeclaration = "package_renaming_declaration";
    public const string SubprogramRenamingDeclaration = "subprogram_renaming_declaration";
    public const string GenericInstantiation = "generic_instantiation";
    public const string FunctionCall = "function_call";

    // Aspects (RM 13.1.1)
    public const string AspectSpecification = "aspect_specification";
    public const string AspectMarkList = "aspect_mark_list";
    public const string AspectAssociation = "aspect_association";
    public const string RecordComponentAssociationList = "record_component_association_list";

    // Anonymous tokens
    public const string ArrowToken = "=>";
    public const string AssignToken = ":=";
    public const string ColonToken = ":";
    public const string ReturnToken = "return";
    public const string AliasedToken = "aliased";
    public const string ConstantToken = "constant";
    public const string PackageToken = "package";

    /// <summary>Field names (tree-sitter <c>field</c>).</summary>
    public static class Fields
    {
        public const string Name = "name";
        public const string EndName = "endname";
        public const string ParentUnitName = "parent_unit_name";
        public const string SubtypeMark = "subtype_mark";
        public const string PackageName = "package_name";
        public const string CallableEntityName = "callable_entity_name";
        public const string GenericName = "generic_name";
        public const string IsType = "is_type";
        public const string VariableName = "variable_name";
        public const string Prefix = "prefix";
    }
}

/// <summary>Aspect marks (RM 13.1.1) ada-graph records, compared case-insensitively.</summary>
public static class AspectNames
{
    public const string Pre = "Pre";
    public const string Post = "Post";
    public const string Global = "Global";
    public const string Depends = "Depends";
    public const string RefinedGlobal = "Refined_Global";
    public const string RefinedDepends = "Refined_Depends";
    public const string SparkMode = "SPARK_Mode";
    public const string AbstractState = "Abstract_State";
    public const string RefinedState = "Refined_State";

    /// <summary>The value of a boolean aspect written without one (<c>with SPARK_Mode</c>).</summary>
    public const string SparkModeDefault = "On";
}

/// <summary>
/// Types and subtypes of package Standard (RM A.1). They're never in the input, so <c>Integer (X)</c> would look like
/// a call to an unknown subprogram; these names are recognised as conversions instead.
/// </summary>
public static class StandardNames
{
    public static IReadOnlySet<string> Types { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Boolean", "Integer", "Natural", "Positive", "Float", "Long_Float", "Long_Long_Float", "Short_Float",
        "Long_Integer", "Long_Long_Integer", "Short_Integer", "Short_Short_Integer", "Character", "Wide_Character",
        "Wide_Wide_Character", "String", "Wide_String", "Wide_Wide_String", "Duration",
    };
}
