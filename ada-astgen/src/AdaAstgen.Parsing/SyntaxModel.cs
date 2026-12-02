namespace AdaAstgen.Parsing;

/// <summary>A 1-based line and 1-based column. Columns count UTF-16 code units (chars of the .NET source string).</summary>
public readonly record struct SourcePosition(int Line, int Column)
{
    public override string ToString() => $"{Line}:{Column}";
}

/// <summary>
/// A parser-neutral syntax node. <see cref="Kind"/> is the grammar's node kind (e.g.
/// "subprogram_body"); <see cref="Text"/> is set only for leaves (tokens) to keep trees small.
/// </summary>
public sealed class AdaSyntaxNode
{
    public required string Kind { get; init; }
    public required bool IsNamed { get; init; }
    public required bool IsError { get; init; }
    public required bool IsMissing { get; init; }
    public string? FieldName { get; init; }
    public required SourcePosition Start { get; init; }
    public required SourcePosition End { get; init; }
    public string? Text { get; internal set; }
    public IReadOnlyList<AdaSyntaxNode> Children { get; internal set; } = [];

    /// <summary>All nodes below this one in pre-order, excluding this node. Iterative, so deep trees are safe.</summary>
    public IEnumerable<AdaSyntaxNode> Descendants()
    {
        var pending = new Stack<AdaSyntaxNode>();
        for (var i = Children.Count - 1; i >= 0; i--) pending.Push(Children[i]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            for (var i = node.Children.Count - 1; i >= 0; i--) pending.Push(node.Children[i]);
        }
    }

    public override string ToString() => $"{Kind}@{Start}";
}

public enum DiagnosticKind
{
    /// <summary>The parser could not fit a span of tokens into the grammar (tree-sitter ERROR node).</summary>
    Error,

    /// <summary>The parser inserted a token that is absent from the source (tree-sitter MISSING node).</summary>
    Missing,
}

/// <summary>A syntax problem found while parsing; recorded with file and position, never thrown.</summary>
public sealed record ParseDiagnostic(DiagnosticKind Kind, string File, SourcePosition Start, SourcePosition End, string NodeKind)
{
    public override string ToString() => $"{File}:{Start}: {Kind} ({NodeKind})";
}

public sealed record ParseResult(string Path, AdaSyntaxNode Root, IReadOnlyList<ParseDiagnostic> Diagnostics);
