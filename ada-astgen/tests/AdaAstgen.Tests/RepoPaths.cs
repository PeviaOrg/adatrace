namespace AdaAstgen.Tests;

internal static class RepoPaths
{
    private static readonly Lazy<string> RootPath = new(FindRoot);

    public static string Root => RootPath.Value;
    public static string Fixtures => Path.Combine(Root, "tests", "fixtures");
    public static string InvalidFixtures => Path.Combine(Root, "tests", "fixtures-invalid");
    public static string Goldens => Path.Combine(Root, "ada-astgen", "tests", "AdaAstgen.Tests", "goldens");
    public static string Schemas => Path.Combine(Root, "docs", "schema");

    public static IEnumerable<string> FixtureNames() =>
        Directory.EnumerateFiles(Fixtures)
            .Where(f => f.EndsWith(".ads", StringComparison.Ordinal) || f.EndsWith(".adb", StringComparison.Ordinal))
            .Select(f => Path.GetFileName(f)!)
            .Order(StringComparer.Ordinal);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "adatrace.slnx"))) return dir.FullName;
        }
        throw new InvalidOperationException($"adatrace.slnx not found above {AppContext.BaseDirectory}");
    }
}
