using AdaAstgen.Parsing;

namespace AdaAstgen;

/// <summary>Counts for one file, as written to its AST file and to the manifest.</summary>
public sealed record FileSummary(
    string Path,
    string AstPath,
    string Sha256,
    int LineCount,
    int NodeCount,
    int ErrorCount,
    int MissingCount,
    IReadOnlyList<ParseDiagnostic> Diagnostics)
{
    public bool HasErrors => ErrorCount + MissingCount > 0;
}

/// <summary>
/// Writes one AST file (docs/schema/ast-v1.md): a header, then the syntax tree with one node per line.
/// The tree is walked with an explicit stack, so nesting depth is limited only by memory.
/// </summary>
internal static class AstFileWriter
{
    public const int SchemaVersion = 1;

    /// <summary>Indentation is cosmetic; capping it keeps deeply nested files from growing quadratically.</summary>
    private const int MaxIndentLevels = 32;

    public static FileSummary Write(ParseResult parse, SourceText source, string relativePath, Stream output)
    {
        var (nodeCount, errorCount, missingCount) = Count(parse.Root);
        var summary = new FileSummary(relativePath, relativePath + ".json", source.Sha256, source.LineCount,
            nodeCount, errorCount, missingCount, parse.Diagnostics);

        var json = new JsonOutput(output);
        json.Raw("{\n")
            .Raw("  \"schemaVersion\": ").Number(SchemaVersion).Raw(",\n")
            .Raw("  \"path\": ").String(relativePath).Raw(",\n")
            .Raw("  \"encoding\": ").String(source.EncodingName).Raw(",\n")
            .Raw("  \"sha256\": ").String(source.Sha256).Raw(",\n")
            .Raw("  \"lineCount\": ").Number(source.LineCount).Raw(",\n")
            .Raw("  \"nodeCount\": ").Number(nodeCount).Raw(",\n")
            .Raw("  \"errorCount\": ").Number(errorCount).Raw(",\n")
            .Raw("  \"missingCount\": ").Number(missingCount).Raw(",\n")
            .Raw("  \"root\":\n");
        WriteTree(parse.Root, source, relativePath, json);
        json.Raw("}\n").Flush();
        return summary;
    }

    private static (int Nodes, int Errors, int Missing) Count(AdaSyntaxNode root)
    {
        int nodes = 0, errors = 0, missing = 0;
        foreach (var node in root.Descendants().Prepend(root))
        {
            nodes++;
            if (node.IsMissing) missing++;
            else if (node.IsError) errors++;
        }
        return (nodes, errors, missing);
    }

    private sealed class Frame(AdaSyntaxNode node, int depth, bool isLast)
    {
        public AdaSyntaxNode Node { get; } = node;
        public int Depth { get; } = depth;
        public bool IsLast { get; } = isLast;
        public int NextChild { get; set; }
    }

    private static void WriteTree(AdaSyntaxNode root, SourceText source, string path, JsonOutput json)
    {
        var ids = new NodeIds(path);
        var open = new Stack<Frame>();

        void Open(AdaSyntaxNode node, int depth, bool isLast)
        {
            WriteNodeHeader(node, depth, source, ids, json);
            if (node.Children.Count == 0)
            {
                json.Raw("\"children\":[]}").Raw(isLast ? "\n" : ",\n").Flush();
            }
            else
            {
                json.Raw("\"children\":[\n").Flush();
                open.Push(new Frame(node, depth, isLast));
            }
        }

        Open(root, depth: 0, isLast: true);
        while (open.Count > 0)
        {
            var frame = open.Peek();
            if (frame.NextChild < frame.Node.Children.Count)
            {
                var index = frame.NextChild++;
                Open(frame.Node.Children[index], frame.Depth + 1, isLast: index == frame.Node.Children.Count - 1);
                continue;
            }

            open.Pop();
            json.Indent(IndentFor(frame.Depth)).Raw("]}").Raw(frame.IsLast ? "\n" : ",\n").Flush();
        }
    }

    /// <summary>Writes everything of a node up to (not including) its "children" property.</summary>
    private static void WriteNodeHeader(AdaSyntaxNode node, int depth, SourceText source, NodeIds ids, JsonOutput json)
    {
        var startChar = source.CharIndex(node.Start.Line, node.Start.Column);
        var endChar = source.CharIndex(node.End.Line, node.End.Column);
        var startByte = source.ByteOffset(startChar);
        var endByte = source.ByteOffset(endChar);

        json.Indent(IndentFor(depth))
            .Raw("{\"id\":").String(ids.Next(startByte, endByte, node.Kind))
            .Raw(",\"kind\":").String(node.Kind)
            .Raw(",\"named\":").Raw(node.IsNamed ? "true" : "false")
            .Raw(",\"field\":").String(node.FieldName)
            .Raw(",\"start\":");
        WritePosition(node.Start, startByte, json);
        json.Raw(",\"end\":");
        WritePosition(node.End, endByte, json);

        // Leaf text is the exact source slice, so text and byte range can never disagree.
        if (node.Children.Count == 0) json.Raw(",\"text\":").String(source.Text[startChar..endChar]);
        if (node.IsError || node.IsMissing) json.Raw(",\"isError\":true");
        if (node.IsMissing) json.Raw(",\"isMissing\":true");
        json.Raw(",");
    }

    private static void WritePosition(SourcePosition position, int byteOffset, JsonOutput json) =>
        json.Raw("{\"line\":").Number(position.Line)
            .Raw(",\"col\":").Number(position.Column)
            .Raw(",\"byte\":").Number(byteOffset)
            .Raw("}");

    private static int IndentFor(int depth) => 2 + 2 * Math.Min(depth, MaxIndentLevels);

    /// <summary>
    /// Stable node ids: "&lt;path&gt;:&lt;startByte&gt;-&lt;endByte&gt;:&lt;kind&gt;", with "#2", "#3", ... for later
    /// nodes in pre-order that share range and kind (e.g. a node wrapping a single child of the same kind).
    /// </summary>
    private sealed class NodeIds(string path)
    {
        private readonly Dictionary<string, int> _seen = new(StringComparer.Ordinal);

        public string Next(int startByte, int endByte, string kind)
        {
            var id = $"{path}:{startByte}-{endByte}:{kind}";
            var count = _seen.GetValueOrDefault(id) + 1;
            _seen[id] = count;
            return count == 1 ? id : $"{id}#{count}";
        }
    }
}
