using AdaAstgen.Tests;
using AdaGraph.Output;

namespace AdaGraph.Tests;

/// <summary>The ada-graph command line: fails loudly at the boundary (CLAUDE.md), exit codes like ada-astgen's.</summary>
public sealed class CliTests(FixtureAstOutput fixtures) : IClassFixture<FixtureAstOutput>, IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    private static (int Exit, string Stdout, string Stderr) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var exit = AdaGraph.Cli.Cli.Run(args, stdout, stderr);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void Writes_graph_json_by_default_and_reports_counts()
    {
        var output = _dir.Combine("graph.json");

        var (exit, _, stderr) = Run(fixtures.OutputDir, "-o", output);

        Assert.Equal(0, exit);
        Assert.Equal(GraphJsonWriter.Write(GraphRun.OfDirectory(RepoPaths.Fixtures).Graph), File.ReadAllBytes(output));
        Assert.Matches(@"ada-graph: 12 files, \d+ nodes, \d+ edges", stderr);
    }

    [Fact]
    public void Writes_a_cypher_script_with_format_cypher()
    {
        var output = _dir.Combine("graph.cypher");

        var (exit, _, _) = Run(fixtures.OutputDir, "-o", output, "--format", "cypher");

        Assert.Equal(0, exit);
        Assert.Equal(GraphCypherWriter.WriteScript(GraphRun.OfDirectory(RepoPaths.Fixtures).Graph), File.ReadAllBytes(output));
    }

    [Fact]
    public void Input_with_syntax_errors_writes_the_graph_and_exits_one()
    {
        var astOut = _dir.Combine("invalid-ast");
        AstgenRun.Execute(RepoPaths.InvalidFixtures, "-o", astOut);
        var output = _dir.Combine("graph.json");

        var (exit, _, stderr) = Run(astOut, "-o", output);

        Assert.Equal(1, exit);
        Assert.True(File.Exists(output));
        Assert.Contains("broken_syntax.adb:", stderr);
    }

    [Theory]
    [InlineData]
    [InlineData("-o")]
    [InlineData("in", "-o", "out", "--format", "graphml")]
    [InlineData("in", "out")]
    [InlineData("in", "-o", "out", "--unknown")]
    public void Bad_arguments_exit_two_with_usage(params string[] args)
    {
        var (exit, _, stderr) = Run(args);

        Assert.Equal(2, exit);
        Assert.Contains("usage: ada-graph", stderr);
    }

    [Fact]
    public void Missing_input_exits_two_naming_it()
    {
        var missing = _dir.Combine("nowhere");

        var (exit, _, stderr) = Run(missing, "-o", _dir.Combine("graph.json"));

        Assert.Equal(2, exit);
        Assert.Contains("manifest.json", stderr);
        Assert.DoesNotContain("usage:", stderr);
    }

    [Fact]
    public void Help_prints_usage_and_exits_zero()
    {
        var (exit, stdout, _) = Run("--help");

        Assert.Equal(0, exit);
        Assert.Contains("usage: ada-graph", stdout);
    }
}
