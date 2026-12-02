namespace AdaGraph.Input;

/// <summary>A position in a source file, as ada-astgen writes it (docs/schema/ast-v1.md, "Positions").</summary>
public readonly record struct AstPosition(int Line, int Col, int Byte);

/// <summary>One tree-sitter node from an AST file. The tree is built once and not changed afterwards.</summary>
public sealed class AstNode
{
    private readonly List<AstNode> _children = [];

    internal AstNode(AstFile file, AstNode? parent, string id, string kind, bool named, string? field,
        AstPosition start, AstPosition end, string? text, bool isError, bool isMissing)
    {
        File = file;
        Parent = parent;
        Id = id;
        Kind = kind;
        Named = named;
        Field = field;
        Start = start;
        End = end;
        Text = text;
        IsError = isError;
        IsMissing = isMissing;
    }

    public AstFile File { get; }
    public AstNode? Parent { get; }
    public string Id { get; }
    public string Kind { get; }
    public bool Named { get; }
    public string? Field { get; }
    public AstPosition Start { get; }
    public AstPosition End { get; }

    /// <summary>Source text; leaves only (ada-astgen writes no text on inner nodes).</summary>
    public string? Text { get; }

    public bool IsError { get; }
    public bool IsMissing { get; }
    public IReadOnlyList<AstNode> Children => _children;
    public bool IsLeaf => _children.Count == 0;

    internal void AddChild(AstNode child) => _children.Add(child);

    /// <summary>All nodes below this one in pre-order, without recursion (trees can be thousands deep).</summary>
    public IEnumerable<AstNode> Descendants()
    {
        var pending = new Stack<AstNode>();
        for (var i = _children.Count - 1; i >= 0; i--) pending.Push(_children[i]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            for (var i = node._children.Count - 1; i >= 0; i--) pending.Push(node._children[i]);
        }
    }

    public override string ToString() => Id;
}

/// <summary>One parsed source file: its header fields and its tree.</summary>
public sealed class AstFile
{
    internal AstFile(string path, string encoding, string sha256, int lineCount, int nodeCount, int errorCount, int missingCount)
    {
        Path = path;
        Encoding = encoding;
        Sha256 = sha256;
        LineCount = lineCount;
        NodeCount = nodeCount;
        ErrorCount = errorCount;
        MissingCount = missingCount;
    }

    /// <summary>Relative to ada-astgen's input root, '/'-separated.</summary>
    public string Path { get; }
    public string Encoding { get; }
    public string Sha256 { get; }
    public int LineCount { get; }
    public int NodeCount { get; }
    public int ErrorCount { get; }
    public int MissingCount { get; }

    public AstNode Root { get; internal set; } = null!;

    public override string ToString() => Path;
}

/// <summary>An entry of manifest.json's file list.</summary>
public sealed record ManifestEntry(string Path, string Ast, string Sha256, int NodeCount);

/// <summary>manifest.json: which tool and grammar produced the run, and which files it contains.</summary>
public sealed record AstManifest(string ToolVersion, string GrammarCommit, IReadOnlyList<ManifestEntry> Files);

/// <summary>A whole ada-astgen output directory, read and checked.</summary>
public sealed record AstRun(AstManifest Manifest, IReadOnlyList<AstFile> Files);

/// <summary>ada-astgen's output is missing, has an unknown schema version, or doesn't match the contract.</summary>
public sealed class AstFormatException(string message) : Exception(message);
