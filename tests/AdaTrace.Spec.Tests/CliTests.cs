using System.Diagnostics;
using System.Text.Json;
using AdaAstgen.Tests;
using AdaTrace.Generate;
using AdaTrace.Tools;

namespace AdaTrace.Spec.Tests;

/// <summary>
/// The AI-free way in: the demo, the tools' text form, and the adatrace command line run as a process on a copy of
/// the Tokeneer project with no store, the way a judge with only the .NET SDK would run it.
/// </summary>
public sealed class CliTests(TokeneerTools t) : IClassFixture<TokeneerTools>
{
    private static readonly string ProcessJson = Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated", "process.json");

    [Fact]
    public void The_demo_finds_every_planted_defect()
    {
        var output = new StringWriter();

        var missed = new Demo(t.Tools, PlantedDefects.Read(ProcessJson), output).Run();

        Assert.Equal(0, missed);
        var text = output.ToString();
        Assert.Contains("Result: 5 of 5 planted defects found exactly", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MISSED", text, StringComparison.Ordinal);
        Assert.Contains("fault:15", text, StringComparison.Ordinal);
        Assert.Contains("of the broken links point at FD.Interfac.* units", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_demo_says_so_when_an_answer_differs_from_the_ground_truth()
    {
        var planted = PlantedDefects.Read(ProcessJson).Select(p => p.Kind != DefectKinds.CommitImpact ? p
            : p with { Expected = new Dictionary<string, IReadOnlyList<string>>(p.Expected) { ["tests"] = ["test:ST.None"] } }).ToList();
        var output = new StringWriter();

        var missed = new Demo(t.Tools, planted, output).Run();

        Assert.Equal(1, missed);
        Assert.Contains("[MISSED]  Commit impact", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Result: 4 of 5 planted defects found exactly", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_requirement_trace_reads_as_text_with_its_weak_evidence_flagged()
    {
        var requirement = Assert.Single(t.Tools.UnqualifiedEvidence()).Requirements[0];
        var output = new StringWriter();

        ToolText.Write(output, t.Tools.TraceRequirement(requirement));

        var text = output.ToString();
        Assert.StartsWith($"{requirement} (", text, StringComparison.Ordinal);
        Assert.Contains("(NOT QUALIFIED)", text, StringComparison.Ordinal);
        Assert.Contains("! Test run", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Lists_say_how_many_items_they_hold_when_capped()
    {
        var gaps = t.Tools.TraceGaps();
        var output = new StringWriter();

        ToolText.Write(output, gaps, 3);

        Assert.Contains($"broken trace links (the target is not in the design or spec): {gaps.BrokenTraces}", output.ToString(), StringComparison.Ordinal);
        Assert.Contains($"... and {gaps.BrokenTraces - 3} more", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_command_line_answers_in_text_and_json_and_rejects_unknown_ids()
    {
        using var dir = new TempDirectory();
        var project = Path.Combine(dir.Path, "tokeneer");
        var generated = Directory.CreateDirectory(Path.Combine(project, "generated")).FullName;
        foreach (var file in new[] { "code.graph.json", "trace.json", "process.json", "summaries.json", "embeddings.json" })
            File.Copy(Path.Combine(RepoPaths.Root, "data", "tokeneer", "generated", file), Path.Combine(generated, file));
        var stale = TokeneerPlanted.Expected(DefectKinds.StaleReview)["review"][0];

        var text = Adatrace("review-integrity", "--project", project);
        Assert.Equal(0, text.Exit);
        Assert.Contains($"{stale} of ", text.Out, StringComparison.Ordinal);
        Assert.Contains("adatrace: built ", text.Err, StringComparison.Ordinal); // no store yet: the first call builds it

        var json = Adatrace("review-integrity", "--json", "--project", project);
        Assert.Equal(0, json.Exit);
        using (var doc = JsonDocument.Parse(json.Out))
            Assert.Equal(stale, doc.RootElement.GetProperty("stale")[0].GetProperty("review").GetString());

        var unknown = Adatrace("trace-requirement", "req:NOPE", "--project", project);
        Assert.Equal(2, unknown.Exit);
        Assert.Contains("no requirement req:NOPE", unknown.Err, StringComparison.Ordinal);

        Assert.Equal(2, Adatrace("trace-requirement", "--project", project).Exit); // the id is missing
    }

    private static (int Exit, string Out, string Err) Adatrace(params string[] args)
    {
        var configuration = new DirectoryInfo(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)).Parent!.Name;
        var cli = Path.Combine(RepoPaths.Root, "src", "AdaTrace.Cli", "bin", configuration, "net10.0", "adatrace.dll");
        Assert.True(File.Exists(cli), $"build the solution first: {cli}");

        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(cli);
        foreach (var a in args) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var stderr = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var stdout = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, stdout, stderr.Result);
    }
}
