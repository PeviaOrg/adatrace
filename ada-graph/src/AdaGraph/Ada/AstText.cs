using System.Security.Cryptography;
using System.Text;
using AdaGraph.Input;

namespace AdaGraph.Ada;

/// <summary>
/// Source text rebuilt from the AST alone. ada-astgen keeps every token and comment as a leaf, with byte
/// positions, so the text of a node is its leaves with one space wherever the source had whitespace between
/// them. That is exactly ada2cpg's <c>normalizeSpace(source slice)</c>: tokens as written, every run of
/// whitespace collapsed to one space. ada-graph therefore names things like ada2cpg without the source files.
/// </summary>
public static class AstText
{
    /// <summary>The whitespace-normalized text of a node.</summary>
    public static string Of(AstNode node) => Between(node, node);

    /// <summary>The whitespace-normalized text from the start of <paramref name="first"/> to the end of <paramref name="last"/> (siblings).</summary>
    public static string Between(AstNode first, AstNode last)
    {
        var text = new StringBuilder();
        AstNode? previous = null;
        var pendingSpace = false;
        foreach (var leaf in LeavesBetween(first, last))
        {
            var raw = leaf.Text ?? "";
            if (raw.Length == 0) continue; // zero-width MISSING tokens
            if (previous is not null && (previous.End.Byte < leaf.Start.Byte || char.IsWhiteSpace(raw[0]))) pendingSpace = true;

            var words = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0)
            {
                if (pendingSpace && text.Length > 0) text.Append(' ');
                text.AppendJoin(' ', words);
                pendingSpace = false;
            }
            if (char.IsWhiteSpace(raw[^1])) pendingSpace = true; // e.g. a comment ending in CR
            previous = leaf;
        }
        return text.ToString();
    }

    /// <summary>
    /// The names that are operands of a term or factor: <c>X</c>, <c>P.X</c>, <c>F (A)</c>, both of <c>N * F (N)</c>, and
    /// <c>X</c> in <c>not X</c>. The prefix of an attribute reference is not an operand (<c>X'Length</c> parses as the
    /// name parts X, tick, attribute).
    /// </summary>
    public static IEnumerable<AstNode> Operands(AstNode holder) =>
        IsNameHolder(holder.Kind) ? holder.Children.Where(IsOperand) : [];

    /// <summary>Whether a node is a name operand of its term or factor (see <see cref="Operands"/>).</summary>
    public static bool IsOperand(AstNode node)
    {
        if (node.Field != AdaKinds.Fields.Name || node.Parent is not { } holder || !IsNameHolder(holder.Kind)) return false;
        if (node.Kind is not (AdaKinds.Identifier or AdaKinds.SelectedComponent or AdaKinds.FunctionCall)) return false;
        var siblings = holder.Children;
        for (var i = 0; i < siblings.Count - 1; i++)
            if (ReferenceEquals(siblings[i], node)) return siblings[i + 1].Kind != AdaKinds.Tick;
        return true;
    }

    /// <summary>
    /// Node kinds whose name child is an operand in an expression: <c>term</c>, and the <c>factor_*</c> kinds that wrap one
    /// (<c>not X</c> is a term holding a factor_not holding X).
    /// </summary>
    public static bool IsNameHolder(string kind) =>
        kind == AdaKinds.Term || kind.StartsWith(AdaKinds.FactorPrefix, StringComparison.Ordinal);

    /// <summary>The words of a name with the spaces around dots removed: <c>Ada . Text_IO</c> becomes <c>Ada.Text_IO</c>.</summary>
    public static string DottedName(AstNode node) => Of(node).Replace(" .", ".", StringComparison.Ordinal).Replace(". ", ".", StringComparison.Ordinal);

    /// <summary>Lower-case hex sha256 of a node's normalized text: unchanged by reformatting, changed by any token.</summary>
    public static string Hash(AstNode node) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Of(node))));

    private static IEnumerable<AstNode> LeavesBetween(AstNode first, AstNode last)
    {
        var parent = first.Parent;
        if (first == last || parent is null) return Leaves(first);
        var siblings = parent.Children;
        var from = IndexOf(siblings, first);
        var to = IndexOf(siblings, last);
        return Enumerable.Range(from, to - from + 1).SelectMany(i => Leaves(siblings[i]));
    }

    private static IEnumerable<AstNode> Leaves(AstNode node) =>
        node.IsLeaf ? [node] : node.Descendants().Where(n => n.IsLeaf);

    private static int IndexOf(IReadOnlyList<AstNode> nodes, AstNode node)
    {
        for (var i = 0; i < nodes.Count; i++)
            if (ReferenceEquals(nodes[i], node)) return i;
        throw new ArgumentException($"{node.Id} is not a sibling");
    }
}
