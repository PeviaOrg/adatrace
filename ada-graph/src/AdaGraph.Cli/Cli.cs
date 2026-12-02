using AdaGraph.Build;
using AdaGraph.Input;
using AdaGraph.Output;

namespace AdaGraph.Cli;

/// <summary>
/// <c>ada-graph &lt;astgen output dir&gt; -o &lt;file&gt; [--format json|cypher]</c>. Exit codes, as ada-astgen's:
/// 0 graph written; 1 graph written but the input has syntax errors (each printed as path:line:col); 2 usage error,
/// unreadable or malformed input, or output not writable. Fails loudly at this boundary; nothing is written on 2.
/// </summary>
public static class Cli
{
    public const int Ok = 0;
    public const int SyntaxErrors = 1;
    public const int UsageOrIoError = 2;

    private const string Usage = """
        usage: ada-graph <astgen output dir> -o <file> [--format json|cypher] [--report <file.md> [--name <corpus>]]

          <astgen output dir>  what `ada-astgen <sources> -o <dir>` wrote (manifest.json and the AST files)
          -o, --output <file>  where to write the graph
          --format json        graph-v1 JSON, docs/schema/graph-v1.md (default)
          --format cypher      a Cypher script that loads the graph into an empty Relate or Neo4j database
          --report <file.md>   also write a coverage report: counts, and what couldn't be resolved and why
          --name <corpus>      the corpus name the report's title shows (default: the input directory)
          -h, --help           this text
        """;

    private enum Format { Json, Cypher }

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        if (args.Any(a => a is "-h" or "--help"))
        {
            stdout.WriteLine(Usage);
            return Ok;
        }
        if (Parse(args) is not { } options)
        {
            stderr.WriteLine(Usage);
            return UsageOrIoError;
        }

        try
        {
            var graph = GraphBuilder.Build(AstReader.Read(options.Input));
            var bytes = options.Format == Format.Json ? GraphJsonWriter.Write(graph) : GraphCypherWriter.WriteScript(graph);
            var directory = Path.GetDirectoryName(Path.GetFullPath(options.Output));
            if (directory is not null) Directory.CreateDirectory(directory);
            File.WriteAllBytes(options.Output, bytes);
            if (options.Report is not null)
                File.WriteAllBytes(options.Report, GraphReport.Write(graph, options.Name ?? options.Input));

            foreach (var warning in graph.Warnings) stderr.WriteLine($"ada-graph: warning: {warning}");
            foreach (var error in graph.Diagnostics.ParseErrors) stderr.WriteLine($"{error.Site}: error: syntax error ({error.Kind} node)");
            stderr.WriteLine(
                $"ada-graph: {graph.Input.Files} files, {graph.Nodes.Count} nodes, {graph.Edges.Count} edges; " +
                $"{graph.Diagnostics.UnresolvedCalls.Count} unresolved and {graph.Diagnostics.AmbiguousCalls.Count} ambiguous calls -> {options.Output}");
            return graph.Diagnostics.ParseErrors.Count > 0 ? SyntaxErrors : Ok;
        }
        catch (AstFormatException e)
        {
            stderr.WriteLine($"ada-graph: {e.Message}");
            return UsageOrIoError;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"ada-graph: cannot write {options.Output}: {e.Message}");
            return UsageOrIoError;
        }
    }

    private sealed record Options(string Input, string Output, Format Format, string? Report, string? Name);

    private static Options? Parse(string[] args)
    {
        string? input = null, output = null, report = null, name = null;
        var format = Format.Json;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-o" or "--output" when i + 1 < args.Length:
                    output = args[++i];
                    break;
                case "--report" when i + 1 < args.Length:
                    report = args[++i];
                    break;
                case "--name" when i + 1 < args.Length:
                    name = args[++i];
                    break;
                case "--format" when i + 1 < args.Length:
                    switch (args[++i])
                    {
                        case "json": format = Format.Json; break;
                        case "cypher": format = Format.Cypher; break;
                        default: return null;
                    }
                    break;
                case var arg when !arg.StartsWith('-') && input is null:
                    input = arg;
                    break;
                default:
                    return null;
            }
        }
        return input is null || output is null || (name is not null && report is null) ? null : new Options(input, output, format, report, name);
    }
}
