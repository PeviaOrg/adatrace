namespace AdaAstgen.Tests;

/// <summary>Output depends only on the input: not on the run, the number of jobs or the absolute input path.</summary>
public sealed class DeterminismTests : IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Two_runs_give_byte_identical_output()
    {
        var first = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("first"));
        var second = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("second"));

        AssertSameTree(first.OutputDir, second.OutputDir);
    }

    [Fact]
    public void One_job_and_many_jobs_give_byte_identical_output()
    {
        var serial = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("serial"), "--jobs", "1");
        var parallel = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("parallel"), "--jobs", "8");

        AssertSameTree(serial.OutputDir, parallel.OutputDir);
    }

    [Fact]
    public void Moving_the_input_folder_does_not_change_the_output()
    {
        foreach (var fixture in RepoPaths.FixtureNames())
        {
            var bytes = File.ReadAllBytes(Path.Combine(RepoPaths.Fixtures, fixture));
            _dir.WriteBytes(Path.Combine("elsewhere", "deeper", fixture), bytes);
        }

        var original = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("original"));
        var moved = AstgenRun.Execute(_dir.Combine("elsewhere", "deeper"), "-o", _dir.Combine("moved"));

        AssertSameTree(original.OutputDir, moved.OutputDir);
    }

    private static void AssertSameTree(string expectedDir, string actualDir)
    {
        var expectedFiles = RelativeFiles(expectedDir);
        Assert.Equal(expectedFiles, RelativeFiles(actualDir));
        Assert.NotEmpty(expectedFiles);
        foreach (var file in expectedFiles)
        {
            Assert.True(
                File.ReadAllBytes(Path.Combine(expectedDir, file)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(actualDir, file))),
                $"{file} differs between runs");
        }
    }

    private static List<string> RelativeFiles(string dir) =>
        Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
}
