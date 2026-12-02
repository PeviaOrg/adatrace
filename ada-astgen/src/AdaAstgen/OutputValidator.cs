using System.Diagnostics;
using System.Text.Json;
using Json.Schema;

namespace AdaAstgen;

/// <summary>The contract's JSON Schemas (docs/schema), embedded in the assembly.</summary>
public static class SchemaResources
{
    public static string Read(string name)
    {
        using var stream = typeof(SchemaResources).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"embedded schema '{name}' not found");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

/// <summary>
/// Debug builds validate every file they write against the contract's JSON Schema, so a writer bug fails
/// loudly during development and in the Debug test run. Release builds skip this (calls are compiled out).
/// </summary>
internal static class OutputValidator
{
    /// <summary>
    /// JsonSchema.Net evaluates recursively. Beyond this JSON nesting depth a pathological file (e.g. a
    /// 20,000-operand expression) could overflow the stack, so such files are not validated.
    /// </summary>
    private const int MaxValidatedDepth = 400;

    private static readonly Lazy<JsonSchema> AstSchema = new(() => Load("ast-v1.schema.json"));
    private static readonly Lazy<JsonSchema> ManifestSchema = new(() => Load("manifest-v1.schema.json"));

    [Conditional("DEBUG")]
    public static void ValidateFile(string schemaName, string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (JsonDepth(bytes) > MaxValidatedDepth) return;

        var schema = schemaName == "ast-v1.schema.json" ? AstSchema.Value : ManifestSchema.Value;
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = MaxValidatedDepth + 1 });
        // Flag output is a fast pass/fail; collect the detailed error list only when there is something to report.
        if (schema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid) return;

        var results = schema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        var errors = (results.Details ?? [])
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}"))
            .Take(5);
        throw new InvalidOperationException(
            $"ada-astgen bug: {path} does not conform to {schemaName}:\n{string.Join("\n", errors)}");
    }

    private static JsonSchema Load(string name) =>
        JsonSchema.FromText(SchemaResources.Read(name), new BuildOptions { SchemaRegistry = new SchemaRegistry() });

    private static int JsonDepth(byte[] utf8)
    {
        var reader = new Utf8JsonReader(utf8, new JsonReaderOptions { MaxDepth = int.MaxValue });
        var max = 0;
        while (reader.Read()) max = Math.Max(max, reader.CurrentDepth);
        return max;
    }
}
