using TS = TreeSitter;

namespace AdaAstgen.Parsing.TreeSitter;

/// <summary>
/// <see cref="IAdaParser"/> backed by tree-sitter-ada through the TreeSitter.DotNet binding.
/// The native tree is copied into <see cref="AdaSyntaxNode"/>s and released before returning, so
/// no binding object escapes this class.
/// </summary>
internal sealed class TreeSitterAdaParser : IAdaParser
{
    private const string ErrorKind = "ERROR";

    private readonly TS.Language _language;
    private readonly TS.Parser _parser;

    public TreeSitterAdaParser()
    {
        _language = new TS.Language(NativeAdaGrammar.Language);
        _parser = new TS.Parser(_language);
    }

    public int GrammarAbiVersion => (int)_language.AbiVersion;

    public ParseResult Parse(string source, string path)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(path);

        using var tree = _parser.Parse(source)
            ?? throw new InvalidOperationException($"tree-sitter returned no tree for '{path}'.");
        var root = CopyTree(tree.RootNode);
        return new ParseResult(path, root, CollectDiagnostics(root, path));
    }

    public void Dispose()
    {
        _parser.Dispose();
        _language.Dispose();
    }

    /// <summary>Copies the native tree with a cursor and an explicit stack (no recursion), so very deep trees are safe.</summary>
    private static AdaSyntaxNode CopyTree(TS.Node nativeRoot)
    {
        using var cursor = new TS.TreeCursor(nativeRoot);
        var root = CreateNode(cursor.CurrentNode, fieldName: null);
        var open = new Stack<(AdaSyntaxNode Node, List<AdaSyntaxNode> Children)>();
        open.Push((root, []));

        if (!cursor.GotoFirstChild())
        {
            CloseLeaf(root, cursor.CurrentNode);
            return root;
        }

        while (true)
        {
            var node = CreateNode(cursor.CurrentNode, cursor.CurrentFieldName);
            open.Peek().Children.Add(node);

            if (cursor.GotoFirstChild())
            {
                open.Push((node, []));
                continue;
            }

            CloseLeaf(node, cursor.CurrentNode);
            while (!cursor.GotoNextSibling())
            {
                cursor.GotoParent();
                var (finished, children) = open.Pop();
                finished.Children = children;
                if (open.Count == 0) return root;
            }
        }
    }

    private static AdaSyntaxNode CreateNode(TS.Node native, string? fieldName) => new()
    {
        Kind = native.Type,
        IsNamed = native.IsNamed,
        IsError = native.IsError,
        IsMissing = native.IsMissing,
        FieldName = string.IsNullOrEmpty(fieldName) ? null : fieldName,
        Start = ToPosition(native.StartPosition),
        End = ToPosition(native.EndPosition),
    };

    private static void CloseLeaf(AdaSyntaxNode node, TS.Node native) => node.Text = native.Text;

    private static SourcePosition ToPosition(TS.Point point) => new(point.Row + 1, point.Column + 1);

    private static IReadOnlyList<ParseDiagnostic> CollectDiagnostics(AdaSyntaxNode root, string path) =>
        root.Descendants()
            .Prepend(root)
            .Where(n => n.IsError || n.IsMissing)
            .Select(n => new ParseDiagnostic(
                n.IsError ? DiagnosticKind.Error : DiagnosticKind.Missing,
                path,
                n.Start,
                n.End,
                n.IsError ? ErrorKind : n.Kind))
            .ToList();
}
