using System.Text;
using System.Text.RegularExpressions;

namespace AdaTrace.Spec.Documents;

/// <summary>A <c>\traceto{target}</c> line.</summary>
public sealed record TraceLink(string Target, int Line);

/// <summary>A <c>\begin{traceunit}{id}</c> block of the formal specification or design, with the prose that explains it.</summary>
public sealed record TraceUnit(string UnitId, string File, int Line, string? Section, IReadOnlyList<TraceLink> TraceTo, string? Description);

/// <summary>
/// Reads Tokeneer's Z documents (41_2 formal specification, 50_1 formal design), written in LaTeX with Praxis'
/// traceability macros:
/// <code>
/// \begin{traceunit}{FD.UserEntry.UserTokenTorn}
/// \traceto{FS.UserEntry.UserTokenTorn}
/// \end{traceunit}
/// During the operation the user may tear his token ...   (prose, then the Z schemas)
/// </code>
/// The description is the prose between the unit and the next LaTeX environment or heading, with markup removed;
/// it's what a reader (or an embedding) needs to know what the unit means.
/// </summary>
public static partial class ZTraceReader
{
    private const int MaxDescriptionLength = 1500;

    /// <summary>Every unit in the directory's .tex files, in file (ordinal) and line order.</summary>
    public static IReadOnlyList<TraceUnit> ReadDirectory(string directory) =>
        Directory.EnumerateFiles(directory, "*.tex")
            .Order(StringComparer.Ordinal)
            .SelectMany(f => Read(Path.GetFileName(f), File.ReadAllText(f, Encoding.Latin1)))
            .ToList();

    public static IReadOnlyList<TraceUnit> Read(string fileName, string text)
    {
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var units = new List<TraceUnit>();
        string? section = null;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = StripComment(lines[i]);
            if (Heading().Match(line) is { Success: true } heading)
            {
                section = Plain(heading.Groups[1].Value);
                continue;
            }
            if (BeginUnit().Match(line) is not { Success: true } begin) continue;

            var unitLine = i + 1;
            var links = new List<TraceLink>();
            for (i++; i < lines.Length && !EndUnit().IsMatch(lines[i]); i++)
                foreach (Match link in TraceTo().Matches(StripComment(lines[i])))
                    links.Add(new TraceLink(Unescape(link.Groups[1].Value), i + 1));
            units.Add(new TraceUnit(Unescape(begin.Groups[1].Value), fileName, unitLine, section, links, Description(lines, i + 1)));
        }
        return units;
    }

    /// <summary>The prose after a unit: up to the next environment, heading or unit, LaTeX markup removed.</summary>
    private static string? Description(string[] lines, int start)
    {
        var prose = new StringBuilder();
        for (var i = start; i < lines.Length; i++)
        {
            var line = StripComment(lines[i]);
            if (line.TrimStart().StartsWith("\\begin{", StringComparison.Ordinal) || Heading().IsMatch(line)) break;
            prose.Append(line).Append(' ');
        }
        var text = Plain(prose.ToString());
        if (text.Length == 0) return null;
        return text.Length <= MaxDescriptionLength ? text : text[..MaxDescriptionLength].TrimEnd() + " …";
    }

    /// <summary>LaTeX text to plain words: math delimiters, simple commands and escapes removed, whitespace collapsed.</summary>
    private static string Plain(string latex)
    {
        var s = latex.Replace("\\\\", " ", StringComparison.Ordinal).Replace('~', ' ').Replace("$", "", StringComparison.Ordinal);
        s = Unescape(s);
        s = CommandWithArgument().Replace(s, "$1");   // \emph{token} -> token
        s = BareCommand().Replace(s, " ");            // \also, \where -> space
        s = s.Replace("{", "", StringComparison.Ordinal).Replace("}", "", StringComparison.Ordinal);
        return string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>LaTeX escapes in identifiers: <c>FDP\_RIP.2.1</c> is <c>FDP_RIP.2.1</c>.</summary>
    private static string Unescape(string s) =>
        s.Replace("\\_", "_", StringComparison.Ordinal).Replace("\\&", "&", StringComparison.Ordinal)
         .Replace("\\%", "%", StringComparison.Ordinal).Replace("\\#", "#", StringComparison.Ordinal).Trim();

    /// <summary>Drops a % comment, keeping an escaped \%.</summary>
    private static string StripComment(string line)
    {
        for (var i = 0; i < line.Length; i++)
            if (line[i] == '%' && (i == 0 || line[i - 1] != '\\')) return line[..i];
        return line;
    }

    [GeneratedRegex(@"\\begin\{traceunit\}\{([^}]*)\}")]
    private static partial Regex BeginUnit();

    [GeneratedRegex(@"\\end\{traceunit\}")]
    private static partial Regex EndUnit();

    [GeneratedRegex(@"\\traceto\{([^}]*)\}")]
    private static partial Regex TraceTo();

    [GeneratedRegex(@"^\s*\\(?:chapter|section|subsection|subsubsection)\*?\{(.*)\}")]
    private static partial Regex Heading();

    [GeneratedRegex(@"\\[A-Za-z]+\{([^{}]*)\}")]
    private static partial Regex CommandWithArgument();

    [GeneratedRegex(@"\\[A-Za-z]+")]
    private static partial Regex BareCommand();
}
