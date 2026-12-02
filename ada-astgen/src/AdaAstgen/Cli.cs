using System.Globalization;
using AdaAstgen.Parsing;

namespace AdaAstgen;

/// <summary>
/// Command line: ada-astgen &lt;input dir|file&gt; -o &lt;out dir&gt; [--jobs N].
/// Exit codes: 0 ok, 1 parse errors present (output still written), 2 usage or I/O error.
/// </summary>
public static class Cli
{
    public const int ExitOk = 0;
    public const int ExitParseErrors = 1;
    public const int ExitUsageOrIoError = 2;

    private const string Usage = """
        usage: ada-astgen <input dir|file> -o <out dir> [--jobs N]

          <input dir|file>    an .ads/.adb file, or a folder searched recursively for them
          -o, --output <dir>  where <path>.json per source file and manifest.json are written
          --jobs N            files parsed in parallel (default: number of processors)
          --help, --version

        exit codes: 0 ok, 1 parse errors (output still written), 2 usage or I/O error
        output format: docs/schema/ast-v1.md
        """;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args is ["--help"] or ["-h"])
        {
            output.WriteLine(Usage);
            return ExitOk;
        }
        if (args is ["--version"])
        {
            output.WriteLine($"{ToolInfo.Name} {ToolInfo.Version} ({ParserVersions.Grammar} {ParserVersions.GrammarCommit[..7]}, tree-sitter {ParserVersions.TreeSitter})");
            return ExitOk;
        }

        if (!TryParse(args, out var options, out var problem))
        {
            error.WriteLine($"ada-astgen: {problem}");
            error.WriteLine(Usage);
            return ExitUsageOrIoError;
        }

        RunSummary summary;
        try
        {
            summary = AstgenRunner.Run(options.Input, options.OutputDir, options.Jobs);
        }
        catch (AstgenException ex)
        {
            error.WriteLine($"ada-astgen: {ex.Message}");
            return ExitUsageOrIoError;
        }
        catch (DllNotFoundException ex)
        {
            // A broken installation (missing native grammar): an I/O problem for the user, not a crash.
            error.WriteLine($"ada-astgen: {ex.Message}");
            return ExitUsageOrIoError;
        }

        ReportDiagnostics(summary, error);
        output.WriteLine(
            $"ada-astgen: {summary.Files.Count} files, {summary.Files.Sum(f => f.ErrorCount)} errors, " +
            $"{summary.Files.Sum(f => f.MissingCount)} missing -> {Path.GetFullPath(options.OutputDir)}");
        return summary.HasErrors ? ExitParseErrors : ExitOk;
    }

    private sealed record Options(string Input, string OutputDir, int Jobs);

    private static bool TryParse(string[] args, out Options options, out string problem)
    {
        options = new Options("", "", Environment.ProcessorCount);
        string? input = null, outputDir = null;
        int? jobs = null;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "-o" or "--output":
                    if (outputDir is not null) return Fail("-o given more than once", out problem);
                    if (i + 1 >= args.Length) return Fail("-o needs a folder", out problem);
                    outputDir = args[++i];
                    break;
                case "--jobs":
                    if (jobs is not null) return Fail("--jobs given more than once", out problem);
                    if (i + 1 >= args.Length) return Fail("--jobs needs a number", out problem);
                    if (!int.TryParse(args[++i], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1)
                    {
                        return Fail($"--jobs must be a whole number of at least 1, not '{args[i]}'", out problem);
                    }
                    jobs = n;
                    break;
                case var option when option.StartsWith('-') && option.Length > 1:
                    return Fail($"unknown option '{option}'", out problem);
                default:
                    if (input is not null) return Fail($"only one input is allowed, got '{input}' and '{args[i]}'", out problem);
                    input = args[i];
                    break;
            }
        }

        if (input is null) return Fail("missing input folder or file", out problem);
        if (outputDir is null) return Fail("missing -o <out dir>", out problem);

        options = new Options(input, outputDir, jobs ?? Environment.ProcessorCount);
        problem = "";
        return true;
    }

    private static bool Fail(string message, out string problem)
    {
        problem = message;
        return false;
    }

    /// <summary>One line per ERROR/MISSING node, as path:line:col, in manifest order then source order.</summary>
    private static void ReportDiagnostics(RunSummary summary, TextWriter error)
    {
        foreach (var diagnostic in summary.Files.SelectMany(f => f.Diagnostics))
        {
            var what = diagnostic.Kind == DiagnosticKind.Missing
                ? $"missing '{diagnostic.NodeKind}' inserted by the parser"
                : "syntax error (ERROR node)";
            error.WriteLine($"{diagnostic.File}:{diagnostic.Start.Line}:{diagnostic.Start.Column}: error: {what}");
        }
    }
}
