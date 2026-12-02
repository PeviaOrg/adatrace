using Microsoft.Testing.Platform.Builder;
using Microsoft.Testing.Platform.CommandLine;
using Microsoft.Testing.Platform.Extensions;
using Microsoft.Testing.Platform.Extensions.CommandLine;

namespace AdaAstgen.Tests;

/// <summary>
/// Registers <c>--update-goldens</c> with Microsoft.Testing.Platform, which rejects unknown options.
/// Hooked in through the TestingPlatformBuilderHook item in the .csproj. Usage:
/// <c>dotnet test --project ada-astgen/tests/AdaAstgen.Tests -- --update-goldens</c>.
/// </summary>
public static class UpdateGoldensHook
{
    public const string OptionName = "update-goldens";

    public static void AddExtensions(ITestApplicationBuilder builder, string[] _) =>
        builder.CommandLine.AddProvider(() => new UpdateGoldensOption());

    /// <summary>True when this test process was started with --update-goldens.</summary>
    public static bool IsRequested =>
        Environment.GetCommandLineArgs().Any(a => a is "--" + OptionName);
}

internal sealed class UpdateGoldensOption : ICommandLineOptionsProvider
{
    public string Uid => nameof(UpdateGoldensOption);
    public string Version => "1.0.0";
    public string DisplayName => "Golden files";
    public string Description => "Rewrites the ada-astgen golden files instead of comparing against them.";

    public Task<bool> IsEnabledAsync() => Task.FromResult(true);

    public IReadOnlyCollection<CommandLineOption> GetCommandLineOptions() =>
    [
        new(UpdateGoldensHook.OptionName,
            "Rewrite ada-astgen/tests/AdaAstgen.Tests/goldens from current output. Review the diff before committing.",
            ArgumentArity.Zero,
            isHidden: false),
    ];

    public Task<ValidationResult> ValidateOptionArgumentsAsync(CommandLineOption commandOption, string[] arguments) =>
        ValidationResult.ValidTask;

    public Task<ValidationResult> ValidateCommandLineOptionsAsync(ICommandLineOptions commandLineOptions) =>
        ValidationResult.ValidTask;
}
