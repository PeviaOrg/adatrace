using AdaGraph.Ada;
using AdaGraph.Input;

namespace AdaGraph.Build;

/// <summary>Aspect specifications (RM 13.1.1): <c>with Mark => Value, ...</c>.</summary>
public static class Aspects
{
    /// <summary>
    /// The aspects directly on <paramref name="declaration"/>: mark (spaces removed, e.g. <c>Pre'Class</c>) to
    /// value text, or to null for a boolean aspect written without a value. The first of a repeated mark wins.
    /// </summary>
    public static Dictionary<string, string?> Of(AstNode declaration)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var association in Associations(declaration))
        {
            var children = association.Children.Where(c => c.Kind != AdaKinds.Comment).ToList();
            var arrow = children.FindIndex(c => c.Kind == AdaKinds.ArrowToken);
            var mark = arrow < 0 ? children : children[..arrow];
            if (mark.Count == 0) continue;
            var name = AstText.Between(mark[0], mark[^1]).Replace(" ", "", StringComparison.Ordinal);
            var value = arrow < 0 || arrow == children.Count - 1 ? null : AstText.Between(children[arrow + 1], children[^1]);
            result.TryAdd(name, value);
        }
        return result;
    }

    /// <summary>
    /// The state names an <c>Abstract_State</c> aspect declares: <c>State</c>, <c>(A, B)</c>, or
    /// <c>(Input with External => Async_Writers)</c>, whose option names are not states.
    /// </summary>
    public static IEnumerable<AstNode> AbstractStateNames(AstNode declaration)
    {
        foreach (var association in Associations(declaration))
        {
            var children = association.Children.Where(c => c.Kind != AdaKinds.Comment).ToList();
            var arrow = children.FindIndex(c => c.Kind == AdaKinds.ArrowToken);
            if (arrow < 0 || !Is(AstText.Between(children[0], children[arrow - 1]), AspectNames.AbstractState)) continue;

            foreach (var value in children.Skip(arrow + 1))
            {
                var pending = new Stack<AstNode>([value]);
                while (pending.Count > 0)
                {
                    var node = pending.Pop();
                    if (node.Kind == AdaKinds.RecordComponentAssociationList) continue; // options, not states
                    if (node.Kind == AdaKinds.Identifier) { yield return node; continue; }
                    for (var i = node.Children.Count - 1; i >= 0; i--) pending.Push(node.Children[i]);
                }
            }
        }
    }

    /// <summary>The aspects directly on <paramref name="declaration"/> as (mark without spaces, value expression node).</summary>
    public static IEnumerable<(string Mark, AstNode Value)> Values(AstNode declaration)
    {
        foreach (var association in Associations(declaration))
        {
            var children = association.Children.Where(c => c.Kind != AdaKinds.Comment).ToList();
            var arrow = children.FindIndex(c => c.Kind == AdaKinds.ArrowToken);
            if (arrow <= 0 || arrow == children.Count - 1) continue;
            yield return (AstText.Between(children[0], children[arrow - 1]).Replace(" ", "", StringComparison.Ordinal), children[arrow + 1]);
        }
    }

    public static bool Is(string mark, string aspectName) => string.Equals(mark, aspectName, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<AstNode> Associations(AstNode declaration) =>
        declaration.Children
            .Where(c => c.Kind == AdaKinds.AspectSpecification)
            .SelectMany(s => s.Children.Where(c => c.Kind == AdaKinds.AspectMarkList))
            .SelectMany(l => l.Children.Where(c => c.Kind == AdaKinds.AspectAssociation));
}
