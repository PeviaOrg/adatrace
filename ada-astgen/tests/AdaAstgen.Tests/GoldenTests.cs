namespace AdaAstgen.Tests;

/// <summary>ada-astgen run once over tests/fixtures, shared by the tests of one class.</summary>
public sealed class FixtureOutput : IDisposable
{
    private readonly TempDirectory _dir = new();

    public FixtureOutput()
    {
        Run = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("out"));
    }

    internal AstgenRun Run { get; }

    public void Dispose() => _dir.Dispose();
}

/// <summary>Every fixture's JSON AST and the manifest must match the committed golden files byte for byte.</summary>
public sealed class GoldenTests(FixtureOutput fixtures) : IClassFixture<FixtureOutput>
{
    public static TheoryData<string> Fixtures => new(RepoPaths.FixtureNames());

    [Fact]
    public void Clean_fixtures_exit_zero()
    {
        Assert.True(fixtures.Run.ExitCode == 0, fixtures.Run.Stderr);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Ast_matches_golden(string fixture)
    {
        Golden.Check(fixture + ".json", fixtures.Run.ReadBytes(fixture + ".json"));
    }

    [Fact]
    public void Manifest_matches_golden()
    {
        Golden.Check("manifest.json", fixtures.Run.ReadBytes("manifest.json"));
    }

    [Fact]
    public void Every_golden_file_belongs_to_a_fixture()
    {
        Assert.SkipWhen(UpdateGoldensHook.IsRequested, "Goldens are being regenerated.");
        var expected = RepoPaths.FixtureNames().Select(f => f + ".json").Append("manifest.json").Order(StringComparer.Ordinal);
        var actual = Directory.EnumerateFiles(RepoPaths.Goldens).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal);

        Assert.Equal(expected, actual);
    }
}
