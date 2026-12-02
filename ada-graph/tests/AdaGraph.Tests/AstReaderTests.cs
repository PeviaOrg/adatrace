using System.Text.Json.Nodes;
using AdaAstgen.Tests;
using AdaGraph.Input;

namespace AdaGraph.Tests;

/// <summary>ada-astgen output for the fixtures, produced once per test class.</summary>
public sealed class FixtureAstOutput : IDisposable
{
    private readonly TempDirectory _dir = new();

    public FixtureAstOutput()
    {
        var run = AstgenRun.Execute(RepoPaths.Fixtures, "-o", _dir.Combine("out"));
        if (run.ExitCode != 0) throw new InvalidOperationException("ada-astgen failed on the fixtures:\n" + run.Stderr);
        OutputDir = run.OutputDir;
    }

    public string OutputDir { get; }

    public void Dispose() => _dir.Dispose();
}

/// <summary>Reading ada-astgen's output (docs/schema/ast-v1.md): the boundary fails loudly on anything unexpected.</summary>
public sealed class AstReaderTests(FixtureAstOutput fixtures) : IClassFixture<FixtureAstOutput>, IDisposable
{
    private readonly TempDirectory _dir = new();

    public void Dispose() => _dir.Dispose();

    [Fact]
    public void Reads_every_file_listed_in_the_manifest()
    {
        var run = AstReader.Read(fixtures.OutputDir);

        Assert.Equal(RepoPaths.FixtureNames(), run.Files.Select(f => f.Path));
        Assert.Equal(run.Manifest.Files.Select(f => f.Path), run.Files.Select(f => f.Path));
        Assert.Equal("0.1.0", run.Manifest.ToolVersion);
        Assert.Matches("^[0-9a-f]{40}$", run.Manifest.GrammarCommit);
    }

    [Fact]
    public void Each_tree_has_the_node_count_the_file_states()
    {
        var run = AstReader.Read(fixtures.OutputDir);

        foreach (var file in run.Files)
        {
            Assert.Equal(file.NodeCount, file.Root.Descendants().Count() + 1);
            Assert.Equal("compilation", file.Root.Kind);
        }
    }

    [Fact]
    public void Nodes_keep_kind_field_positions_text_and_parent()
    {
        var hello = AstReader.Read(fixtures.OutputDir).Files.Single(f => f.Path == "hello.adb");

        var identifier = hello.Root.Descendants().First(n => n.Kind == "identifier");
        Assert.True(identifier.Named);
        Assert.True(identifier.IsLeaf);
        Assert.False(string.IsNullOrEmpty(identifier.Text));
        Assert.True(identifier.Start.Line >= 1 && identifier.Start.Col >= 1);
        Assert.True(identifier.End.Byte > identifier.Start.Byte);
        Assert.NotNull(identifier.Parent);
        Assert.Contains(identifier, identifier.Parent!.Children);
        Assert.Null(hello.Root.Parent);
        Assert.Same(hello, identifier.File);

        var subprogram = hello.Root.Descendants().First(n => n.Kind == "subprogram_body");
        Assert.Null(subprogram.Text);
        Assert.Contains(subprogram.Children, c => c.Field is not null);
    }

    [Fact]
    public void Missing_manifest_fails_with_the_path()
    {
        var empty = _dir.Combine("empty");
        Directory.CreateDirectory(empty);

        var e = Assert.Throws<AstFormatException>(() => AstReader.Read(empty));
        Assert.Contains("manifest.json", e.Message);
    }

    [Fact]
    public void Unknown_manifest_schema_version_fails_loudly()
    {
        var copy = CopyFixtureOutput();
        Rewrite(Path.Combine(copy, "manifest.json"), m => m["schemaVersion"] = 2);

        var e = Assert.Throws<AstFormatException>(() => AstReader.Read(copy));
        Assert.Contains("schemaVersion 2", e.Message);
        Assert.Contains("manifest.json", e.Message);
    }

    [Fact]
    public void Unknown_ast_schema_version_fails_loudly()
    {
        var copy = CopyFixtureOutput();
        Rewrite(Path.Combine(copy, "hello.adb.json"), m => m["schemaVersion"] = 3);

        var e = Assert.Throws<AstFormatException>(() => AstReader.Read(copy));
        Assert.Contains("schemaVersion 3", e.Message);
        Assert.Contains("hello.adb.json", e.Message);
    }

    [Fact]
    public void Ast_file_whose_path_differs_from_the_manifest_fails()
    {
        var copy = CopyFixtureOutput();
        Rewrite(Path.Combine(copy, "hello.adb.json"), m => m["path"] = "other.adb");

        var e = Assert.Throws<AstFormatException>(() => AstReader.Read(copy));
        Assert.Contains("other.adb", e.Message);
    }

    [Fact]
    public void Node_without_a_required_field_fails_with_the_file()
    {
        var copy = CopyFixtureOutput();
        Rewrite(Path.Combine(copy, "hello.adb.json"), m => m["root"]!.AsObject().Remove("kind"));

        var e = Assert.Throws<AstFormatException>(() => AstReader.Read(copy));
        Assert.Contains("hello.adb.json", e.Message);
        Assert.Contains("kind", e.Message);
    }

    [Fact]
    public void Deeply_nested_input_is_read_without_recursion()
    {
        const int depth = 5_000;
        var expression = new string('(', depth) + "1" + new string(')', depth);
        var source = _dir.Write("in/deep.ads", $"package Deep is\n   N : constant Integer := {expression};\nend Deep;\n");
        var astgen = AstgenRun.Execute(source, "-o", _dir.Combine("out"));
        Assert.Equal(0, astgen.ExitCode);

        var file = AstReader.Read(astgen.OutputDir).Files.Single();

        var literal = file.Root.Descendants().Single(n => n.Kind == "numeric_literal");
        Assert.Equal("1", literal.Text);
        var ancestors = 0;
        for (var n = literal.Parent; n is not null; n = n.Parent) ancestors++;
        Assert.True(ancestors > depth);
    }

    private string CopyFixtureOutput()
    {
        var target = _dir.Combine("copy-" + Guid.NewGuid().ToString("N"));
        foreach (var source in Directory.EnumerateFiles(fixtures.OutputDir, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(target, Path.GetRelativePath(fixtures.OutputDir, source));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(source, dest);
        }
        return target;
    }

    private static void Rewrite(string jsonFile, Action<JsonNode> change)
    {
        var node = JsonNode.Parse(File.ReadAllText(jsonFile), documentOptions: new() { MaxDepth = 1_000_000 })!;
        change(node);
        File.WriteAllText(jsonFile, node.ToJsonString());
    }
}
