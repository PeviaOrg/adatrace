using System.Text;
using System.Text.Json;
using AdaGraph.Output;

namespace AdaTrace.Summaries;

/// <summary>A generated summary with the provenance the tool writes beside it.</summary>
public sealed record Summary(string Id, string Text, string Model, string GeneratedAt, string InputHash);

/// <summary>
/// Reads and writes summaries.json (docs/schema/summaries-v1.md): one summary per line, sorted by node id,
/// UTF-8 without BOM, LF, values escaped by ada-graph's writer, so reruns produce byte-identical files.
/// </summary>
public static class SummaryStore
{
    public const int SchemaVersion = 1;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static IReadOnlyDictionary<string, Summary> Read(string path)
    {
        if (!File.Exists(path)) return new Dictionary<string, Summary>(StringComparer.Ordinal);
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        var version = json.RootElement.GetProperty("schemaVersion").GetInt32();
        if (version != SchemaVersion) throw new InvalidDataException($"{path}: schemaVersion {version}, expected {SchemaVersion}");
        return json.RootElement.GetProperty("summaries").EnumerateArray()
            .Select(s => new Summary(
                s.GetProperty("id").GetString()!, s.GetProperty("summary").GetString()!, s.GetProperty("model").GetString()!,
                s.GetProperty("generatedAt").GetString()!, s.GetProperty("inputHash").GetString()!))
            .ToDictionary(s => s.Id, StringComparer.Ordinal);
    }

    public static byte[] Write(IEnumerable<Summary> summaries)
    {
        var items = summaries.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        var o = new StringBuilder();
        o.Append("{\n  \"schemaVersion\": 1,\n");
        o.Append("  \"tool\": { \"name\": \"adatrace-summaries\", \"version\": \"0.1.0\" },\n");
        o.Append("  \"note\": \"AI-generated descriptions for search. Not evidence: never used to decide a trace verdict.\",\n");
        o.Append("  \"summaries\": [");
        for (var i = 0; i < items.Count; i++)
        {
            var s = items[i];
            o.Append(i == 0 ? "\n" : ",\n").Append("    { \"id\": ").Append(GraphJsonWriter.Json(s.Id))
                .Append(", \"summary\": ").Append(GraphJsonWriter.Json(s.Text))
                .Append(", \"model\": ").Append(GraphJsonWriter.Json(s.Model))
                .Append(", \"generatedAt\": ").Append(GraphJsonWriter.Json(s.GeneratedAt))
                .Append(", \"inputHash\": ").Append(GraphJsonWriter.Json(s.InputHash)).Append(" }");
        }
        o.Append(items.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");
        return Utf8.GetBytes(o.ToString());
    }
}
