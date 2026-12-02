using AdaGraph.Ada;
using AdaGraph.Input;

namespace AdaGraph.Build;

/// <summary>One <c>choices => value</c> association of a SPARK contract aggregate; <see cref="Plus"/> for <c>=>+</c>.</summary>
public sealed record ContractAssociation(IReadOnlyList<AstNode> Choices, AstNode Value, bool Plus);

/// <summary>
/// Reads the aggregates SPARK contracts are written as (SPARK RM 6.1.4 Global, 6.1.5 Depends, 7.2.2 Refined_State).
/// tree-sitter-ada parses the same text either as a record aggregate (<c>Input => G</c>) or a named array aggregate
/// (<c>X =>+ Y</c>, <c>(P, R) => S</c>, <c>null => U</c>), so both are read the same way here.
/// </summary>
public static class ContractNames
{
    private const string RecordAggregate = "record_aggregate";
    private const string NamedArrayAggregate = "named_array_aggregate";
    private const string ArrayComponentAssociation = "array_component_association";
    private const string DiscreteChoiceList = "discrete_choice_list";
    private const string UnaryAddingOperator = "unary_adding_operator";
    private const string Expression = "expression";

    /// <summary>The associations of an aggregate value, or null if the value is a plain name or list of names.</summary>
    public static List<ContractAssociation>? Associations(AstNode value)
    {
        var aggregate = Unwrap(value);
        if (aggregate.Kind == RecordAggregate)
        {
            var list = aggregate.Children.FirstOrDefault(c => c.Kind == AdaKinds.RecordComponentAssociationList);
            if (list is null) return [];
            var result = new List<ContractAssociation>();
            var children = list.Children;
            for (var i = 0; i < children.Count; i++)
            {
                if (children[i].Kind != AdaKinds.ComponentChoiceList) continue;
                var valueNode = children.Skip(i + 1).FirstOrDefault(c => c.Kind == Expression);
                if (valueNode is not null) result.Add(new ContractAssociation([children[i]], valueNode, IsPlus(valueNode)));
            }
            return result;
        }
        if (aggregate.Kind == NamedArrayAggregate)
        {
            return aggregate.Children.Where(c => c.Kind == ArrayComponentAssociation)
                .Select(a => (Choices: a.Children.FirstOrDefault(c => c.Kind == DiscreteChoiceList), Value: a.Children.LastOrDefault(c => c.Kind == Expression)))
                .Where(a => a.Choices is not null && a.Value is not null)
                .Select(a => new ContractAssociation([a.Choices!], a.Value!, IsPlus(a.Value!)))
                .ToList();
        }
        return null;
    }

    /// <summary>
    /// The object names in a contract fragment, in source order: plain identifiers and expanded names. <c>null</c>,
    /// attribute references (<c>F'Result</c>) and anything else are not names and are left out.
    /// </summary>
    public static IEnumerable<AstNode> Names(AstNode fragment)
    {
        if (fragment.Kind == AdaKinds.ComponentChoiceList)
        {
            foreach (var choice in fragment.Children.Where(c => c.Kind is AdaKinds.Identifier or AdaKinds.SelectedComponent)) yield return choice;
            yield break;
        }
        var pending = new Stack<AstNode>([fragment]);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (AstText.IsNameHolder(node.Kind))
            {
                foreach (var operand in AstText.Operands(node).Where(o => o.Kind is AdaKinds.Identifier or AdaKinds.SelectedComponent))
                    yield return operand;
                foreach (var other in node.Children.Where(c => !AstText.IsOperand(c)).Reverse()) pending.Push(other);
                continue;
            }
            for (var i = node.Children.Count - 1; i >= 0; i--) pending.Push(node.Children[i]);
        }
    }

    /// <summary>The text of a mode or state choice (<c>Input</c>, <c>State</c>).</summary>
    public static string ChoiceText(ContractAssociation association) => AstText.Of(association.Choices[0]);

    /// <summary>The expression of an aspect association: everything after <c>=></c>.</summary>
    public static AstNode? AspectValue(AstNode association)
    {
        var children = association.Children.Where(c => c.Kind != AdaKinds.Comment).ToList();
        var arrow = children.FindIndex(c => c.Kind == AdaKinds.ArrowToken);
        return arrow < 0 || arrow == children.Count - 1 ? null : children[arrow + 1];
    }

    private static bool IsPlus(AstNode value) =>
        value.Children.FirstOrDefault(c => c.Kind != AdaKinds.Comment) is { Kind: UnaryAddingOperator } op && AstText.Of(op) == "+";

    /// <summary>expression -> term -> X, when that's all there is.</summary>
    private static AstNode Unwrap(AstNode node)
    {
        while (node.Kind is Expression or AdaKinds.Term && node.Children.Count(c => c.Kind != AdaKinds.Comment) == 1)
            node = node.Children.First(c => c.Kind != AdaKinds.Comment);
        return node;
    }
}
