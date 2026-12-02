namespace AdaGraph.Model;

/// <summary>
/// Every id and name format of graph-v1 (docs/schema/graph-v1.md, "Names and ids"), in one place.
/// Ids come from qualified names, never positions, so they stay stable when code moves within a file.
/// </summary>
public static partial class GraphIds
{
    public static string File(string path) => "file:" + path;

    public static string Package(string qname) => "pkg:" + qname;

    public static string Subprogram(string fullName) => "sub:" + fullName;

    public static string Parameter(string subprogramFullName, string name) => $"param:{subprogramFullName}#{name}";

    public static string Variable(string qname) => "var:" + qname;

    public static string TypeDecl(string qname) => "type:" + qname;

    /// <summary>
    /// <c>&lt;qname&gt;(&lt;parameter subtypes as written, ';'-separated&gt;)</c>, the same as ada2cpg's
    /// METHOD.FULL_NAME, so the two frontends name subprograms alike. One entry per parameter name.
    /// </summary>
    public static string SubprogramFullName(string qname, IEnumerable<string> parameterSubtypes) =>
        $"{qname}({string.Join(';', parameterSubtypes)})";

    /// <summary>
    /// The key a subprogram's declarations and body are merged by: the qualified name and the parameter subtypes with
    /// every expanded-name prefix dropped (<c>Crypto.ReturnValueT</c> and <c>ReturnValueT</c> match), compared
    /// case-insensitively. A body must conform to its declaration (RM 6.3.1), so this joins what the source writes in
    /// two ways; it can only conflate true overloads whose subtypes differ by package alone.
    /// </summary>
    public static string SubprogramMergeKey(string qname, IEnumerable<string> parameterSubtypes) =>
        NameKey(SubprogramFullName(qname, parameterSubtypes.Select(t => ExpandedNamePrefix().Replace(t, ""))));

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(?:[A-Za-z_][A-Za-z0-9_]*\s*\.\s*)+(?=[A-Za-z_])")]
    private static partial System.Text.RegularExpressions.Regex ExpandedNamePrefix();

    /// <summary>A source position as diagnostics and CALLS edges report it: <c>path:line:col</c>, 1-based.</summary>
    public static string Site(string path, int line, int col) => $"{path}:{line}:{col}";

    /// <summary>
    /// The key two Ada names are compared by. Identifiers are case-insensitive (RM 2.3), so keys are the
    /// invariant upper-case form; the node itself keeps the declaration's spelling.
    /// </summary>
    public static string NameKey(string name) => name.ToUpperInvariant();
}
