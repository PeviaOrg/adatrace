using AdaAstgen.Parsing;

namespace AdaAstgen;

/// <summary>The result of one ada-astgen run: one summary per file, in manifest order.</summary>
public sealed record RunSummary(IReadOnlyList<FileSummary> Files)
{
    public bool HasErrors => Files.Any(f => f.HasErrors);
}

/// <summary>
/// Parses every input file and writes its AST file, then the manifest. Files are processed in parallel
/// (one parser per worker, since parsers aren't thread-safe); output doesn't depend on the order.
/// </summary>
public static class AstgenRunner
{
    /// <exception cref="AstgenException">An input file can't be read or an output file can't be written.</exception>
    public static RunSummary Run(string input, string outputDir, int jobs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(jobs, 1);
        var files = SourceCollector.Collect(input);
        var outputRoot = CreateOutputDirectory(outputDir);

        var summaries = new FileSummary[files.Count];
        var grammarAbi = 0;
        try
        {
            Parallel.For(
                0,
                files.Count,
                new ParallelOptions { MaxDegreeOfParallelism = jobs },
                AdaParsers.CreateDefault,
                (index, _, parser) =>
                {
                    summaries[index] = ConvertFile(parser, files[index], outputRoot);
                    return parser;
                },
                parser =>
                {
                    Interlocked.Exchange(ref grammarAbi, parser.GrammarAbiVersion);
                    parser.Dispose();
                });
        }
        catch (AggregateException ex) when (ex.InnerExceptions.OfType<AstgenException>().Any())
        {
            // Report the first boundary failure in input order, so the message is deterministic too.
            throw ex.InnerExceptions.OfType<AstgenException>().OrderBy(e => e.Message, StringComparer.Ordinal).First();
        }

        if (grammarAbi == 0)
        {
            using var parser = AdaParsers.CreateDefault(); // no files: still record the grammar's ABI
            grammarAbi = parser.GrammarAbiVersion;
        }

        var manifestPath = Path.Combine(outputRoot, ManifestWriter.FileName);
        WriteOutput(manifestPath, stream => ManifestWriter.Write(summaries, grammarAbi, stream));
        OutputValidator.ValidateFile("manifest-v1.schema.json", manifestPath);
        return new RunSummary(summaries);
    }

    private static FileSummary ConvertFile(IAdaParser parser, SourceFile file, string outputRoot)
    {
        byte[] raw;
        try
        {
            raw = File.ReadAllBytes(file.FullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AstgenException($"cannot read {file.FullPath}: {ex.Message}", ex);
        }

        var source = SourceText.Decode(raw);
        var parse = parser.Parse(source.Text, file.RelativePath);
        var astPath = Path.Combine(outputRoot, file.RelativePath.Replace('/', Path.DirectorySeparatorChar) + ".json");

        FileSummary? summary = null;
        WriteOutput(astPath, stream => summary = AstFileWriter.Write(parse, source, file.RelativePath, stream));
        OutputValidator.ValidateFile("ast-v1.schema.json", astPath);
        return summary!;
    }

    private static string CreateOutputDirectory(string outputDir)
    {
        var fullPath = Path.GetFullPath(outputDir);
        try
        {
            Directory.CreateDirectory(fullPath);
            return fullPath;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AstgenException($"cannot create output folder {fullPath}: {ex.Message}", ex);
        }
    }

    private static void WriteOutput(string path, Action<Stream> write)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 1 << 16);
            write(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AstgenException($"cannot write {path}: {ex.Message}", ex);
        }
    }
}
