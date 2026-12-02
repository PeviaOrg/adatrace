namespace AdaAstgen.Parsing;

/// <summary>
/// Versions of the parser stack, recorded in every ada-astgen manifest. Pinned in docs/TOOLCHAIN.md;
/// change them together with the package or the vendored grammar. A test checks the binding version
/// against the loaded TreeSitter assembly.
/// </summary>
public static class ParserVersions
{
    /// <summary>tree-sitter core library bundled with TreeSitter.DotNet.</summary>
    public const string TreeSitter = "0.26.3";

    /// <summary>The TreeSitter.DotNet NuGet package (Directory.Packages.props).</summary>
    public const string TreeSitterDotNet = "1.3.0";

    public const string Grammar = "tree-sitter-ada";

    /// <summary>Upstream commit of the vendored grammar (ada-astgen/native/tree-sitter-ada/SOURCE.md).</summary>
    public const string GrammarCommit = "b1d2035a83c43c0c66bf249ef8188ddfd12b9ca0";
}
