using System.Text;

namespace AdaAstgen.Tests;

/// <summary>
/// Compares output bytes with a committed golden file, or rewrites the golden file when the test run
/// was started with --update-goldens (see <see cref="UpdateGoldensHook"/>).
/// </summary>
internal static class Golden
{
    public static void Check(string goldenName, byte[] actual)
    {
        var path = Path.Combine(RepoPaths.Goldens, goldenName);
        if (UpdateGoldensHook.IsRequested)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, actual);
            return;
        }

        Assert.True(File.Exists(path),
            $"Golden file {path} is missing. Generate it with: dotnet test --project ada-astgen/tests/AdaAstgen.Tests -- --update-goldens");
        var expected = File.ReadAllBytes(path);
        if (expected.AsSpan().SequenceEqual(actual)) return;

        Assert.Fail($"{goldenName} differs from its golden file. {FirstDifference(expected, actual)}\n" +
                    "If the change is intended, rerun with --update-goldens and review the diff.");
    }

    private static string FirstDifference(byte[] expected, byte[] actual)
    {
        var expectedLines = Encoding.UTF8.GetString(expected).Split('\n');
        var actualLines = Encoding.UTF8.GetString(actual).Split('\n');
        for (var i = 0; i < Math.Max(expectedLines.Length, actualLines.Length); i++)
        {
            var e = i < expectedLines.Length ? expectedLines[i] : "<end of file>";
            var a = i < actualLines.Length ? actualLines[i] : "<end of file>";
            if (e != a) return $"First difference at line {i + 1}:\n  expected: {e.Trim()}\n  actual:   {a.Trim()}";
        }
        return "The files differ only in their line endings or final bytes.";
    }
}
