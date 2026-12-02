using AdaAstgen.Parsing.TreeSitter;

namespace AdaAstgen.Parsing;

/// <summary>Creates <see cref="IAdaParser"/> instances; the single place that picks the implementation.</summary>
public static class AdaParsers
{
    public static IAdaParser CreateDefault() => new TreeSitterAdaParser();
}
