namespace AdaAstgen;

/// <summary>An Ada source file to convert: its absolute path and its '/'-separated path relative to the input root.</summary>
public sealed record SourceFile(string FullPath, string RelativePath);

/// <summary>Finds the .ads/.adb files named by the CLI input, in ordinal order of their relative paths.</summary>
public static class SourceCollector
{
    private static readonly string[] AdaExtensions = [".ads", ".adb"];

    /// <exception cref="AstgenException">The input doesn't exist or is a file that isn't Ada source.</exception>
    public static IReadOnlyList<SourceFile> Collect(string input)
    {
        var fullPath = Path.GetFullPath(input);
        if (File.Exists(fullPath))
        {
            if (!IsAdaSource(fullPath))
            {
                throw new AstgenException($"input file is not an Ada source file (.ads or .adb): {fullPath}");
            }
            return [new SourceFile(fullPath, Path.GetFileName(fullPath))];
        }

        if (!Directory.Exists(fullPath))
        {
            throw new AstgenException($"input not found: {fullPath}");
        }

        try
        {
            return Directory.EnumerateFiles(fullPath, "*", SearchOption.AllDirectories)
                .Where(IsAdaSource)
                .Select(path => new SourceFile(path, Path.GetRelativePath(fullPath, path).Replace('\\', '/')))
                .OrderBy(file => file.RelativePath, StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new AstgenException($"cannot list input folder {fullPath}: {ex.Message}", ex);
        }
    }

    private static bool IsAdaSource(string path) =>
        AdaExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
}

/// <summary>A failure at the tool's boundary (bad input, unwritable output): reported to the user, exit code 2.</summary>
public sealed class AstgenException(string message, Exception? inner = null) : Exception(message, inner);
