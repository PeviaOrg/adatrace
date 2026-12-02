namespace AdaAstgen.Tests;

/// <summary>Command line contract: exit codes 0 ok, 1 parse errors (output still written), 2 usage or I/O error.</summary>
public sealed class CliTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Writes_one_json_per_source_file_plus_a_manifest()
    {
        var run = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("out"));

        Assert.Equal(0, run.ExitCode);
        var written = Directory.EnumerateFiles(run.OutputDir).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal);
        var expected = RepoPaths.FixtureNames().Select(f => f + ".json").Append("manifest.json").Order(StringComparer.Ordinal);
        Assert.Equal(expected, written);
    }

    [Fact]
    public void Manifest_lists_files_in_ordinal_order_with_counts_and_versions()
    {
        var run = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("out"));
        using var manifest = run.ReadJson("manifest.json");
        var root = manifest.RootElement;

        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("ada-astgen", root.GetProperty("tool").GetProperty("name").GetString());
        Assert.Equal(14, root.GetProperty("parser").GetProperty("grammarAbi").GetInt32());
        Assert.Equal("b1d2035a83c43c0c66bf249ef8188ddfd12b9ca0", root.GetProperty("parser").GetProperty("grammarCommit").GetString());
        var paths = root.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString()!).ToList();
        Assert.Equal(RepoPaths.FixtureNames(), paths);
        Assert.All(root.GetProperty("files").EnumerateArray(), f => Assert.Equal(f.GetProperty("path").GetString() + ".json", f.GetProperty("ast").GetString()));
        Assert.Equal(paths.Count, root.GetProperty("totals").GetProperty("files").GetInt32());
        Assert.Equal(0, root.GetProperty("totals").GetProperty("errorCount").GetInt32());
    }

    [Fact]
    public void Parse_errors_exit_one_but_still_write_output_and_report_file_and_line()
    {
        var run = AstgenRun.Execute(RepoPaths.InvalidFixtures, "-o", _dir.Combine("out"));

        Assert.Equal(1, run.ExitCode);
        Assert.True(File.Exists(Path.Combine(run.OutputDir, "broken_syntax.adb.json")));
        using var manifest = run.ReadJson("manifest.json");
        Assert.Equal(1, manifest.RootElement.GetProperty("totals").GetProperty("filesWithErrors").GetInt32());
        Assert.Matches(@"broken_syntax\.adb:\d+:\d+: ", run.Stderr);
    }

    [Fact]
    public void A_single_file_input_is_named_by_its_file_name()
    {
        var run = AstgenRun.Execute(Path.Combine(RepoPaths.Fixtures, "hello.adb"), "-o", _dir.Combine("out"));

        Assert.Equal(0, run.ExitCode);
        using var manifest = run.ReadJson("manifest.json");
        Assert.Equal("hello.adb", manifest.RootElement.GetProperty("files")[0].GetProperty("path").GetString());
    }

    [Fact]
    public void Only_ada_files_are_collected_recursively_with_case_insensitive_extensions()
    {
        _dir.Write("in/a.ads", "package A is\nend A;\n");
        _dir.Write("in/nested/deeper/B.ADB", "procedure B is\nbegin\n   null;\nend B;\n");
        _dir.Write("in/readme.txt", "not Ada");
        _dir.Write("in/c.ads.bak", "not Ada either");

        var run = AstgenRun.Execute(_dir.Combine("in"), "-o", _dir.Combine("out"));
        using var manifest = run.ReadJson("manifest.json");

        Assert.Equal(0, run.ExitCode);
        var paths = manifest.RootElement.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString());
        Assert.Equal(["a.ads", "nested/deeper/B.ADB"], paths);
        Assert.True(File.Exists(_dir.Combine("out", "nested", "deeper", "B.ADB.json")));
    }

    [Fact]
    public void An_empty_input_folder_writes_an_empty_manifest()
    {
        Directory.CreateDirectory(_dir.Combine("empty"));

        var run = AstgenRun.Execute(_dir.Combine("empty"), "-o", _dir.Combine("out"));
        using var manifest = run.ReadJson("manifest.json");

        Assert.Equal(0, run.ExitCode);
        Assert.Equal(0, manifest.RootElement.GetProperty("files").GetArrayLength());
    }

    [Fact]
    public void Prints_a_one_line_summary()
    {
        var run = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("out"));

        Assert.Contains($"{RepoPaths.FixtureNames().Count()} files", run.Stdout);
        Assert.Contains("0 errors", run.Stdout);
    }

    [Theory]
    [InlineData]
    [InlineData("only-input")]
    [InlineData("in", "-o")]
    [InlineData("in", "-o", "out", "--jobs")]
    [InlineData("in", "-o", "out", "--jobs", "0")]
    [InlineData("in", "-o", "out", "--jobs", "many")]
    [InlineData("in", "-o", "out", "--no-such-option")]
    [InlineData("in", "second-input", "-o", "out")]
    [InlineData("in", "-o", "out", "-o", "other")]
    public void Usage_errors_exit_two_and_print_usage(params string[] args)
    {
        var run = AstgenRun.Execute(args);

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("usage: ada-astgen", run.Stderr);
    }

    [Fact]
    public void Help_prints_usage_and_exits_zero()
    {
        var run = AstgenRun.Execute("--help");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains("usage: ada-astgen", run.Stdout);
    }

    [Fact]
    public void Version_prints_the_tool_version_and_exits_zero()
    {
        var run = AstgenRun.Execute("--version");

        Assert.Equal(0, run.ExitCode);
        Assert.Matches(@"^ada-astgen \d+\.\d+\.\d+", run.Stdout);
    }

    [Fact]
    public void A_missing_input_exits_two_and_names_the_path()
    {
        var missing = _dir.Combine("does-not-exist");

        var run = AstgenRun.Execute(missing, "-o", _dir.Combine("out"));

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("does-not-exist", run.Stderr);
    }

    [Fact]
    public void A_non_ada_input_file_exits_two()
    {
        var path = _dir.Write("notes.txt", "hello");

        var run = AstgenRun.Execute(path, "-o", _dir.Combine("out"));

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("notes.txt", run.Stderr);
    }

    [Fact]
    public void An_output_path_that_is_a_file_exits_two()
    {
        var blocker = _dir.Write("blocker", "a file, not a folder");

        var run = AstgenRun.Execute(Path.Combine(RepoPaths.Fixtures, "hello.adb"), "-o", blocker);

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("blocker", run.Stderr);
    }
}
