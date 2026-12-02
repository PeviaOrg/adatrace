using System.Text.Json;
using Json.Schema;

namespace AdaAstgen.Tests;

/// <summary>Every file ada-astgen writes for the fixtures conforms to the JSON Schemas in docs/schema.</summary>
public sealed class SchemaTests(FixtureOutput fixtures) : IClassFixture<FixtureOutput>
{
    public static TheoryData<string> Fixtures => new(RepoPaths.FixtureNames());

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Ast_file_conforms_to_the_ast_schema(string fixture)
    {
        AssertValid("ast-v1.schema.json", fixtures.Run.ReadBytes(fixture + ".json"));
    }

    [Fact]
    public void Manifest_conforms_to_the_manifest_schema()
    {
        AssertValid("manifest-v1.schema.json", fixtures.Run.ReadBytes("manifest.json"));
    }

    [Fact]
    public void Ast_schema_rejects_a_node_without_kind()
    {
        // Guards against a schema that accepts anything (e.g. a broken $ref).
        var json = """
            { "schemaVersion": 1, "path": "a.adb", "encoding": "utf-8", "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
              "lineCount": 0, "nodeCount": 1, "errorCount": 0, "missingCount": 0,
              "root": { "id": "a.adb:0-0:compilation", "named": true, "field": null,
                        "start": { "line": 1, "col": 1, "byte": 0 }, "end": { "line": 1, "col": 1, "byte": 0 }, "text": "", "children": [] } }
            """u8.ToArray();

        Assert.False(Evaluate("ast-v1.schema.json", json).IsValid);
    }

    [Fact]
    public void Ast_schema_rejects_text_on_an_inner_node()
    {
        var leaf = """{ "id": "a.adb:0-1:identifier", "kind": "identifier", "named": true, "field": null, "start": { "line": 1, "col": 1, "byte": 0 }, "end": { "line": 1, "col": 2, "byte": 1 }, "text": "A", "children": [] }""";
        var json = System.Text.Encoding.UTF8.GetBytes($$"""
            { "schemaVersion": 1, "path": "a.adb", "encoding": "utf-8", "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
              "lineCount": 1, "nodeCount": 2, "errorCount": 0, "missingCount": 0,
              "root": { "id": "a.adb:0-1:compilation", "kind": "compilation", "named": true, "field": null,
                        "start": { "line": 1, "col": 1, "byte": 0 }, "end": { "line": 1, "col": 2, "byte": 1 }, "text": "A", "children": [ {{leaf}} ] } }
            """);

        Assert.False(Evaluate("ast-v1.schema.json", json).IsValid);
    }

    [Fact]
    public void Cli_embeds_the_same_schemas_as_docs_schema()
    {
        foreach (var name in new[] { "ast-v1.schema.json", "manifest-v1.schema.json" })
        {
            Assert.Equal(File.ReadAllText(Path.Combine(RepoPaths.Schemas, name)), SchemaResources.Read(name));
        }
    }

    private static void AssertValid(string schemaFile, byte[] json)
    {
        var results = Evaluate(schemaFile, json);
        var errors = results.Details?
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Key}: {e.Value}"))
            .Take(10) ?? [];
        Assert.True(results.IsValid, $"{schemaFile} validation failed:\n{string.Join("\n", errors)}");
    }

    private static EvaluationResults Evaluate(string schemaFile, byte[] json)
    {
        var schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(RepoPaths.Schemas, schemaFile)),
            new BuildOptions { SchemaRegistry = new SchemaRegistry() });
        using var document = Json.Parse(json);
        return schema.Evaluate(document.RootElement.Clone(), new EvaluationOptions { OutputFormat = OutputFormat.List });
    }
}
