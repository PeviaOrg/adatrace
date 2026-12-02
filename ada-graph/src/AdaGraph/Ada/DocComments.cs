using System.Text.RegularExpressions;
using AdaGraph.Input;

namespace AdaGraph.Ada;

/// <summary>A declaration's documentation: the comment block directly above it, and the trace tags inside.</summary>
public sealed record DocBlock(string Text, string? TraceUnit, IReadOnlyList<string> TraceTo);

/// <summary>
/// Finds documentation comments by line, independent of where tree-sitter attached them in the tree.
/// A doc block is the run of whole-line comments on the lines directly above a declaration; a blank line or
/// a line with code ends it. Separator lines (only '-' or '=') are dropped. Tokeneer's
/// <c>-- Traceunit : C.X</c> / <c>-- Traceto : FD.Y</c> lines are its trace links into the formal design.
/// </summary>
public sealed partial class DocComments
{
    // line -> the comment that is the first token on that line, for lines that are whole-line comments
    private readonly Dictionary<int, AstNode> _wholeLineComments = [];
    private readonly HashSet<int> _linesWithCode = [];

    public DocComments(AstFile file)
    {
        var firstLeafOnLine = new Dictionary<int, AstNode>();
        foreach (var leaf in file.Root.Descendants().Where(n => n.IsLeaf && !string.IsNullOrEmpty(n.Text)))
        {
            if (leaf.Kind != AdaKinds.Comment) _linesWithCode.Add(leaf.Start.Line);
            if (!firstLeafOnLine.TryGetValue(leaf.Start.Line, out var first) || leaf.Start.Byte < first.Start.Byte)
                firstLeafOnLine[leaf.Start.Line] = leaf;
        }
        foreach (var (line, leaf) in firstLeafOnLine)
            if (leaf.Kind == AdaKinds.Comment) _wholeLineComments[line] = leaf;
    }

    /// <summary>The doc block ending on the line above <paramref name="line"/>, or null if there is none.</summary>
    public DocBlock? Above(int line)
    {
        var lines = new List<string>();
        for (var l = line - 1; _wholeLineComments.TryGetValue(l, out var comment); l--) lines.Add(CommentBody(comment.Text!));
        lines.Reverse();

        var content = lines.Where(l => !IsSeparator(l.Trim())).ToList();
        while (content.Count > 0 && content[0].Length == 0) content.RemoveAt(0);
        while (content.Count > 0 && content[^1].Length == 0) content.RemoveAt(content.Count - 1);
        if (content.Count == 0) return null;

        // Remove the block's common indentation ("--  text" and "-- text" styles), keeping relative indentation.
        var indent = content.Where(l => l.Length > 0).Min(l => l.Length - l.TrimStart(' ').Length);
        content = content.Select(l => l.Length == 0 ? l : l[indent..]).ToList();

        var traceUnit = content.Select(l => TraceUnitLine().Match(l)).FirstOrDefault(m => m.Success)?.Groups[1].Value;
        var traceTo = content.Select(l => TraceToLine().Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
        return new DocBlock(string.Join('\n', content), traceUnit, traceTo);
    }

    /// <summary>The comment text without "--" and trailing whitespace (CR in CRLF files); tabs count as one space.</summary>
    private static string CommentBody(string comment)
    {
        var body = comment.StartsWith("--", StringComparison.Ordinal) ? comment[2..] : comment;
        return body.Replace('\t', ' ').TrimEnd();
    }

    private static bool IsSeparator(string line) => line.Length > 0 && line.All(c => c is '-' or '=');

    [GeneratedRegex(@"^\s*Traceunit\s*:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TraceUnitLine();

    [GeneratedRegex(@"^\s*Traceto\s*:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TraceToLine();
}
