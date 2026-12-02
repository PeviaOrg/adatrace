namespace AdaAstgen.Parsing;

/// <summary>
/// Parses Ada source text into a neutral syntax tree. This is the only seam between ada-astgen and
/// the native parser: no tree-sitter (or other binding) types appear in its signature, so the
/// binding can be swapped without touching callers.
/// </summary>
/// <remarks>Implementations are not thread-safe; create one parser per thread.</remarks>
public interface IAdaParser : IDisposable
{
    /// <summary>The language ABI version reported by the loaded grammar.</summary>
    int GrammarAbiVersion { get; }

    /// <summary>
    /// Parses <paramref name="source"/>. Never throws on malformed Ada: syntax problems are
    /// returned as <see cref="ParseResult.Diagnostics"/>.
    /// </summary>
    /// <param name="source">The Ada source text.</param>
    /// <param name="path">The file path recorded in the result and its diagnostics.</param>
    ParseResult Parse(string source, string path);
}
