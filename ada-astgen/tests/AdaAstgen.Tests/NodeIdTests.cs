namespace AdaAstgen.Tests;

/// <summary>Node ids are unique per file and built from path, byte range and kind (docs/schema/ast-v1.md).</summary>
public sealed class NodeIdTests(FixtureOutput fixtures) : IClassFixture<FixtureOutput>
{
    public static TheoryData<string> Fixtures => new(RepoPaths.FixtureNames());

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Ids_are_unique_and_encode_path_byte_range_and_kind(string fixture)
    {
        using var ast = fixtures.Run.ReadJson(fixture + ".json");
        var nodes = Json.Nodes(ast).ToList();

        Assert.Equal(nodes.Count, nodes.Select(n => n.Id()).Distinct().Count());
        foreach (var node in nodes)
        {
            var baseId = $"{fixture}:{node.Byte("start")}-{node.Byte("end")}:{node.Kind()}";
            var id = node.Id();
            Assert.True(id == baseId || id.StartsWith(baseId + "#", StringComparison.Ordinal), $"unexpected id {id}, expected {baseId}");
        }
    }

    [Fact]
    public void Ids_in_subfolders_use_forward_slashes()
    {
        using var dir = new TempDirectory();
        dir.Write("in/sub/inner.ads", "package Inner is\nend Inner;\n");

        var run = AstgenRun.Execute(dir.Combine("in"), "-o", dir.Combine("out"));
        using var ast = run.ReadJson("sub/inner.ads.json");

        Assert.Equal("sub/inner.ads", ast.RootElement.GetProperty("path").GetString());
        Assert.StartsWith("sub/inner.ads:0-", ast.RootElement.GetProperty("root").Id());
    }

    [Fact]
    public void Error_and_missing_nodes_are_kept_and_marked()
    {
        var run = AstgenRun.Execute(RepoPaths.InvalidFixtures, "-o", Path.Combine(Path.GetTempPath(), "ada-astgen-" + Guid.NewGuid().ToString("N")));
        try
        {
            using var ast = run.ReadJson("broken_syntax.adb.json");
            var nodes = Json.Nodes(ast).ToList();
            var errors = nodes.Where(n => n.Kind() == "ERROR").ToList();
            var missing = nodes.Where(n => n.Flag("isMissing")).ToList();

            Assert.NotEmpty(errors);
            Assert.All(errors, n => Assert.True(n.Flag("isError")));
            Assert.All(missing, n => Assert.True(n.Flag("isError")));
            Assert.Equal(errors.Count, ast.RootElement.GetProperty("errorCount").GetInt32());
            Assert.Equal(missing.Count, ast.RootElement.GetProperty("missingCount").GetInt32());
            Assert.Equal(errors.Count + missing.Count, nodes.Count(n => n.Flag("isError")));
        }
        finally
        {
            Directory.Delete(run.OutputDir, recursive: true);
        }
    }
}
