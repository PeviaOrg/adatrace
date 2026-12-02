using System.Text;
using AdaAstgen.Tests;
using Microsoft.Testing.Platform.Builder;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Extensions;
using Microsoft.Testing.Platform.Extensions.CommandLine;

namespace AdaGraph.Tests;

/// <summary>
/// Compares output with a committed golden file in ada-graph/tests/AdaGraph.Tests/goldens, or rewrites it when
/// the run was started with <c>dotnet test --project ada-graph/tests/AdaGraph.Tests -- --update-goldens</c>.
/// </summary>
internal static class GraphGolden
{
    public static string Directory => Path.Combine(RepoPaths.Root, "ada-graph", "tests", "AdaGraph.Tests", "goldens");

    public static void Check(string goldenName, byte[] actual)
    {
        var path = Path.Combine(Directory, goldenName);
        if (UpdateGraphGoldensHook.IsRequested)
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllBytes(path, actual);
            return;
        }

        Assert.True(File.Exists(path),
            $"Golden file {path} is missing. Generate it with: dotnet test --project ada-graph/tests/AdaGraph.Tests -- --update-goldens");
        var expected = File.ReadAllBytes(path);
        if (expected.AsSpan().SequenceEqual(actual)) return;

        var e = Encoding.UTF8.GetString(expected).Split('\n');
        var a = Encoding.UTF8.GetString(actual).Split('\n');
        var line = Enumerable.Range(0, Math.Max(e.Length, a.Length))
            .First(i => (i < e.Length ? e[i] : null) != (i < a.Length ? a[i] : null));
        Assert.Fail($"{goldenName} differs from its golden file at line {line + 1}:\n" +
                    $"  expected: {(line < e.Length ? e[line].Trim() : "<end of file>")}\n" +
                    $"  actual:   {(line < a.Length ? a[line].Trim() : "<end of file>")}\n" +
                    "If the change is intended, rerun with --update-goldens and review the diff.");
    }
}

/// <summary>Registers --update-goldens with Microsoft.Testing.Platform (see the TestingPlatformBuilderHook item in the .csproj).</summary>
public static class UpdateGraphGoldensHook
{
    public const string OptionName = "update-goldens";

    public static void AddExtensions(ITestApplicationBuilder builder, string[] _) =>
        builder.CommandLine.AddProvider(() => new UpdateGraphGoldensOption());

    public static bool IsRequested => Environment.GetCommandLineArgs().Any(a => a is "--" + OptionName);
}

internal sealed class UpdateGraphGoldensOption : ICommandLineOptionsProvider
{
    public string Uid => nameof(UpdateGraphGoldensOption);
    public string Version => "1.0.0";
    public string DisplayName => "Golden files";
    public string Description => "Rewrites the ada-graph golden files instead of comparing against them.";

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    public IReadOnlyCollection<CommandLineOption> GetCommandLineOptions() =>
    [
        new(UpdateGraphGoldensHook.OptionName,
            "Rewrite ada-graph/tests/AdaGraph.Tests/goldens from current output. Review the diff before committing.",
            ArgumentArity.Zero,
            isHidden: false),
    ];

    public Task<ValidationResult> ValidateOptionArgumentsAsync(CommandLineOption commandOption, string[] arguments) =>
        ValidationResult.ValidTask;

    public Task<ValidationResult> ValidateCommandLineOptionsAsync(ICommandLineOptions commandLineOptions) =>
        ValidationResult.ValidTask;
}
