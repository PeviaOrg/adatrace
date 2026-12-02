using AdaAstgen.Parsing;

namespace AdaAstgen.Parsing.Tests;

public sealed class TreeSitterAdaParserTests : IDisposable
{
    private readonly IAdaParser _parser = AdaParsers.CreateDefault();

    public void Dispose() => _parser.Dispose();

    [Fact]
    public void Parses_a_minimal_procedure_into_a_compilation_without_diagnostics()
    {
        var result = _parser.Parse("procedure Hello is\nbegin\n   null;\nend Hello;\n", "hello.adb");

        Assert.Equal("compilation", result.Root.Kind);
        Assert.Equal("hello.adb", result.Path);
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void Exposes_field_names_and_token_text_on_the_neutral_tree()
    {
        var result = _parser.Parse("procedure Hello is\nbegin\n   null;\nend Hello;\n", "hello.adb");

        var name = result.Root.Descendants()
            .Single(n => n.Kind == "procedure_specification")
            .Children.Single(c => c.FieldName == "name");

        Assert.Equal("identifier", name.Kind);
        Assert.Equal("Hello", name.Text);
        Assert.Equal(new SourcePosition(1, 11), name.Start);
    }

    [Fact]
    public void Reports_error_nodes_with_file_and_line_instead_of_throwing()
    {
        const string broken = "procedure Broken is\nbegin\n   X := := 1;\nend Broken;\n";

        var result = _parser.Parse(broken, "broken.adb");

        Assert.NotEmpty(result.Diagnostics);
        Assert.All(result.Diagnostics, d =>
        {
            Assert.Equal("broken.adb", d.File);
            Assert.InRange(d.Start.Line, 1, 4);
        });
        Assert.Contains(result.Diagnostics, d => d.Start.Line == 3);
    }

    [Fact]
    public void Diagnostic_counts_match_error_and_missing_nodes_in_the_tree()
    {
        const string broken = "procedure Broken is\nbegin\n   X := 1\nend Broken;\n";

        var result = _parser.Parse(broken, "broken.adb");

        var nodes = result.Root.Descendants().ToList();
        Assert.Equal(nodes.Count(n => n.IsError), result.Diagnostics.Count(d => d.Kind == DiagnosticKind.Error));
        Assert.Equal(nodes.Count(n => n.IsMissing), result.Diagnostics.Count(d => d.Kind == DiagnosticKind.Missing));
        Assert.NotEmpty(result.Diagnostics);
    }

    [Fact]
    public void Survives_deeply_nested_expressions_without_stack_overflow()
    {
        var expression = string.Join(" & ", Enumerable.Repeat("\"x\"", 20_000));
        var source = $"package Deep is\n   S : constant String := {expression};\nend Deep;\n";

        var result = _parser.Parse(source, "deep.ads");

        Assert.Empty(result.Diagnostics);
        Assert.True(result.Root.Descendants().Count() > 20_000);
    }

    [Fact]
    public void Parses_empty_input_without_throwing()
    {
        var result = _parser.Parse(string.Empty, "empty.adb");

        Assert.Equal("compilation", result.Root.Kind);
    }

    [Fact]
    public void Reports_the_loaded_grammar_abi_version()
    {
        // The vendored parser.c is generated for ABI 14 (see ada-astgen/native/tree-sitter-ada/SOURCE.md).
        Assert.Equal(14, _parser.GrammarAbiVersion);
    }

    [Fact]
    public void Recorded_binding_version_matches_the_loaded_TreeSitter_assembly()
    {
        // ParserVersions is written into every manifest; it must not drift from Directory.Packages.props.
        var assembly = typeof(global::TreeSitter.Parser).Assembly;
        var version = assembly.GetName().Version!;

        Assert.Equal(ParserVersions.TreeSitterDotNet, $"{version.Major}.{version.Minor}.{version.Build}");
    }
}
