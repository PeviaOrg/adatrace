using System.Text;
using AdaAstgen.Tests;
using AdaGraph.Output;

namespace AdaGraph.Tests;

/// <summary>The coverage report: what the graph holds, and what it couldn't resolve and why.</summary>
public sealed class GraphReportTests(FixtureGraph fixtures) : IClassFixture<FixtureGraph>, IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Fixtures_report_matches_golden()
    {
        GraphGolden.Check("fixtures-graph.md", GraphReport.Write(fixtures.Run.Graph, "tests/fixtures"));
    }

    [Fact]
    public void Report_lists_counts_and_unresolved_reasons()
    {
        var report = Encoding.UTF8.GetString(GraphReport.Write(fixtures.Run.Graph, "tests/fixtures"));

        Assert.Contains("| Subprogram | 31 |", report); // 29 with a body, plus the two external Shapes.Area specs
        Assert.Contains("| READS | 7 | `Global` contracts: 7, bodies: 0 |", report);
        Assert.Contains("| FLOWS_TO | 2 | `Depends` contracts |", report);
        Assert.Contains("| CALLS |", report);
        Assert.Contains("| unit Ada.Text_IO is not in the input | 3 |", report);
        Assert.Contains("| generic formal subprogram, bound at instantiation | 2 |", report);
        Assert.DoesNotContain("\r", report);
    }

    [Fact]
    public void Cli_writes_the_report_next_to_the_graph()
    {
        using var ast = new TempDirectory();
        AstgenRun.Execute(RepoPaths.Fixtures, "-o", ast.Path);
        var report = _dir.Combine("report.md");

        var exit = AdaGraph.Cli.Cli.Run([ast.Path, "-o", _dir.Combine("graph.json"), "--report", report, "--name", "tests/fixtures"],
            TextWriter.Null, TextWriter.Null);

        Assert.Equal(0, exit);
        Assert.Equal(GraphReport.Write(fixtures.Run.Graph, "tests/fixtures"), File.ReadAllBytes(report));
    }
}
